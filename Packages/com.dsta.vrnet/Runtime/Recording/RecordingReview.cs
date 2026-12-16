using System;
using System.Collections.Generic;
using System.IO;
using DSTA.VRNet.Archive;

namespace DSTA.VRNet.Recording
{
    [Serializable]
    public sealed class ReviewBookmark
    {
        public double Time;
        public string Id, Note, ActorId;
    }

    [Serializable]
    public sealed class InstructorAssessment
    {
        public string ActorId, Note;
        public int Rating;
    }

    /// <summary>Local annotations stay separate from immutable recordings and PC suggestions.</summary>
    public sealed class RecordingReview
    {
        [Serializable] sealed class Notes
        {
            public string Id;
            public List<ReviewBookmark> Bookmarks = new();
            public List<InstructorAssessment> Assessments = new();
            public List<string> Dismissed = new();
        }

        readonly string _path;
        readonly Notes _notes;
        public IReadOnlyList<ReviewBookmark> Bookmarks => _notes.Bookmarks;
        public IReadOnlyList<InstructorAssessment> Assessments => _notes.Assessments;
        public bool Dismissed(string flagId) => _notes.Dismissed.Contains(flagId);

        internal RecordingReview(string path, string id)
        {
            _path = path;
            _notes = File.Exists(path) ? RecordingFormat.Parse<Notes>(File.ReadAllText(path)) : new Notes { Id = id };
            if (_notes == null || _notes.Id != id || _notes.Bookmarks == null || _notes.Assessments == null || _notes.Dismissed == null)
                throw new InvalidDataException("Invalid recording notes.");
        }

        public void Bookmark(double time, string note = "", string actorId = "")
        {
            if (!double.IsFinite(time) || time < 0 || (note?.Length ?? 0) > 1024 || (actorId?.Length ?? 0) > 1024)
                throw new ArgumentException("Invalid bookmark.");
            _notes.Bookmarks.Add(new ReviewBookmark { Id = Guid.NewGuid().ToString("N"), Time = time, Note = note ?? "", ActorId = actorId ?? "" });
            _notes.Bookmarks.Sort((a,b) => a.Time.CompareTo(b.Time));
            Save();
        }

        public void EditBookmark(string id, string note)
        {
            if ((note?.Length ?? 0) > 1024) throw new ArgumentException(nameof(note));
            var item = _notes.Bookmarks.Find(b => b.Id == id) ?? throw new ArgumentException(nameof(id));
            item.Note = note ?? "";
            Save();
        }

        public void RemoveBookmark(string id)
        {
            if (_notes.Bookmarks.RemoveAll(b => b.Id == id) != 0) Save();
        }

        public void Assess(string actorId, int rating, string note)
        {
            if (string.IsNullOrWhiteSpace(actorId) || actorId.Length > 1024 || rating < -1 || rating > 2 || (note?.Length ?? 0) > 1024)
                throw new ArgumentException("Use a participant ID and -1 (unrated), 0, 1 or 2.");
            _notes.Assessments.RemoveAll(a => a.ActorId == actorId);
            _notes.Assessments.Add(new InstructorAssessment { ActorId = actorId, Rating = rating, Note = note ?? "" });
            Save();
        }

        public void Dismiss(string flagId)
        {
            if (string.IsNullOrEmpty(flagId) || flagId.Length > 128) throw new ArgumentException(nameof(flagId));
            if (Dismissed(flagId)) return;
            _notes.Dismissed.Add(flagId);
            Save();
        }

        void Save()
        {
            lock (RecordingFiles.Gate)
            {
                if (!Directory.Exists(Path.GetDirectoryName(_path))) Directory.CreateDirectory(Path.GetDirectoryName(_path));
                ArchiveFiles.WriteAtomic(_path, RecordingFormat.Json(_notes));
            }
        }
    }

    public sealed partial class RecordingStore
    {
        public string DirectoryPath => _directory;
        public RecordingReview Review(string id)
        {
            var key = RecordingFormat.Id(id);
            lock (RecordingFiles.Gate)
            {
                if (!File.Exists(PathFor(key)) && !File.Exists(PartialPath(key)) && !RecordingFiles.Protected(PathFor(key)))
                    throw new FileNotFoundException("Recording missing.");
                return new RecordingReview(Path.Combine(_directory, key + ".notes.json"), key);
            }
        }
    }
}
