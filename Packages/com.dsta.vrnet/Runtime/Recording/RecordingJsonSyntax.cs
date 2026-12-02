using System.IO;

namespace DSTA.VRNet.Recording
{
    // JsonUtility intentionally tolerates missing fields. Validate JSON grammar first so
    // truncated objects, trailing input, NaN and excessive nesting cannot be accepted as snapshots.
    internal sealed class RecordingJsonSyntax
    {
        readonly string _text;
        int _at;
        RecordingJsonSyntax(string text) { _text = text; }

        internal static void Validate(string text)
        {
            if (string.IsNullOrEmpty(text)) throw new InvalidDataException("Empty JSON.");
            var parser = new RecordingJsonSyntax(text);
            parser.Space();
            if (parser._at == text.Length || text[parser._at] != '{') throw new InvalidDataException("A JSON object is required.");
            parser.Value(0); parser.Space();
            if (parser._at != text.Length) throw new InvalidDataException("Unexpected data after JSON.");
        }

        void Value(int depth)
        {
            if (depth > 64) Fail();
            Space();
            if (_at >= _text.Length) Fail();
            char c = _text[_at];
            if (c == '{')
            {
                _at++; Space(); if (Take('}')) return;
                do { Space(); String(); Space(); Need(':'); Value(depth + 1); Space(); if (Take('}')) return; Need(','); } while (true);
            }
            if (c == '[')
            {
                _at++; Space(); if (Take(']')) return;
                do { Value(depth + 1); Space(); if (Take(']')) return; Need(','); } while (true);
            }
            if (c == '"') { String(); return; }
            if (c == 't') { Literal("true"); return; }
            if (c == 'f') { Literal("false"); return; }
            if (c == 'n') { Literal("null"); return; }
            Take('-');
            if (!Take('0')) { if (_at >= _text.Length || _text[_at] < '1' || _text[_at] > '9') Fail(); Digits(); }
            if (Take('.')) { RequireDigit(); Digits(); }
            if (Take('e') || Take('E')) { if (!Take('+')) Take('-'); RequireDigit(); Digits(); }
        }

        void String()
        {
            Need('"');
            while (_at < _text.Length)
            {
                char c = _text[_at++];
                if (c == '"') return;
                if (c < ' ') Fail();
                if (c != '\\') continue;
                if (_at >= _text.Length) Fail();
                c = _text[_at++];
                if (c == 'u')
                {
                    for (int i = 0; i < 4; i++)
                    {
                        if (_at >= _text.Length) Fail();
                        c = _text[_at++];
                        if (!(c >= '0' && c <= '9' || c >= 'a' && c <= 'f' || c >= 'A' && c <= 'F')) Fail();
                    }
                }
                else if (c != '"' && c != '\\' && c != '/' && c != 'b' && c != 'f' && c != 'n' && c != 'r' && c != 't') Fail();
            }
            Fail();
        }

        void Literal(string value) { foreach (char c in value) Need(c); }
        void Space() { while (_at < _text.Length && (_text[_at] == ' ' || _text[_at] == '\t' || _text[_at] == '\r' || _text[_at] == '\n')) _at++; }
        void Digits() { while (_at < _text.Length && _text[_at] >= '0' && _text[_at] <= '9') _at++; }
        void RequireDigit() { if (_at >= _text.Length || _text[_at] < '0' || _text[_at] > '9') Fail(); }
        bool Take(char c) { if (_at >= _text.Length || _text[_at] != c) return false; _at++; return true; }
        void Need(char c) { if (!Take(c)) Fail(); }
        static void Fail() => throw new InvalidDataException("Malformed or excessively nested JSON.");
    }
}
