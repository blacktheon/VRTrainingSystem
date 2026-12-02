using System;
using NUnit.Framework;

public class DemoPlaybackClockTests
{
    [Test]
    public void ClockWaitsAtLoadedBoundaryAndUserSeekPauses()
    {
        var type = Type.GetType("DSTA.VRNet.Training.TrainingPlaybackClock, DSTA.VRNet");
        Assert.That(type, Is.Not.Null, "The passive replay clock is missing.");
        var clock = Activator.CreateInstance(type);
        void Call(string name, params object[] values) => type.GetMethod(name).Invoke(clock, values);
        T Read<T>(string name) => (T)type.GetProperty(name).GetValue(clock);
        Call("SetAvailable", 60d, 2d, false);
        Call("SetPlaying", true);
        Call("SetSpeed", 4d);
        Call("Advance", 1d);
        Assert.That(Read<double>("Time"), Is.EqualTo(2));
        Assert.That(Read<bool>("Playing"), Is.True, "Loading should wait, not discard play intent.");
        Call("SetAvailable", 60d, 20d, false);
        Call("Advance", 1d);
        Assert.That(Read<double>("Time"), Is.EqualTo(6));
        Call("Seek", 55d);
        Assert.That(Read<double>("Time"), Is.EqualTo(20));
        Assert.That(Read<bool>("Playing"), Is.False);
        Call("SetAvailable", 60d, 60d, true);
        Call("Seek", 59d);
        Call("SetPlaying", true);
        Call("Advance", 10d);
        Assert.That(Read<double>("Time"), Is.EqualTo(60));
        Assert.That(Read<bool>("Playing"), Is.False);
    }
}
