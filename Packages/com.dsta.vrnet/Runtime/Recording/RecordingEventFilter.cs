using System;
using System.Collections.Generic;

namespace DSTA.VRNet.Recording
{
    /// <summary>One instance per reader and worker. Retains only row numbers as the index grows.</summary>
    public sealed class RecordingEventFilter
    {
        readonly List<int> _matching = new();
        IReadOnlyList<RecordedOperation> _source;
        string _actor;
        bool _important;
        int _cursor;
        public int Count => _matching.Count;
        public RecordedOperation this[int index] => _source[_matching[index]];

        public void Update(IReadOnlyList<RecordedOperation> source, string actorId, bool importantOnly, int maxRows = 128)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            if (maxRows < 1) throw new ArgumentOutOfRangeException(nameof(maxRows));
            if (!ReferenceEquals(source,_source) || actorId != _actor || _important != importantOnly || _cursor > source.Count)
            {
                _actor = actorId; _important = importantOnly; _source = source;
                _cursor = 0; _matching.Clear();
            }
            int count = source.Count;
            while (_cursor < count && maxRows-- > 0)
            {
                var op = source[_cursor];
                if ((!importantOnly || op.Important) && (string.IsNullOrEmpty(actorId) || actorId == op.ActorId))
                    _matching.Add(_cursor);
                _cursor++;
            }
        }
    }
}
