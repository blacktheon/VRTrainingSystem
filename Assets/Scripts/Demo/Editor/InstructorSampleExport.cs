using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

/// <summary>Exports the SDK-neutral reference scenes as an opt-in UPM sample.</summary>
public static class InstructorSampleExport
{
    public const string OutputPath = "Packages/com.dsta.vrnet/Samples~/InstructorTraining";
    public const string VerificationImportPath = "Assets/Samples/VRNet/0.3.1/InstructorTraining";
    const string AssemblyName = "VRNet.InstructorSample";
    const string SampleNamespace = "DSTA.VRNet.Samples";
    const string ManifestName = "ExportedFiles.txt";
    const string ManifestHeader = "VRNet Instructor sample export v1";
    const string DemoScripts = "Assets/Scripts/Demo/";
    static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
    static readonly Regex GuidReference = new Regex(@"\bguid:\s*([a-fA-F0-9]{32})\b", RegexOptions.Compiled);
    static readonly string[] ScenePaths =
    {
        "Assets/Scenes/PortableInstructorDemo.unity", "Assets/Scenes/DesktopClientDemo.unity"
    };
    static readonly string[] PrefabPaths =
    {
        "Assets/Prefabs/VRNetCore.prefab", "Assets/Prefabs/VRNetAvatar.prefab", "Assets/Prefabs/DemoSessionState.prefab"
    };
    static readonly string[] SupportingScripts =
    {
        "DemoSessionState.cs", "DemoSessionStateSpawner.cs", "DemoSpectatorCamera.cs",
        "DemoLightingController.cs", "DemoRigBinder.cs"
    };
    static readonly HashSet<string> BinaryExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".tga", ".psd", ".dds", ".exr", ".hdr", ".ttf", ".otf"
    };

    [MenuItem("VRNet/Export Importable Instructor Sample")]
    public static void Export()
    {
        EnsureEditorReady();
        foreach (var scene in ScenePaths)
            if (!File.Exists(scene))
                throw new InvalidOperationException("Run InstructorSampleSetup.Setup before exporting: " + scene);

        var scripts = new HashSet<string>(Directory.GetFiles(DemoScripts + "Training", "*.cs", SearchOption.TopDirectoryOnly)
            .Select(Normalize), StringComparer.Ordinal);
        scripts.UnionWith(SupportingScripts.Select(name => DemoScripts + name));
        var sourceBytes = CollectDependencies(scripts);
        var destinations = sourceBytes.Keys.ToDictionary(path => path, MapDestination, StringComparer.Ordinal);
        if (destinations.Values.Distinct(StringComparer.OrdinalIgnoreCase).Count() != destinations.Count)
            throw new InvalidOperationException("Two source assets map to the same sample path.");

        var guidMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var scriptTypes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in destinations)
        {
            var guid = AssetDatabase.AssetPathToGUID(pair.Key);
            if (string.IsNullOrEmpty(guid) || !File.Exists(pair.Key + ".meta"))
                throw new InvalidOperationException("Import the source asset before exporting: " + pair.Key);
            guidMap.Add(guid, StableGuid(pair.Value));
            if (pair.Key.EndsWith(".cs", StringComparison.Ordinal))
                scriptTypes.Add(guid, Path.GetFileNameWithoutExtension(pair.Key));
        }

        var files = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        var folders = new HashSet<string>(StringComparer.Ordinal);
        foreach (var destination in destinations.Values) AddParentFolders(destination, folders);
        AddParentFolders("Scripts/" + AssemblyName + ".asmdef", folders);
        foreach (var folder in folders.OrderBy(value => value, StringComparer.Ordinal))
            files.Add(folder + ".meta", Utf8.GetBytes(FolderMeta(StableGuid(folder))));

        var typeNames = new HashSet<string>(scriptTypes.Values, StringComparer.Ordinal);
        foreach (var pair in destinations.OrderBy(value => value.Value, StringComparer.Ordinal))
        {
            var content = sourceBytes[pair.Key];
            if (!BinaryExtensions.Contains(Path.GetExtension(pair.Key)))
            {
                var source = Utf8.GetString(content).TrimStart('\uFEFF');
                if (pair.Key.EndsWith(".cs", StringComparison.Ordinal)) source = NamespaceSource(source);
                else source = RewriteBehaviourIdentifiers(source, scriptTypes);
                content = Utf8.GetBytes(RemapSerializedText(source, guidMap, typeNames));
            }
            files.Add(pair.Value, content);
            files.Add(pair.Value + ".meta", Utf8.GetBytes(RemapSerializedText(
                File.ReadAllText(pair.Key + ".meta"), guidMap, typeNames)));
        }

        const string assembly = "Scripts/" + AssemblyName + ".asmdef";
        files.Add(assembly, Utf8.GetBytes("{\n  \"name\": \"" + AssemblyName + "\",\n  \"rootNamespace\": \"" + SampleNamespace +
            "\",\n  \"references\": [\"DSTA.VRNet\", \"Unity.Netcode.Runtime\", \"Unity.InputSystem\", \"Unity.ugui\"],\n  \"autoReferenced\": true\n}\n"));
        files.Add(assembly + ".meta", Utf8.GetBytes(DefaultMeta(StableGuid(assembly), "AssemblyDefinitionImporter")));
        ValidateExport(files);
        WriteGeneratedFiles(AbsoluteProjectPath(OutputPath), files);
        Debug.Log("[VRNet] Exported " + destinations.Count + " assets to " + OutputPath +
                  ". Entry scenes: Scenes/ServerDemoScene.unity and Scenes/ClientDemoScene.unity.");
    }

    /// <summary>Copies the export into Assets for an explicitly requested import/compile smoke test.</summary>
    [MenuItem("VRNet/Import Instructor Sample For Verification")]
    public static void ImportForVerification()
    {
        EnsureEditorReady();
        var source = AbsoluteProjectPath(OutputPath);
        if (!File.Exists(Path.Combine(source, ManifestName)))
            throw new InvalidOperationException("Export the instructor sample before the verification import.");
        var files = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
        {
            var relative = Normalize(file.Substring(source.Length + 1));
            ValidateRelativePath(relative);
            files.Add(relative, File.ReadAllBytes(file));
        }
        ValidateExport(files);
        WriteGeneratedFiles(AbsoluteProjectPath(VerificationImportPath), files);
        // The caller controls the refresh/compilation boundary, including in batch mode.
        Debug.Log("[VRNet] Copied sample to " + VerificationImportPath + ". Refresh AssetDatabase, then verify after compilation.");
    }

    [MenuItem("VRNet/Validate Exported Instructor Sample")]
    public static void Validate()
    {
        var source = AbsoluteProjectPath(OutputPath);
        if (!Directory.Exists(source)) throw new InvalidOperationException("No exported sample exists.");
        var files = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
            files.Add(Normalize(file.Substring(source.Length + 1)), File.ReadAllBytes(file));
        ValidateExport(files);
        Debug.Log("[VRNet] Sample GUIDs, script identities and dependency boundaries are valid.");
    }

    static SortedDictionary<string, byte[]> CollectDependencies(HashSet<string> scripts)
    {
        var files = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        var pending = new Queue<string>(ScenePaths.Concat(PrefabPaths).Concat(scripts.OrderBy(value => value, StringComparer.Ordinal)));
        pending.Enqueue("Assets/Settings/VRNetInstructorIcons-LICENSE.txt");
        var allowedPrefabs = new HashSet<string>(PrefabPaths.Skip(1).Select(AssetDatabase.AssetPathToGUID), StringComparer.OrdinalIgnoreCase);
        while (pending.Count > 0)
        {
            var path = Normalize(pending.Dequeue());
            if (files.ContainsKey(path)) continue;
            if (!path.StartsWith("Assets/", StringComparison.Ordinal))
            {
                ValidateExternalDependency(path);
                continue;
            }
            ValidateSourceAsset(path, scripts);
            var bytes = File.ReadAllBytes(path);
            bool networkList = path.EndsWith(".asset", StringComparison.OrdinalIgnoreCase) &&
                AssetDatabase.GetMainAssetTypeAtPath(path)?.FullName == "Unity.Netcode.NetworkPrefabsList";
            HashSet<string> retained = null;
            if (networkList)
            {
                var filtered = FilterNetworkPrefabList(Utf8.GetString(bytes), allowedPrefabs);
                bytes = Utf8.GetBytes(filtered);
                retained = new HashSet<string>(GuidReference.Matches(filtered).Cast<Match>().Select(match => match.Groups[1].Value),
                    StringComparer.OrdinalIgnoreCase);
            }
            files.Add(path, bytes);
            foreach (var dependency in AssetDatabase.GetDependencies(path, false))
            {
                if (dependency == path) continue;
                // The playground's default list contains unrelated prefabs. Its exported copy is explicitly limited.
                if (retained != null && !retained.Contains(AssetDatabase.AssetPathToGUID(dependency))) continue;
                pending.Enqueue(dependency);
            }
        }
        return files;
    }

    static void ValidateSourceAsset(string path, HashSet<string> scripts)
    {
        if (!File.Exists(path)) throw new InvalidOperationException("Missing sample dependency: " + path);
        if (path.StartsWith("Assets/ThirdParty/", StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith("Assets/Samples/", StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith("Assets/Oculus/", StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith("Assets/XR/", StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith("Assets/Plugins/", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Playground or SDK dependency cannot be exported: " + path);
        var extension = Path.GetExtension(path);
        if (extension == ".cs" && !scripts.Contains(path))
            throw new InvalidOperationException("Undeclared runtime script dependency: " + path);
        if (extension == ".unity" && !ScenePaths.Contains(path))
            throw new InvalidOperationException("Nonportable scene dependency: " + path);
        if (extension == ".prefab" && !PrefabPaths.Contains(path))
            throw new InvalidOperationException("Playground prefab dependency cannot be exported: " + path);
        if (extension == ".dll" || extension == ".asmdef" || extension == ".asmref")
            throw new InvalidOperationException("External assembly dependency cannot be exported: " + path);
    }

    static void ValidateExternalDependency(string path)
    {
        if (path == "Resources/unity_builtin_extra" || path == "Library/unity default resources") return;
        if (path.StartsWith("Packages/com.dsta.vrnet/", StringComparison.Ordinal) ||
            path.StartsWith("Packages/com.unity.netcode.gameobjects/", StringComparison.Ordinal) ||
            path.StartsWith("Packages/com.unity.inputsystem/", StringComparison.Ordinal) ||
            path.StartsWith("Packages/com.unity.ugui/", StringComparison.Ordinal) ||
            path.StartsWith("Packages/com.unity.transport/", StringComparison.Ordinal) ||
            path.StartsWith("Packages/com.unity.collections/", StringComparison.Ordinal) ||
            path.StartsWith("Packages/com.unity.render-pipelines.core/", StringComparison.Ordinal) ||
            path.StartsWith("Packages/com.unity.render-pipelines.universal/", StringComparison.Ordinal)) return;
        throw new InvalidOperationException("Unresolved or unsupported sample dependency: " + path);
    }

    static string MapDestination(string source)
    {
        if (source == ScenePaths[0]) return "Scenes/ServerDemoScene.unity";
        if (source == ScenePaths[1]) return "Scenes/ClientDemoScene.unity";
        if (source.StartsWith(DemoScripts, StringComparison.Ordinal)) return "Scripts/" + source.Substring(DemoScripts.Length);
        if (source.StartsWith("Assets/Prefabs/", StringComparison.Ordinal)) return source.Substring("Assets/".Length);
        if (source.StartsWith("Assets/Settings/", StringComparison.Ordinal)) return source.Substring("Assets/".Length);
        if (source == "Assets/DefaultNetworkPrefabs.asset") return "Settings/DefaultNetworkPrefabs.asset";
        return "Dependencies/" + source.Substring("Assets/".Length);
    }

    static string NamespaceSource(string source)
    {
        if (Regex.IsMatch(source, @"(?m)^\s*namespace\s"))
            throw new InvalidOperationException("Sample source already has a namespace; update the exporter explicitly.");
        return "// Generated from the playground sample by InstructorSampleExport.\nnamespace " + SampleNamespace + "\n{\n" + source.TrimEnd() + "\n}\n";
    }

    static string RewriteBehaviourIdentifiers(string text, Dictionary<string, string> scriptTypes)
    {
        return Regex.Replace(text, @"(?ms)^--- !u!114 &.*?(?=^--- |\z)", block =>
        {
            var script = Regex.Match(block.Value, @"m_Script:\s*\{[^}]*guid:\s*([a-fA-F0-9]{32})");
            if (!script.Success || !scriptTypes.TryGetValue(script.Groups[1].Value, out var name)) return block.Value;
            return Regex.Replace(block.Value, @"(?m)^(\s*m_EditorClassIdentifier:)[^\r\n]*",
                "$1 " + AssemblyName + "::" + SampleNamespace + "." + name);
        });
    }

    static string RemapSerializedText(string text, Dictionary<string, string> guidMap, HashSet<string> typeNames)
    {
        text = GuidReference.Replace(text, match => guidMap.TryGetValue(match.Groups[1].Value, out var replacement)
            ? match.Value.Substring(0, match.Value.Length - 32) + replacement : match.Value);
        foreach (var name in typeNames)
        {
            text = text.Replace("Assembly-CSharp::" + name, AssemblyName + "::" + SampleNamespace + "." + name);
            text = text.Replace(name + ", Assembly-CSharp", SampleNamespace + "." + name + ", " + AssemblyName);
        }
        return text;
    }

    static string FilterNetworkPrefabList(string text, HashSet<string> allowedGuids)
    {
        var list = Regex.Match(text, @"(?m)^  List:\s*\r?$");
        if (!list.Success) throw new InvalidOperationException("Unsupported NetworkPrefabsList serialization.");
        var header = Regex.Replace(text.Substring(0, list.Index + list.Length), @"(?m)^  IsDefault:.*$", "  IsDefault: 0").TrimEnd();
        var entries = Regex.Matches(text.Substring(list.Index + list.Length), @"(?ms)^  - Override:.*?(?=^  - Override:|\z)");
        var kept = new List<string>();
        var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match entry in entries)
        {
            var prefab = Regex.Match(entry.Value, @"(?m)^    Prefab:.*guid:\s*([a-fA-F0-9]{32})");
            if (!prefab.Success || !allowedGuids.Contains(prefab.Groups[1].Value)) continue;
            if (!Regex.IsMatch(entry.Value, @"^  - Override: 0\s"))
                throw new InvalidOperationException("The sample requires ordinary network prefab entries, without overrides.");
            if (found.Add(prefab.Groups[1].Value)) kept.Add(entry.Value.TrimEnd());
        }
        if (!found.SetEquals(allowedGuids))
            throw new InvalidOperationException("The network prefab list must contain VRNetAvatar and DemoSessionState.");
        return header + "\n" + string.Join("\n", kept) + "\n";
    }

    static void ValidateExport(SortedDictionary<string, byte[]> files)
    {
        var exportedGuids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in files.Where(pair => pair.Key.EndsWith(".meta", StringComparison.Ordinal)))
        {
            var owner = Regex.Match(Utf8.GetString(pair.Value), @"(?m)^guid:\s*([a-fA-F0-9]{32})\s*$");
            if (!owner.Success || !exportedGuids.Add(owner.Groups[1].Value))
                throw new InvalidOperationException("Missing or duplicate exported asset GUID: " + pair.Key);
        }
        foreach (var pair in files)
        {
            ValidateRelativePath(pair.Key);
            if (BinaryExtensions.Contains(Path.GetExtension(pair.Key))) continue;
            var text = Utf8.GetString(pair.Value);
            if (text.IndexOf('\0') >= 0) throw new InvalidOperationException("Use text serialization for sample assets: " + pair.Key);
            if (pair.Key.EndsWith(".md", StringComparison.OrdinalIgnoreCase) || pair.Key == ManifestName) continue;
            if (Regex.IsMatch(text, @"\b(?:OVR[A-Za-z0-9_]*|Oculus\.[\w.]+|Meta\.XR(?:\.[\w.]+)?|MetaXR[A-Za-z0-9_]*)\b"))
                throw new InvalidOperationException("Headset SDK type remains in sample: " + pair.Key);
            if (text.Contains("Assembly-CSharp") || Regex.IsMatch(text, @"[\""']Assets[/\\]"))
                throw new InvalidOperationException("Playground type or asset path remains in sample: " + pair.Key);
            foreach (Match reference in GuidReference.Matches(text))
            {
                var guid = reference.Groups[1].Value;
                if (exportedGuids.Contains(guid) || guid.StartsWith("0000000000000000", StringComparison.Ordinal)) continue;
                var dependency = AssetDatabase.GUIDToAssetPath(guid);
                if (dependency.StartsWith("Assets/", StringComparison.Ordinal))
                    throw new InvalidOperationException("External Assets reference in " + pair.Key + ": " + dependency);
                ValidateExternalDependency(dependency);
            }
        }
    }

    static string StableGuid(string relativePath)
    {
        ValidateRelativePath(Normalize(relativePath));
        using (var hash = SHA256.Create())
            return BitConverter.ToString(hash.ComputeHash(Utf8.GetBytes("com.dsta.vrnet/InstructorTraining/" + Normalize(relativePath))))
                .Replace("-", "").Substring(0, 32).ToLowerInvariant();
    }

    static void AddParentFolders(string path, HashSet<string> folders)
    {
        var parent = Normalize(Path.GetDirectoryName(path) ?? "");
        while (!string.IsNullOrEmpty(parent))
        {
            folders.Add(parent);
            parent = Normalize(Path.GetDirectoryName(parent) ?? "");
        }
    }

    static string FolderMeta(string guid) => "fileFormatVersion: 2\nguid: " + guid +
        "\nfolderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n";

    static string DefaultMeta(string guid, string importer = "DefaultImporter") => "fileFormatVersion: 2\nguid: " + guid +
        "\n" + importer + ":\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n";

    static void WriteGeneratedFiles(string root, SortedDictionary<string, byte[]> files)
    {
        root = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        foreach (var path in files.Keys) ValidateRelativePath(path);
        var manifestPath = Path.Combine(root, ManifestName);
        string[] previous = Array.Empty<string>();
        if (File.Exists(manifestPath))
        {
            var lines = File.ReadAllLines(manifestPath);
            if (lines.Length == 0 || lines[0] != ManifestHeader)
                throw new InvalidOperationException("Refusing to overwrite an unrecognized sample export manifest.");
            previous = lines.Skip(1).Where(line => !string.IsNullOrWhiteSpace(line)).ToArray();
            foreach (var path in previous) ValidateRelativePath(path);
        }
        files[ManifestName + ".meta"] = Utf8.GetBytes(DefaultMeta(StableGuid(ManifestName)));
        files[ManifestName] = Utf8.GetBytes(ManifestHeader + "\n" + string.Join("\n",
            files.Keys.Concat(new[] { ManifestName }).Distinct().OrderBy(value => value, StringComparer.Ordinal)) + "\n");
        foreach (var pair in files)
        {
            var target = ContainedPath(root, pair.Key);
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            if (!File.Exists(target) || !File.ReadAllBytes(target).SequenceEqual(pair.Value)) File.WriteAllBytes(target, pair.Value);
        }
        // Only files owned by our previous manifest are removed. Never recursively delete a directory.
        foreach (var stale in previous.Where(path => !files.ContainsKey(path)))
        {
            var target = ContainedPath(root, stale);
            if (File.Exists(target)) File.Delete(target);
        }
    }

    static void ValidateRelativePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || Path.IsPathRooted(path) || path.Contains(":") || path.Contains("\\") ||
            path.Split('/').Any(part => part.Length == 0 || part == "." || part == ".."))
            throw new InvalidOperationException("Invalid sample-relative path: " + path);
    }

    static string ContainedPath(string root, string relative)
    {
        ValidateRelativePath(relative);
        var result = Path.GetFullPath(Path.Combine(root, relative));
        if (!result.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Sample file escapes its destination: " + relative);
        return result;
    }

    static string Normalize(string value) => value.Replace('\\', '/');
    static string AbsoluteProjectPath(string relative) => Path.GetFullPath(Path.Combine(Application.dataPath, "..", relative));
    static void EnsureEditorReady()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
            throw new InvalidOperationException("Stop Play mode and wait for compilation before exporting or importing the sample.");
    }
}
