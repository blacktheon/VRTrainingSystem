using System;
using NUnit.Framework;
using UnityEngine;

public class DemoTouchStabilityTests
{
    [Test]
    public void StationaryNoiseDoesNotOrbitButSlowMotionAccumulates()
    {
        var type = Type.GetType("DSTA.VRNet.Training.TouchOrbitFilter, DSTA.VRNet");
        Assert.That(type, Is.Not.Null, "The reusable touch stability filter is missing.");
        var filter = Activator.CreateInstance(type);
        type.GetMethod("Reset").Invoke(filter, new object[] { Vector2.zero });
        Vector2 Step(Vector2 point) => (Vector2)type.GetMethod("Step").Invoke(filter, new object[] { point, 1f / 60 });
        for (int i = 0; i < 600; i++)
            Assert.That(Step(new Vector2(i % 2 == 0 ? 4 : -4, 2)).magnitude, Is.Zero);
        var total = Vector2.zero;
        for (int i = 0; i < 120; i++) total += Step(new Vector2(i * .5f, 0));
        Assert.That(total.x, Is.GreaterThan(35), "Slow intentional movement must accumulate beyond the noise band.");
        type.GetMethod("Reset").Invoke(filter, new object[] { new Vector2(300, 200) });
        Assert.That(Step(new Vector2(300, 200)), Is.EqualTo(Vector2.zero), "Finger/pinch transitions must reset the baseline.");
    }
}
