using System.IO.Compression;
using System.Text.Json;
using DSTA.VRNet.Archive;

namespace VRNet.Backend;

/// <summary>Analyze the common event vocabulary without sending replay content to the model.</summary>
public static class DebriefAnalysis
{
    public static async Task<DebriefReport> Analyze(Stream compressed, CancellationToken token)
    {
        using var gzip = new GZipStream(compressed, CompressionMode.Decompress, true);
        using var reader = new StreamReader(gzip);
        var flags = new List<DebriefFlag>();
        var gaps = new Dictionary<string, double>();
        var previous = new Dictionary<string, (string actor, double time)>();
        var cooldown = new Dictionary<(string actor, string kind), double>();
        int total = 0;
        void Mark(string kind, double time, string actor, string fact)
        {
            if (cooldown.TryGetValue((actor, kind), out double last) && time - last < 20) return;
            cooldown[(actor, kind)] = time;
            var flag = new DebriefFlag { Id = kind + "-" + (++total), Time = time, ActorId = actor, Fact = fact };
            if (flags.Count < DebriefReport.MaxFlags) flags.Add(flag);
            else
            {
                // Retain a deterministic sample across a long session, plus its first and last markers.
                int slot = (int)((uint)total * 2654435761u % (uint)total);
                if (slot > 0 && slot < flags.Count - 1) flags[slot] = flags[^1];
                flags[^1] = flag;
            }
        }

        await reader.ReadLineAsync(token);
        while (await reader.ReadLineAsync(token) is { } line)
        {
            token.ThrowIfCancellationRequested();
            if (line.StartsWith("],", StringComparison.Ordinal))
            {
                using var footer = JsonDocument.Parse("{" + line[2..]);
                double end = footer.RootElement.GetProperty("Summary").GetProperty("Duration").GetDouble();
                foreach (var (id, since) in gaps)
                    if (end - since >= 2) Mark("gap", since, id, "A participant was offline at the end of the recording.");
                break;
            }
            // JsonUtility writes Kind first. Never inspect poses or project-specific state.
            if (line.StartsWith(",{\"Kind\":\"frame\",") || line.StartsWith("{\"Kind\":\"frame\",")) continue;
            using var row = JsonDocument.Parse(line.AsMemory(line.StartsWith(',') ? 1 : 0));
            var record = row.RootElement;
            if (record.GetProperty("Kind").GetString() != "operation") continue;
            var op = record.GetProperty("Operation");
            string Field(string key) => op.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
            string actor = Field("ActorId"), target = Field("TargetId"), phase = Field("Phase");
            if (actor.Length is 0 or > 1024 || actor == "instructor" || target.Length is 0 or > 1024) continue;
            double time = record.GetProperty("Time").GetDouble();
            if (target == "roster")
            {
                if (phase == "Disconnected" && gaps.Count < 4096) gaps.TryAdd(actor, time);
                if (phase == "Joined" && gaps.Remove(actor, out double start) && time - start >= 2)
                    Mark("gap", start, actor, $"A participant rejoined after {Math.Round(time - start)} seconds offline.");
                continue;
            }
            if (target == "session" || phase == "Released" || op.TryGetProperty("Important", out var important) && important.ValueKind == JsonValueKind.False) continue;
            if (previous.TryGetValue(target, out var prior) && time - prior.time <= 3)
            {
                if (prior.actor == actor)
                    Mark("repeat", time, actor, "One participant acted on the same control twice within three seconds.");
                else
                    Mark("shared", time, actor, "Two participants used the same shared control within three seconds.");
            }
            if (previous.Count < 4096 || previous.ContainsKey(target)) previous[target] = (actor, time);
            if (cooldown.Count > 16384) cooldown.Clear();
        }
        return new DebriefReport { Revision = DebriefReport.CurrentRevision, TotalFlags = total,
            Status = total == 0 ? "ready" : "evidence", Flags = flags.OrderBy(f => f.Time).ToArray() };
    }

    public static async Task Suggest(HttpClient local, string model, DebriefFlag[] flags, CancellationToken token)
    {
        foreach (var flag in flags)
        {
            bool shared = flag.Id.StartsWith("shared-");
            string[] choices = shared
                ? ["How did you decide who would use the control next?", "Did both participants see the same update?"]
                : flag.Id.StartsWith("repeat-")
                ? ["What change did you expect after the first action?", "What led to repeating the action?"]
                : ["What information needed repeating on rejoining?", "What information is missing during the gap?"];
            var body = new {
                model, stream = false, options = new { temperature = 0, num_ctx = 2048, num_predict = 80 },
                format = new { type = "object", required = new[] { "question", "score" },
                    properties = new { question = new { type = "integer", @enum = new[] { 0, 1 } },
                        score = new { type = "integer", @enum = shared ? new[] { -1, 1 } : new[] { -1 } } } },
                prompt = "Select the more relevant neutral discussion question, index 0 or 1. Return JSON. " +
                    "Score -1 means unrated. Only for shared use, 1 may invite an instructor review. " +
                    "Do not infer error, intent or spoken communication. " + JsonSerializer.Serialize(new { flag.Fact, choices, shared })
            };
            using var response = await local.PostAsJsonAsync("http://127.0.0.1:11434/api/generate", body, token);
            response.EnsureSuccessStatusCode();
            using var envelope = JsonDocument.Parse(await response.Content.ReadAsStringAsync(token));
            using var result = JsonDocument.Parse(envelope.RootElement.GetProperty("response").GetString() ?? "");
            int index = result.RootElement.GetProperty("question").GetInt32();
            if (index is not (0 or 1)) throw new InvalidDataException("Unexpected question index.");
            flag.Question = choices[index];
            flag.SuggestedScore = shared && result.RootElement.GetProperty("score").GetInt32() == 1 ? 1 : -1;
        }
    }
}
