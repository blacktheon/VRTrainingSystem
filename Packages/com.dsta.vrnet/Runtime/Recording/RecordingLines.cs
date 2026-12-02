using System;
using System.IO;
using System.Threading;

namespace DSTA.VRNet.Recording
{
    /// <summary>Byte offsets independent of StreamReader buffering, with a hard allocation limit per line.</summary>
    internal sealed class RecordingLines
    {
        readonly FileStream _stream;
        readonly byte[] _buffer = new byte[32768];
        int _at, _count;
        internal long Position => _stream.Position - _count + _at;
        internal bool Terminated { get; private set; }
        internal RecordingLines(FileStream stream) { _stream = stream; }
        internal void Seek(long offset) { _stream.Position = offset; _at = _count = 0; }

        internal string Read(CancellationToken token = default, int maximumBytes = RecordingFormat.MaximumLineBytes)
        {
            using var line = new MemoryStream();
            Terminated = false;
            while (true)
            {
                token.ThrowIfCancellationRequested();
                if (_at == _count)
                {
                    _count = _stream.Read(_buffer, 0, _buffer.Length); _at = 0;
                    if (_count == 0) break;
                }
                int end = _at;
                while (end < _count && _buffer[end] != '\n') end++;
                int size = end - _at;
                if (line.Length + size > maximumBytes) throw new InvalidDataException("A recording line exceeds its size limit.");
                line.Write(_buffer, _at, size); _at = end;
                if (_at < _count) { _at++; Terminated = true; break; }
            }
            if (line.Length == 0 && !Terminated) return null;
            var bytes = line.GetBuffer();
            int length = (int)line.Length;
            if (length > 0 && bytes[length - 1] == '\r') length--;
            try { return RecordingFormat.Utf8.GetString(bytes, 0, length); }
            catch (ArgumentException e) { throw new InvalidDataException("The recording is not valid UTF-8.", e); }
        }
    }
}
