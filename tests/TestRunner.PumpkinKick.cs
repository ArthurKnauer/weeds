using System;
using System.Collections.Generic;
using Godot;

namespace Meadow.Tests;

// Tests of the pumpkin kick (scripts/PumpkinKicks.cs, MobBrain.Kick): the ballistic arc lands where
// it aims, the planner sends the skeleton closest to a resting pumpkin when the player is 10–20 m
// off and no other, the kicker goes round to the far side and kicks at the player, a hit stops it,
// and the kicking leg's swing. Marked [Test], run by TestRunner.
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

    // The player at the origin; a resting pumpkin (id 7) at 15 m along +X.
    private static readonly KickablePumpkin Resting15 = new(7, new Vector2(15f, 0f), PumpkinState.Resting);

    [Test("Pumpkin planner: the player 10–20 m off sends the skeleton closest to a resting pumpkin, one per pumpkin; not too near, not flying, not a zombie")]
    private static void PumpkinPlannerPicksClosest()
    {
        MobKindSettings[] kinds = MobKindSettings.Defaults();
        var claimed = new int[4];
        MobStore store = StandingMobs(MobKind.Skeleton, new Vector2(20f, 0f), new Vector2(16f, 1f), new Vector2(40f, 0f));
        int started = PumpkinKicks.Plan(store, kinds, [Resting15], Vector2.Zero, claimed);
        Check(started == 1 && store.Action[1] == MobAction.Kick && store.KickPumpkin[1] == 7,
            $"started {started}, actions {store.Action[0]}, {store.Action[1]}, {store.Action[2]}: expected the one 1.4 m from it to kick");
        Check(store.Action[0] != MobAction.Kick && store.Action[2] != MobAction.Kick, "a second skeleton went for the same pumpkin");
        Check(PumpkinKicks.Plan(store, kinds, [Resting15], Vector2.Zero, claimed) == 0 && store.Action[0] != MobAction.Kick,
            "a second frame sent another skeleton to the taken pumpkin");
        PumpkinKicks.Plan(store, kinds, [], Vector2.Zero, claimed);
        Check(store.Action[1] != MobAction.Kick, "its pumpkin gone, the skeleton still goes for it");

        MobStore near = StandingMobs(MobKind.Skeleton, new Vector2(16f, 0f));
        Check(PumpkinKicks.Plan(near, kinds, [Resting15], new Vector2(10f, 0f), claimed) == 0, "the player 6 m off started a kick (from 10 m)");
        Check(PumpkinKicks.Plan(near, kinds, [Resting15], new Vector2(-10f, 0f), claimed) == 0, "the player 26 m off started a kick (to 20 m)");
        Check(PumpkinKicks.Plan(near, kinds, [Resting15 with { State = PumpkinState.Flying }], Vector2.Zero, claimed) == 0, "a flying pumpkin drew a skeleton");
        Check(PumpkinKicks.Plan(near, kinds, [Resting15 with { Position = new Vector2(27f, 0f) }], Vector2.Zero, claimed) == 0,
            "a skeleton 11 m from the pumpkin went for it (within 10 m)");
        MobStore zombies = StandingMobs(MobKind.Zombie, new Vector2(16f, 0f));
        Check(PumpkinKicks.Plan(zombies, kinds, [Resting15], Vector2.Zero, claimed) == 0, "a zombie kicks");
        near.Action[0] = MobAction.Stunned;
        Check(PumpkinKicks.Plan(near, kinds, [Resting15], Vector2.Zero, claimed) == 0, "a stunned skeleton was sent");
    }

    // Steps the brain with the planner before it, moving each mob by its wanted step (no world), until a
    // kick meets the pumpkin or the frames run out. Returns the kick, or null.
    private static MobEvent? RunKick(MobStore store, MobKindSettings[] kinds, in MobSenses senses, int frames, KickablePumpkin pumpkin)
    {
        var events = new List<MobEvent>();
        var claimed = new int[1];
        for (int n = 0; n < frames; n++)
        {
            PumpkinKicks.Plan(store, kinds, [pumpkin], senses.Player, claimed);
            events.Clear();
            MobBrain.Decide(store, kinds, senses, KickDt, events);
            for (int i = 0; i < store.Count; i++)
                store.Position[i] += store.Desired[i];
            foreach (MobEvent happened in events)
                if (happened.What == MobEventKind.Kicked)
                    return happened;
        }
        return null;
    }

    [Test("Pumpkin kick: a skeleton between the pumpkin and the player goes round to the far side, faces the player and kicks it; copying doesn't stop it")]
    private static void SkeletonKicksFromBehind()
    {
        MobKindSettings[] kinds = MobKindSettings.Defaults();
        // 14 m from the player: inside its 15 m mimic radius, 1 m in front of the pumpkin.
        MobStore store = StandingMobs(MobKind.Skeleton, new Vector2(14f, 0f));
        var senses = new MobSenses { Player = Vector2.Zero, Heading = Mathf.Pi / 2f, PlayerRadius = 0.3f, PlayerHeight = 1.73f };
        MobEvent? kick = RunKick(store, kinds, senses, 600, Resting15);
        Check(kick != null, $"no kick within 10 s; it does {store.Action[0]} at {store.Position[0]}");
        if (kick == null)
            return;
        Check(kick.Value.Pumpkin == 7, $"the kick names pumpkin {kick.Value.Pumpkin}, expected 7");
        Vector2 at = store.Position[0];
        float stand = kinds[(int)MobKind.Skeleton].Radius + PumpkinKicks.Radius + MobBrain.KickGap;
        Check(Mathf.Abs(at.X - (15f + stand)) < 0.2f && Mathf.Abs(at.Y) < 0.2f, $"kicked from {at}, expected behind the pumpkin at ({15f + stand:F2}, 0)");
        Check(Mathf.Abs(MobBrain.WrapAngle(store.Heading[0] + Mathf.Pi / 2f)) < 0.01f, $"kicked facing {Mathf.RadToDeg(store.Heading[0]):F0}°, expected the player (-X, -90°)");
        Check(store.Act[0] == MobAct.Kick, "no kick act at the contact");
        // The kick plays out, then the skeleton is free again (copying the player within 15 m).
        DecideFrames(store, kinds, senses, 60);
        Check(store.Action[0] != MobAction.Kick, "still kicking 1 s after the contact");
    }

    [Test("Pumpkin kick: a hit on the way stuns the kicker and ends its kick")]
    private static void HitStopsKick()
    {
        MobKindSettings[] kinds = MobKindSettings.Defaults();
        MobStore store = StandingMobs(MobKind.Skeleton, new Vector2(1.5f, 0f));
        var senses = new MobSenses { Player = Vector2.Zero, Heading = Mathf.Pi / 2f, PlayerRadius = 0.3f, PlayerHeight = 1.73f };
        MobBrain.BeginKick(store, 0, kinds[(int)MobKind.Skeleton], 7, new Vector2(5f, 0f));
        MobBrain.Decide(store, kinds, senses with { Attack = HitAlongX }, KickDt);
        Check(store.Action[0] == MobAction.Stunned, $"hit while kicking: {store.Action[0]}");
    }

    [Test("Kick swing: the leg rests at both ends, is back before the contact and through just after it")]
    private static void KickSwingShape()
    {
        float c = MobActs.KickContactShare;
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

    [Test("Pumpkin chase: a bouncing ball draws the free skeleton nearest it within 30 m wherever the player is, aiming ahead of the ball, not its last kicker; one nobody hit or a flying one draws nobody")]
    private static void LooseBallDrawsNearest()
    {
        MobKindSettings[] kinds = MobKindSettings.Defaults();
        var claimed = new int[2];
        // The player 3 m from the ball: too near for a resting one, not for a bouncing one.
        var loose = new KickablePumpkin(3, new Vector2(3f, 0f), PumpkinState.Loose, new Vector2(2f, 0f), PumpkinKicks.PlayerHitter);
        MobStore store = StandingMobs(MobKind.Skeleton, new Vector2(3f, 8f), new Vector2(3f, 5f), new Vector2(3f, -40f));
        int started = PumpkinKicks.Plan(store, kinds, [loose], Vector2.Zero, claimed, 1.2f);
        Check(started == 1 && store.Action[1] == MobAction.Kick && store.KickPumpkin[1] == 3,
            $"started {started}, actions {store.Action[0]}, {store.Action[1]}, {store.Action[2]}: expected the one 5 m off to chase it");
        Check(store.KickSpot[1].X > 3.5f && Mathf.Abs(store.KickSpot[1].Y) < 1e-4f, $"it aims at {store.KickSpot[1]}, expected ahead of the ball along +X");
        Check(store.Action[0] != MobAction.Kick, "a second skeleton chased the same ball");

        // The one that kicked it last stays put; the next nearest goes. Nobody hit it: nobody goes.
        MobStore kicked = StandingMobs(MobKind.Skeleton, new Vector2(3f, 8f), new Vector2(3f, 5f));
        PumpkinKicks.Plan(kicked, kinds, [loose with { LastHitter = kicked.Id[1] }], Vector2.Zero, claimed, 1.2f);
        Check(kicked.Action[1] != MobAction.Kick && kicked.Action[0] == MobAction.Kick,
            $"last kicked by the nearer one: {kicked.Action[0]}, {kicked.Action[1]}, expected the farther one to chase it");
        MobStore untouched = StandingMobs(MobKind.Skeleton, new Vector2(3f, 5f));
        Check(PumpkinKicks.Plan(untouched, kinds, [loose with { LastHitter = PumpkinKicks.NoHitter }], Vector2.Zero, claimed, 1.2f) == 0,
            "a rolling ball nobody hit drew a skeleton");

        MobStore far = StandingMobs(MobKind.Skeleton, new Vector2(3f, 31f));
        Check(PumpkinKicks.Plan(far, kinds, [loose], Vector2.Zero, claimed, 1.2f) == 0, "a skeleton 31 m off chased it (within 30 m)");
        MobStore near = StandingMobs(MobKind.Skeleton, new Vector2(3f, 2f));
        Check(PumpkinKicks.Plan(near, kinds, [loose with { State = PumpkinState.Flying }], Vector2.Zero, claimed, 1.2f) == 0, "a ball in its first flight drew a skeleton");
        // Hit away by the player (flying again) before the kick began: the chase ends.
        PumpkinKicks.Plan(near, kinds, [loose], Vector2.Zero, claimed, 1.2f);
        PumpkinKicks.Plan(near, kinds, [loose with { State = PumpkinState.Flying }], Vector2.Zero, claimed, 1.2f);
        Check(near.Action[0] != MobAction.Kick, "the ball flew off and the skeleton still goes for it");
    }

    [Test("Ball stun: a pumpkin flying into a skeleton stuns it and knocks it away from the pumpkin; a squashed one or a zombie not")]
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
        store.Action[0] = MobAction.Squashed;
        Check(!MobBrain.StunFrom(store, 0, kinds[(int)MobKind.Skeleton], new Vector2(4f, 0f), new Vector2(10f, 0f)), "a squashed skeleton was stunned");
        MobStore zombie = StandingMobs(MobKind.Zombie, new Vector2(5f, 0f));
        Check(!MobBrain.StunFrom(zombie, 0, kinds[(int)MobKind.Zombie], new Vector2(4f, 0f), new Vector2(10f, 0f)), "a zombie was stunned");
    }

    [Test("Pumpkin chase: a moving ball draws a skeleton off copying the player; once a second the nearest takes the chase over, not mid-swing")]
    private static void LooseBallOverridesAndRepicks()
    {
        MobKindSettings[] kinds = MobKindSettings.Defaults();
        var chasers = new int[1];
        var loose = new KickablePumpkin(3, new Vector2(3f, 0f), PumpkinState.Loose, Vector2.Zero, PumpkinKicks.PlayerHitter);
        MobStore store = StandingMobs(MobKind.Skeleton, new Vector2(3f, 8f), new Vector2(3f, 20f));
        store.Action[0] = MobAction.Mimic;
        PumpkinKicks.Plan(store, kinds, [loose], Vector2.Zero, chasers);
        Check(store.Action[0] == MobAction.Kick, $"the copying skeleton nearest it does {store.Action[0]}, expected it to go for the ball");

        // The other one comes nearer: without a re-pick the chase stays, with one it changes hands.
        store.Position[1] = new Vector2(3f, 2f);
        PumpkinKicks.Plan(store, kinds, [loose], Vector2.Zero, chasers);
        Check(store.Action[0] == MobAction.Kick && store.Action[1] != MobAction.Kick, "the chase changed hands between re-picks");
        PumpkinKicks.Plan(store, kinds, [loose with { Repick = true }], Vector2.Zero, chasers);
        Check(store.Action[1] == MobAction.Kick && store.Action[0] != MobAction.Kick,
            $"after a re-pick: {store.Action[0]}, {store.Action[1]}, expected the nearer one to chase and the other to stop");

        // Mid-swing the chaser keeps its kick, a nearer one or not.
        store.Act[1] = MobAct.Kick;
        store.Position[0] = new Vector2(3f, 1f);
        PumpkinKicks.Plan(store, kinds, [loose with { Repick = true }], Vector2.Zero, chasers);
        Check(store.Action[1] == MobAction.Kick && store.Action[0] != MobAction.Kick, "a skeleton mid-swing lost its ball");
        store.Act[1] = MobAct.None;

        // A stunned one isn't drawn.
        MobStore stunned = StandingMobs(MobKind.Skeleton, new Vector2(3f, 2f));
        stunned.Action[0] = MobAction.Stunned;
        Check(PumpkinKicks.Plan(stunned, kinds, [loose], Vector2.Zero, chasers) == 0, "a stunned skeleton was drawn to the ball");
    }
}
