using System;

namespace DSTA.VRNet.Training
{
    /// <summary>Offline timeline time, independent of recording sample rate and Unity timeScale.</summary>
    public sealed class TrainingPlaybackClock
    {
        public double Time { get; private set; }
        public double Duration { get; private set; }
        public double Available { get; private set; }
        public double Speed { get; private set; } = 1;
        public bool Complete { get; private set; }
        public bool Playing { get; private set; }
        public bool Waiting => Playing && !Complete && Time >= Available;

        public void SetAvailable(double duration, double available, bool complete)
        {
            if (!Finite(duration) || !Finite(available)) return;
            Duration = Math.Max(0, duration);
            Available = Math.Clamp(available, 0, Duration);
            Complete = complete;
            Time = Math.Min(Time, Available);
        }
        public void Seek(double time)
        {
            if (Finite(time)) Time = Math.Clamp(time, 0, Available);
            Playing = false;
        }
        public void SetPlaying(bool playing) => Playing = playing && (!Complete || Time < Duration);
        public void SetSpeed(double speed)
        {
            if (Finite(speed)) Speed = Math.Clamp(speed, .25, 4);
        }
        public void Advance(double deltaTime)
        {
            if (!Playing || !Finite(deltaTime) || deltaTime <= 0) return;
            Time = Math.Min(Available, Time + deltaTime * Speed);
            if (Complete && Time >= Duration) Playing = false;
        }
        static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
    }
}
