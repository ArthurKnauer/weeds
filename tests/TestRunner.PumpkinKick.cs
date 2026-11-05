using System;
using System.Collections.Generic;
using Godot;

namespace Meadow.Tests;

// Tests of ball flight, rolling prediction, sound, stun and the kicking leg's swing.
// Marked [Test], run by TestRunner.
public partial class TestRunner
{
    private const float KickDt = 1f / 60f;

    [Test("Pumpkin arc: the launch velocity lands the pumpkin where it aims, after the flight time, also uphill and downhill")]
    private static void PumpkinArcLands()
    {
        const float g = 9.8f;
        foreach ((Vector3 from, Vector3 to) in new[]
        {
            (new Vector3(15f, 0.15f, 0f), new Vector3(0f, 0.9f, 0f)),
            (new Vector3(0f, 3f, 0f), new Vector3(-4f, -1f, 7f)),
            (new Vector3(2f, 0f, 2f), new Vector3(2f, 1f, 2f)), // straight up
        })
        {
            Vector3 v = PumpkinKicks.Launch(from, to, g, 0.5f, 0.06f);
            float t = PumpkinKicks.FlightSeconds(new Vector2(to.X - from.X, to.Z - from.Z).Length(), 0.5f, 0.06f);
            Vector3 landed = from + v * t + new Vector3(0f, -0.5f * g * t * t, 0f);
            Check(landed.DistanceTo(to) < 1e-3f, $"from {from} to {to}: landed at {landed}");
            Check(v.Y > 0f, $"from {from} to {to}: thrown {v}, expected upwards (an arc)");
        }
        Check(Mathf.IsEqualApprox(PumpkinKicks.FlightSeconds(15f, 0.5f, 0.06f), 1.4f), "15 m flies 1.4 s");
    }

    [Test("Kick swing: the leg rests at both ends, is back before the contact and through just after it")]
    private static void KickSwingShape()
    {
        float c = MobRig.KickContactShare;
        Check(MathF.Abs(MobRig.KickSwing(0f)) < 1e-5f && MathF.Abs(MobRig.KickSwing(1f)) < 1e-5f, "the leg doesn't rest at the ends");
        Check(MobRig.KickSwing(c - 0.12f) < -0.5f, $"before the contact the leg is at {Mathf.RadToDeg(MobRig.KickSwing(c - 0.12f)):F0}°, expected back");
        Check(MobRig.KickSwing(c + 0.05f) > 1f, $"after the contact the leg is at {Mathf.RadToDeg(MobRig.KickSwing(c + 0.05f)):F0}°, expected through");
        float last = MobRig.KickSwing(0f);
        for (float u = 0.01f; u <= 1f; u += 0.01f)
        {
            float now = MobRig.KickSwing(u);
            Check(MathF.Abs(now - last) < 0.4f, $"the swing jumps at {u:F2}: {last:F2} to {now:F2}");
            last = now;
        }
    }

    [Test("Pumpkin bounce sound: silent under the least speed, louder with the speed in amplitude, capped at full")]
    private static void PumpkinHitVolume()
    {
        Check(PumpkinAudio.HitVolumeDb(0.9f, 1f, 10f, -4f) == null, "a bounce under 1 m/s made a sound");
        Check(PumpkinAudio.HitVolumeDb(0f, 0f, 10f, -4f) == null, "no bounce at all made a sound");
        Check(Mathf.IsEqualApprox(PumpkinAudio.HitVolumeDb(10f, 1f, 10f, -4f) ?? 99f, -4f), "full speed isn't the full volume");
        Check(Mathf.IsEqualApprox(PumpkinAudio.HitVolumeDb(20f, 1f, 10f, -4f) ?? 99f, -4f), "faster than full is louder than full");
        Check(MathF.Abs((PumpkinAudio.HitVolumeDb(1f, 1f, 10f, -4f) ?? 99f) - -24f) < 0.01f, "a tenth of the full speed isn't 20 dB quieter");
        Check(PumpkinAudio.HitVolumeDb(5f, 1f, 10f, -4f) < PumpkinAudio.HitVolumeDb(6f, 1f, 10f, -4f), "a faster bounce isn't louder");
    }

    [Test("Pumpkin prediction: a rolling ball goes on at its speed, slowing by the deceleration until it stops")]
    private static void PumpkinPredicts()
    {
        Vector2 at = PumpkinKicks.Predict(new Vector2(1f, 2f), new Vector2(4f, 0f), 0f, 0.5f);
        Check(at.DistanceTo(new Vector2(3f, 2f)) < 1e-5f, $"without slowing: {at}, expected (3, 2)");
        at = PumpkinKicks.Predict(Vector2.Zero, new Vector2(0f, 4f), 2f, 1f);
        Check(at.DistanceTo(new Vector2(0f, 3f)) < 1e-5f, $"slowing 2 m/s² for 1 s from 4 m/s: {at}, expected 3 m");
        at = PumpkinKicks.Predict(Vector2.Zero, new Vector2(0f, 4f), 2f, 10f);
        Check(at.DistanceTo(new Vector2(0f, 4f)) < 1e-5f, $"long after it stopped: {at}, expected 4 m (v²/2a)");
        Check(PumpkinKicks.Predict(Vector2.One, Vector2.Zero, 2f, 3f) == Vector2.One, "a still ball moved");
    }



    [Test("Ball stun: a pumpkin flying into a skeleton stuns it and knocks it away from the pumpkin; a mummy not")]
    private static void BallStunsSkeleton()
    {
        MobKindSettings[] kinds = MobKindSettings.Defaults();
        MobStore store = StandingMobs(MobKind.Skeleton, new Vector2(5f, 0f));
        var senses = new MobSenses { Player = new Vector2(-30f, 0f), PlayerRadius = 0.3f, PlayerHeight = 1.73f };
        Check(MobBrain.StunFrom(store, 0, kinds[(int)MobKind.Skeleton], new Vector2(4f, 0f), new Vector2(10f, 0f)), "not stunned");
        Check(store.Action[0] == MobAction.Stunned && store.Flight[0].X > 0f, $"{store.Action[0]}, flying {store.Flight[0]}: expected stunned, knocked along +X");
        for (int n = 0; n < 90; n++)
        {
            MobBrain.Decide(store, kinds, senses, KickDt);
            store.Position[0] += store.Desired[0]; // no world: moved by its wanted step
        }
        Check(store.Position[0].X > 5f + 2f, $"knocked to {store.Position[0]}, expected 2 m and more along +X");
        MobStore mummy = StandingMobs(MobKind.Mummy, new Vector2(5f, 0f));
        Check(!MobBrain.StunFrom(mummy, 0, kinds[(int)MobKind.Mummy], new Vector2(4f, 0f), new Vector2(10f, 0f)), "a mummy was stunned");
    }






}
