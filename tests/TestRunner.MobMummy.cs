using System;
using Godot;

namespace Meadow.Tests;

// Tests of the mummy's straight lines, bonk, dizziness and naps (docs/spooky-mobs.md, task 7),
// from hand-made senses: it walks long and turns little; a boulder that blocks its walk bonks
// it (a backward tilt), it spins dizzily 2–3 s and then takes a new heading away from the
// boulder; it naps lying flat 8–20 s, on top of the ground; the player within 4 m wakes it
// with a jump up, and it walks away from the player. A player jump farther off doesn't wake
// or hop a napping mummy. Round the pitch (docs/soccer.md) the field's edge, 2 m out, and a
// line 40 m out are walls to it: it never crosses them, bonks at them and turns away.
// Marked [Test], run by TestRunner.
public partial class TestRunner
{
    private const float MummyDt = 1f / 60f;
    // No player anywhere near: no mummy wakes or hops.
    private static readonly MobSenses NoPlayer = new() { Player = new Vector2(-1000f, 0f), PlayerRadius = 0.3f };

    /// <summary>One mummy at <paramref name="position"/> facing <paramref name="heading"/>, doing <paramref name="action"/>.</summary>
    private static (MobStore Store, MobKindSettings[] Kinds) MummyAt(Vector2 position, MobAction action, float left, float heading = 0f, int seed = 41)
    {
        var store = new MobStore(1, seed);
        store.Add(position, heading, MobKind.Mummy);
        store.Action[0] = action;
        store.Left[0] = left;
        return (store, MobKindSettings.Defaults());
    }

    /// <summary>A napping mummy, <paramref name="lain"/> s into a nap with <paramref name="toGo"/> s to go.</summary>
    private static (MobStore Store, MobKindSettings[] Kinds) NappingMummy(Vector2 position, float lain = 2f, float toGo = 10f, float heading = 0f)
    {
        (MobStore store, MobKindSettings[] kinds) = MummyAt(position, MobAction.Nap, lain, heading);
        store.Cooldown[0] = toGo;
        return (store, kinds);
    }

    /// <summary>A frame: the brain, then every mob moves its whole wanted step, or none of it when <paramref name="blocked"/>.</summary>
    private static void MummyStep(MobStore store, MobKindSettings[] kinds, in MobSenses senses, bool blocked = false)
    {
        MobBrain.Decide(store, kinds, senses, MummyDt);
        for (int i = 0; i < store.Count; i++)
            MobBrain.Resolve(store, i, blocked ? store.Position[i] : store.Position[i] + store.Desired[i], kinds[(int)store.Kind[i]]);
    }

    private static Vector3[]? _mummyVertices;
    private static Vector3[] MummyVertices => _mummyVertices ??= MobMesh.CreateMesh(MobKind.Mummy).SurfaceGetArrays(0)[(int)Mesh.ArrayType.Vertex].AsVector3Array();

    /// <summary>The lowest point (m above its feet' ground) of the mummy's mesh in <paramref name="pose"/>, as the MultiMesh draws it.</summary>
    private static float MummyLowest(in MobPose pose)
    {
        float[] buffer = new float[Mobs.InstanceFloats];
        Mobs.PackInstance(buffer, 0, 0f, 0f, 0f, 0.7f, pose);
        float lowest = float.MaxValue;
        foreach (Vector3 p in MummyVertices)
            lowest = Mathf.Min(lowest, buffer[4] * p.X + buffer[5] * p.Y + buffer[6] * p.Z + buffer[7]);
        return lowest;
    }

    [Test("Mummy: long straight walks (15–40 m) and few turns, far straighter than a skeleton's, and now and then a nap")]
    private static void MummyWalksStraight()
    {
        MobKindSettings mummy = MobKindSettings.Defaults()[(int)MobKind.Mummy];
        Check(mummy.Brain.WalkMin == 15f && mummy.Brain.WalkMax == 40f, $"mummy walks {mummy.Brain.WalkMin}–{mummy.Brain.WalkMax} m, the plan says 15–40 m");
        Check(mummy.NapWeight > 0f && MobKindSettings.Defaults()[(int)MobKind.Skeleton].NapWeight == 0f && MobKindSettings.Defaults()[(int)MobKind.Zombie].NapWeight == 0f,
            "only the mummy naps");

        // Half an hour on open ground: the straight run between turns, the walks' lengths, the naps.
        float RunPerTurn(MobKind kind, out float shortest, out float longest, out int naps)
        {
            var store = new MobStore(1, 17);
            store.Add(Vector2.Zero, 0f, kind);
            MobKindSettings[] kinds = MobKindSettings.Defaults();
            float walked = 0f;
            int turns = 0;
            shortest = float.MaxValue;
            longest = 0f;
            naps = 0;
            MobAction previous = store.Action[0];
            float previousLeft = store.Left[0], previousTarget = store.TargetHeading[0];
            for (int n = 0; n < 30 * 60 * 60; n++)
            {
                MummyStep(store, kinds, NoPlayer);
                walked += store.Desired[0].Length();
                MobAction now = store.Action[0];
                // An action that follows itself shows as a fresh distance (a walk) or target (a turn).
                if (now == MobAction.Turn && (previous != now || store.TargetHeading[0] != previousTarget))
                    turns++;
                if (now == MobAction.Nap && previous != now)
                    naps++;
                if (now == MobAction.Walk && (previous != now || store.Left[0] > previousLeft))
                {
                    shortest = Mathf.Min(shortest, store.Left[0]);
                    longest = Mathf.Max(longest, store.Left[0]);
                }
                previous = now;
                previousLeft = store.Left[0];
                previousTarget = store.TargetHeading[0];
            }
            return walked / Mathf.Max(1, turns);
        }
        float mummyRun = RunPerTurn(MobKind.Mummy, out float shortestWalk, out float longestWalk, out int mummyNaps);
        float skeletonRun = RunPerTurn(MobKind.Skeleton, out _, out _, out int skeletonNaps);
        Check(mummyRun > 60f, $"the mummy walked {mummyRun:F1} m per turn, expected long straight lines (> 60 m)");
        Check(skeletonRun < 30f, $"the skeleton walked {skeletonRun:F1} m per turn (a wanderer, the comparison)");
        Check(shortestWalk >= 15f - 1e-3f && longestWalk <= 40f + 1e-3f && longestWalk - shortestWalk > 15f,
            $"the mummy's walks were {shortestWalk:F1}–{longestWalk:F1} m, expected spread over 15–40 m");
        Check(mummyNaps >= 3, $"the mummy napped {mummyNaps} times in half an hour");
        Check(skeletonNaps == 0, $"the skeleton napped {skeletonNaps} times");
    }

    [Test("Mummy bonk: a blocked walk tilts it back, it spins dizzily 2–3 s on the spot, then turns to a new heading away from the boulder")]
    private static void MummyBonks()
    {
        MobKindSettings defaults = MobKindSettings.Defaults()[(int)MobKind.Mummy];
        Check(defaults.DizzyMinSeconds == 2f && defaults.DizzyMaxSeconds == 3f, $"dizzy {defaults.DizzyMinSeconds}–{defaults.DizzyMaxSeconds} s, the plan says 2–3 s");
        float shortest = float.MaxValue, longest = 0f, smallestTurn = float.MaxValue, largestTurn = 0f;
        for (int seed = 0; seed < 12; seed++)
        {
            const float bonkHeading = 0.4f;
            (MobStore store, MobKindSettings[] kinds) = MummyAt(Vector2.Zero, MobAction.Walk, 30f, bonkHeading, seed);
            MobKindSettings mummy = kinds[(int)MobKind.Mummy];
            MummyStep(store, kinds, NoPlayer, blocked: true);
            Check(store.Action[0] == MobAction.Dizzy, $"seed {seed}: a mummy's blocked walk became {store.Action[0]}, expected Dizzy");

            // The bonk: a backward tilt (negative pitch) up to ~BonkPitch and back, standing, the feet on the ground.
            int frames = 0;
            float mostBack = 0f, spun = 0f, maxRoll = 0f;
            while (store.Action[0] == MobAction.Dizzy && frames < 10 * 60)
            {
                MobPose pose = MobPose.Of(store, 0, mummy);
                float elapsed = frames * MummyDt;
                if (frames == 0)
                    Check(Mathf.Abs(pose.Pitch) < 0.05f && Mathf.Abs(pose.Roll) < 0.02f, $"seed {seed}: the bonk starts with a jolt: {pose}");
                if (elapsed < mummy.BonkSeconds)
                {
                    Check(pose.Pitch <= 1e-5f, $"seed {seed}: the bonk tilts forward: {pose}");
                    mostBack = Mathf.Min(mostBack, pose.Pitch);
                    // Tilted back about the feet, it is lifted so its back stays on the ground. (The wobble
                    // after it rolls about the feet like the zombie's: a sole's edge dips ~3 cm, in the grass.)
                    Check(MummyLowest(pose) > -0.03f, $"seed {seed}: {elapsed:F2} s into the bonk the mummy dips {-MummyLowest(pose):F3} m into the ground: {pose}");
                }
                else
                    maxRoll = Mathf.Max(maxRoll, Mathf.Abs(pose.Roll));
                float before = store.Heading[0];
                MummyStep(store, kinds, NoPlayer);
                if (store.Action[0] == MobAction.Dizzy)
                {
                    Check(store.Desired[0] == Vector2.Zero, $"seed {seed}: a dizzy mummy wants to move");
                    float turned = Mathf.Abs(MobBrain.WrapAngle(store.Heading[0] - before));
                    if (elapsed < mummy.BonkSeconds - MummyDt)
                        Check(turned == 0f, $"seed {seed}: the mummy spins during the bonk itself");
                    spun += turned;
                }
                frames++;
            }
            float dizzy = frames * MummyDt - mummy.BonkSeconds;
            shortest = Mathf.Min(shortest, dizzy);
            longest = Mathf.Max(longest, dizzy);
            Check(mostBack < -Mathf.DegToRad(8f) && mostBack > -Mathf.DegToRad(40f), $"seed {seed}: the bonk tilted back {Mathf.RadToDeg(-mostBack):F1}°, expected a short backward tilt");
            Check(spun > Mathf.Pi, $"seed {seed}: the dizzy mummy spun only {Mathf.RadToDeg(spun):F0}°");
            Check(maxRoll > Mathf.DegToRad(4f), $"seed {seed}: the dizzy mummy wobbled only {Mathf.RadToDeg(maxRoll):F1}°");

            // Then a new heading, away from the boulder (at least 90° off the heading it bonked on).
            Check(store.Action[0] == MobAction.Turn, $"seed {seed}: after the dizziness the mummy does {store.Action[0]}, expected a turn to a new heading");
            float away = Mathf.Abs(MobBrain.WrapAngle(store.TargetHeading[0] - bonkHeading));
            smallestTurn = Mathf.Min(smallestTurn, away);
            largestTurn = Mathf.Max(largestTurn, away);
            Check(away >= Mathf.Pi / 2f - 1e-4f, $"seed {seed}: the new heading is {Mathf.RadToDeg(away):F0}° off the bonk, back toward the boulder");
            Check(MobPose.Of(store, 0, mummy).IsZero, $"seed {seed}: the mummy isn't upright after its dizziness");
            for (int n = 0; n < 5 * 60 && store.Action[0] == MobAction.Turn; n++)
                MummyStep(store, kinds, NoPlayer);
            Check(Mathf.Abs(MobBrain.WrapAngle(store.Heading[0] - bonkHeading)) >= Mathf.Pi / 2f - 1e-4f, $"seed {seed}: the mummy ended its turn facing the boulder");
        }
        Check(shortest >= 2f - 2f * MummyDt && longest <= 3f + 2f * MummyDt && longest - shortest > 0.3f,
            $"dizzy spells lasted {shortest:F2}–{longest:F2} s after the bonk, expected spread over 2–3 s");
        Check(largestTurn - smallestTurn > 0.3f, $"new headings {Mathf.RadToDeg(smallestTurn):F0}–{Mathf.RadToDeg(largestTurn):F0}° off the bonk: always the same");

        // Other kinds still turn on a blocked walk.
        for (int k = 0; k < MobKinds.Count; k++)
        {
            if ((MobKind)k == MobKind.Mummy)
                continue;
            var store = new MobStore(1, 41);
            store.Add(Vector2.Zero, 0f, (MobKind)k);
            store.Action[0] = MobAction.Walk;
            store.Left[0] = 10f;
            MobKindSettings[] kinds = MobKindSettings.Defaults();
            MummyStep(store, kinds, NoPlayer, blocked: true);
            Check(store.Action[0] == MobAction.Turn, $"a {MobKinds.Name((MobKind)k)}'s blocked walk became {store.Action[0]}, expected Turn");
        }
    }

    [Test("Mummy nap: it lies down flat on its back on top of the ground for 8–20 s, still, then gets up")]
    private static void MummyNaps()
    {
        MobKindSettings defaults = MobKindSettings.Defaults()[(int)MobKind.Mummy];
        Check(defaults.NapMinSeconds == 8f && defaults.NapMaxSeconds == 20f, $"naps {defaults.NapMinSeconds}–{defaults.NapMaxSeconds} s, the plan says 8–20 s");
        float shortest = float.MaxValue, longest = 0f;
        for (int seed = 0; seed < 10; seed++)
        {
            (MobStore store, MobKindSettings[] kinds) = MummyAt(new Vector2(3f, 4f), MobAction.Wait, 0f, 1.1f, seed);
            MobKindSettings mummy = kinds[(int)MobKind.Mummy];
            // Only naps in its table: the finished wait draws one on the first step.
            mummy.Brain.WalkWeight = mummy.Brain.TurnWeight = mummy.Brain.WaitWeight = 0f;
            MummyStep(store, kinds, NoPlayer);
            Check(store.Action[0] == MobAction.Nap, $"seed {seed}: with only naps in its table the mummy does {store.Action[0]}");
            mummy.Brain.WaitWeight = 1f; // afterwards it waits
            mummy.NapWeight = 0f;
            int frames = 0;
            float flattest = 0f, lowest = float.MaxValue, highestFlat = float.MinValue;
            MobPose first = MobPose.Of(store, 0, mummy), last = first;
            while (store.Action[0] == MobAction.Nap && frames < 30 * 60)
            {
                MobPose pose = MobPose.Of(store, 0, mummy);
                last = pose;
                flattest = Mathf.Max(flattest, Mathf.Abs(pose.Pitch));
                float ground = MummyLowest(pose);
                lowest = Mathf.Min(lowest, ground);
                if (Mathf.Abs(Mathf.Abs(pose.Pitch) - Mathf.Pi / 2f) < 1e-4f)
                    highestFlat = Mathf.Max(highestFlat, ground);
                MummyStep(store, kinds, NoPlayer);
                if (store.Action[0] == MobAction.Nap)
                    Check(store.Desired[0] == Vector2.Zero && store.Heading[0] == 1.1f && store.Position[0] == new Vector2(3f, 4f),
                        $"seed {seed}: a napping mummy moves or turns");
                frames++;
            }
            float napped = frames * MummyDt;
            shortest = Mathf.Min(shortest, napped);
            longest = Mathf.Max(longest, napped);
            Check(Mathf.Abs(first.Pitch) < 0.05f && Mathf.Abs(last.Pitch) < 0.1f, $"seed {seed}: the nap starts at pitch {first.Pitch:F3} and ends at {last.Pitch:F3}: it doesn't lie down and get up");
            Check(Mathf.Abs(flattest - Mathf.Pi / 2f) < 1e-3f, $"seed {seed}: the napping mummy lay at most {Mathf.RadToDeg(flattest):F1}°, expected flat (90°)");
            Check(lowest > -0.03f, $"seed {seed}: the napping mummy sinks {-lowest:F3} m into the ground");
            Check(highestFlat < 0.03f, $"seed {seed}: the mummy lying flat floats {highestFlat:F3} m above the ground");
            Check(store.Action[0] == MobAction.Wait, $"seed {seed}: after its nap the mummy does {store.Action[0]}, expected its table's wait");
        }
        Check(shortest >= 8f - 2f * MummyDt && longest <= 20f + 2f * MummyDt && longest - shortest > 3f,
            $"naps lasted {shortest:F2}–{longest:F2} s, expected spread over 8–20 s");
    }

    [Test("Mummy wake: the player within 4 m startles a napping mummy up with a hop, then it walks away from the player")]
    private static void MummyWakes()
    {
        MobKindSettings defaults = MobKindSettings.Defaults()[(int)MobKind.Mummy];
        Check(defaults.WakeRadius == 4f, $"wake radius {defaults.WakeRadius} m, the plan says 4 m");
        foreach (float bearing in new[] { 0f, 90f, 200f })
        {
            // The mummy lies at the origin facing +Z; the player comes up from a bearing, 3.5 m off.
            (MobStore store, MobKindSettings[] kinds) = NappingMummy(Vector2.Zero);
            MobKindSettings mummy = kinds[(int)MobKind.Mummy];
            Vector2 player = MobBrain.Forward(Mathf.DegToRad(bearing)) * 3.5f;
            var senses = new MobSenses { Player = player, PlayerRadius = 0.3f };
            MummyStep(store, kinds, senses with { Player = player * 1.3f });
            Check(store.Action[0] == MobAction.Nap, $"bearing {bearing}°: the player 4.55 m away woke the mummy ({store.Action[0]})");
            MummyStep(store, kinds, senses);
            Check(store.Action[0] == MobAction.Woken, $"bearing {bearing}°: the player 3.5 m away left the mummy doing {store.Action[0]}, expected Woken");

            // The jump up: from lying to upright with a hop, turning away from the player, on the spot.
            float highest = 0f;
            int frames = 0;
            MobPose first = MobPose.Of(store, 0, mummy);
            Check(Mathf.Abs(Mathf.Abs(first.Pitch) - Mathf.Pi / 2f) < 0.05f, $"bearing {bearing}°: the wake-up starts at pitch {first.Pitch:F3}, not from lying flat");
            while (store.Action[0] == MobAction.Woken && frames < 5 * 60)
            {
                MobPose pose = MobPose.Of(store, 0, mummy);
                float lowest = MummyLowest(pose);
                highest = Mathf.Max(highest, lowest);
                Check(lowest > -0.03f, $"bearing {bearing}°: waking, the mummy dips {-lowest:F3} m into the ground: {pose}");
                MummyStep(store, kinds, senses);
                if (store.Action[0] == MobAction.Woken)
                    Check(store.Desired[0] == Vector2.Zero, $"bearing {bearing}°: the waking mummy moves before it lands");
                frames++;
            }
            Check(highest > 0.2f, $"bearing {bearing}°: the wake-up lifted the mummy only {highest:F3} m off the ground, expected a hop");
            Check(frames * MummyDt <= 1.5f, $"bearing {bearing}°: the wake-up took {frames * MummyDt:F2} s");

            // Then it walks off, away from the player, upright.
            Check(store.Action[0] == MobAction.Walk, $"bearing {bearing}°: after waking the mummy does {store.Action[0]}, expected a walk");
            float off = Mathf.Abs(MobBrain.WrapAngle(store.Heading[0] - MobBrain.HeadingTo(-player, 0f)));
            Check(off < Mathf.DegToRad(5f), $"bearing {bearing}°: the woken mummy faces {Mathf.RadToDeg(off):F1}° off the way away from the player");
            float gap = store.Position[0].DistanceTo(player);
            for (int n = 0; n < 5 * 60; n++)
            {
                MummyStep(store, kinds, senses);
                Check(MobPose.Of(store, 0, mummy).IsZero, $"bearing {bearing}°: the walking mummy isn't upright");
            }
            Check(store.Position[0].DistanceTo(player) > gap + 3f, $"bearing {bearing}°: in 5 s the woken mummy went from {gap:F2} m to {store.Position[0].DistanceTo(player):F2} m from the player");
            // Awake, the player near doesn't wake it again.
            Check(store.Action[0] == MobAction.Walk, $"bearing {bearing}°: 5 s after waking the mummy does {store.Action[0]}");
        }
    }

    [Test("Mummy: a player jump hops an awake mummy within 6 m; a napping one only wakes within 4 m, a jump farther off doesn't stir it")]
    private static void MummyJumpWhileNapping()
    {
        // Within the startle radius, beyond the wake radius: no hop, it naps on.
        (MobStore store, MobKindSettings[] kinds) = NappingMummy(Vector2.Zero);
        MobKindSettings mummy = kinds[(int)MobKind.Mummy];
        var far = new MobSenses { Player = new Vector2(0f, 5f), PlayerRadius = 0.3f, Jumped = true };
        MobPose lying = MobPose.Of(store, 0, mummy);
        for (int n = 0; n < 30; n++)
            MummyStep(store, kinds, far);
        Check(store.Action[0] == MobAction.Nap, $"a jump 5 m from a napping mummy made it {store.Action[0]}, expected it to nap on");
        Check(MobPose.Of(store, 0, mummy).Hop == lying.Hop, "a jump 5 m away lifted the napping mummy");

        // Awake, the same jump hops it.
        (MobStore awake, _) = MummyAt(Vector2.Zero, MobAction.Wait, 100f);
        MummyStep(awake, kinds, far);
        Check(awake.Action[0] == MobAction.Startled, $"a jump 5 m from a waiting mummy made it {awake.Action[0]}, expected the hop");

        // Within the wake radius a jump wakes it the same way as coming close: the wake-up jump, not the plain hop.
        (MobStore near, _) = NappingMummy(Vector2.Zero);
        MummyStep(near, kinds, far with { Player = new Vector2(0f, 3f) });
        Check(near.Action[0] == MobAction.Woken, $"a jump 3 m from a napping mummy made it {near.Action[0]}, expected Woken");
        MummyStep(near, kinds, far with { Player = new Vector2(0f, 3f) });
        Check(near.Action[0] == MobAction.Woken, $"a second jump interrupted the wake-up: {near.Action[0]}");

        // A dizzy mummy is awake: it hops.
        (MobStore dizzy, _) = MummyAt(Vector2.Zero, MobAction.Walk, 30f);
        MummyStep(dizzy, kinds, NoPlayer, blocked: true);
        Check(dizzy.Action[0] == MobAction.Dizzy, $"the blocked mummy does {dizzy.Action[0]}");
        MummyStep(dizzy, kinds, far);
        Check(dizzy.Action[0] == MobAction.Startled, $"a jump 5 m from a dizzy mummy made it {dizzy.Action[0]}, expected the hop");
    }

    [Test("Mummy: with time stopped, a nap, a wake-up and a dizzy spell change nothing")]
    private static void MummyTimeStop()
    {
        var store = new MobStore(3, 41);
        for (int i = 0; i < 3; i++)
            store.Add(new Vector2(i * 30f, 0f), 0.3f, MobKind.Mummy);
        MobKindSettings[] kinds = MobKindSettings.Defaults();
        store.Action[0] = MobAction.Nap;
        store.Left[0] = 3f;
        store.Cooldown[0] = 9f;
        store.Action[1] = MobAction.Woken;
        store.Left[1] = 0.3f;
        store.TargetHeading[1] = 2f;
        store.Action[2] = MobAction.Walk;
        store.Left[2] = 20f;
        MummyStep(store, kinds, NoPlayer, blocked: true); // mob 2 bonks
        Check(store.Action[2] == MobAction.Dizzy, $"mob 2 does {store.Action[2]}, expected Dizzy");
        MummyStep(store, kinds, NoPlayer);
        MobAction[] action = (MobAction[])store.Action.Clone();
        float[] heading = (float[])store.Heading.Clone(), left = (float[])store.Left.Clone(), cooldown = (float[])store.Cooldown.Clone(), target = (float[])store.TargetHeading.Clone();
        // The player right beside the napper, jumping: none of it counts with time stopped.
        var everything = new MobSenses { Player = new Vector2(0f, 1f), PlayerRadius = 0.3f, Jumped = true };
        for (int n = 0; n < 10; n++)
            MobBrain.Decide(store, kinds, everything, 0f);
        for (int i = 0; i < store.Count; i++)
            Check(store.Action[i] == action[i] && store.Heading[i] == heading[i] && store.Left[i] == left[i] && store.Cooldown[i] == cooldown[i]
                && store.TargetHeading[i] == target[i] && store.Desired[i] == Vector2.Zero,
                $"mummy {i} changed with time stopped: {store.Action[i]} {store.Heading[i]} {store.Left[i]} {store.Cooldown[i]}");
    }

    [Test("Mummy: the bonk, the dizziness, the nap and the wake-up allocate nothing")]
    private static void MummyStepAllocatesNothing()
    {
        var store = new MobStore(8, 41);
        for (int i = 0; i < 8; i++)
            store.Add(new Vector2((i - 3.5f) * 3f, 0f), i, MobKind.Mummy);
        MobKindSettings[] kinds = MobKindSettings.Defaults();
        MobKindSettings mummy = kinds[(int)MobKind.Mummy];
        mummy.NapWeight = 2f; // naps often, so 20 s see a few
        mummy.NapMinSeconds = 1f;
        mummy.NapMaxSeconds = 3f;
        for (int step = 0; step < 10; step++)
            MummyStep(store, kinds, NoPlayer);
        int seen = 0; // a bit per action
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int step = 0; step < 60 * 20; step++)
        {
            // Every 3 s a boulder blocks them for a frame; the player stands 3 m from each in turn, waking nappers.
            var now = NoPlayer with { Player = store.Position[step / 60 % store.Count] + new Vector2(0f, 3f), Jumped = step % 300 == 150 };
            MummyStep(store, kinds, now, blocked: step % 180 == 0);
            for (int i = 0; i < store.Count; i++)
            {
                _ = MobPose.Of(store, i, kinds[(int)store.Kind[i]]);
                seen |= 1 << (int)store.Action[i];
            }
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Check(allocated == 0, $"20 s of mummy steps allocated {allocated} bytes");
        foreach (MobAction a in new[] { MobAction.Dizzy, MobAction.Nap, MobAction.Woken, MobAction.Walk })
            Check((seen & (1 << (int)a)) != 0, $"no mummy did {a} in the allocation test");
    }

    // A rotated, shifted pitch for the walls: the store holds scene positions, the field world ones.
    private static readonly PlayingField WallField = new(new Vector2(40f, -25f), 0.4f, 105f, 68f);
    private static readonly Vector2 WallOffset = new(15f, 5f);

    /// <summary>Where a mummy at <paramref name="scene"/> stands from the pitch (m, ≥ 0: off the field) and inside the outer limit.</summary>
    private static (float Off, float Inside) PitchGaps(Vector2 scene)
    {
        Vector2 world = scene + WallOffset;
        float off = world.DistanceTo(WallField.Nearest(world)) * (WallField.Contains(world) ? -1f : 1f);
        Vector2 d = world - WallField.Centre;
        float inside = MathF.Min(0.5f * WallField.Length + MobBrain.PitchRange - MathF.Abs(d.Dot(WallField.Along)),
            0.5f * WallField.Width + MobBrain.PitchRange - MathF.Abs(d.Dot(WallField.Across)));
        return (off, inside);
    }

    [Test("Mummy: round the pitch it keeps to its band by its own rule, no wall (never on the field, back from 40 m out), near the player or far")]
    private static void MummyKeepsOffThePitch()
    {
        var settings = new MobSpawnSettings { Field = WallField, FieldCounts = [0, 0, 40] };
        MobStore store = MobSpawning.Refill(null, settings, Vector2.Zero, 23, WallOffset);
        MobKindSettings[] kinds = MobKindSettings.Defaults();
        MobKindSettings mummy = kinds[(int)MobKind.Mummy];
        mummy.NapWeight = 0f; // awake, walking: more steps at the edges
        var ground = new PlaneGround();
        var motion = new MobMotion(ground, new OpenObstacles(), ground, new MobMotionSettings { NearRadius = 40f });
        Vector2 player = WallField.At(0.5f, 1f) + WallField.Across * 10f - WallOffset;
        var senses = new MobSenses { Player = player, PlayerRadius = 0.3f, Field = WallField, WorldOffset = WallOffset };
        const float dt = 1f / 20f;
        int turnedAway = 0;
        float closest = float.MaxValue;
        for (int step = 0; step < 20 * 60 * 15; step++) // 15 minutes
        {
            motion.Step(store, kinds, senses, dt);
            for (int i = 0; i < store.Count; i++)
            {
                (float off, float inside) = PitchGaps(store.Position[i]);
                closest = MathF.Min(closest, off);
                Check(off > 0f && inside > -1f, $"step {step}: mummy {i} at {store.Position[i] + WallOffset} is {off:F2} m off the field and {inside:F2} m inside the outer limit");
                turnedAway += store.Action[i] == MobAction.Return ? 1 : 0;
            }
        }
        Check(turnedAway > 40, $"only {turnedAway} steps of walking away from the pitch in 15 minutes of 40 mummies: the rule is barely tested");
        Check(closest < MobBrain.PitchAvoid + 0.5f, $"the closest a mummy came to the field was {closest:F2} m: nobody reached the rule's distance");
    }

    [Test("Mummy: walking straight at the pitch it turns away at 2 m from it, with no wall to bonk on, and a push over the line is walked off")]
    private static void MummyTurnsAwayFromThePitch()
    {
        float into = MobBrain.HeadingTo(-WallField.Across, 0f);
        foreach (float slant in new[] { 0f, 0.6f, -1.2f })
        {
            Vector2 start = WallField.At(0.3f, 1f) + WallField.Across * 5f - WallOffset;
            (MobStore store, MobKindSettings[] kinds) = MummyAt(start, MobAction.Walk, 30f, MobBrain.WrapAngle(into + slant));
            var ground = new PlaneGround();
            var motion = new MobMotion(ground, new OpenObstacles(), ground, new MobMotionSettings { NearRadius = 1e4f });
            var senses = NoPlayer with { Field = WallField, WorldOffset = WallOffset };
            int frames = 0;
            while (store.Action[0] != MobAction.Return && frames++ < 60 * 20)
                motion.Step(store, kinds, senses, MummyDt);
            float gap = PitchGaps(store.Position[0]).Off;
            Check(store.Action[0] == MobAction.Return && MathF.Abs(gap - MobBrain.PitchAvoid) < 0.1f, $"slant {slant}: {store.Action[0]} at {gap:F2} m from the pitch, expected to turn away at {MobBrain.PitchAvoid} m");
            while (store.Action[0] == MobAction.Return && frames++ < 60 * 40)
                motion.Step(store, kinds, senses, MummyDt);
            float away = PitchGaps(store.Position[0]).Off;
            Check(store.Action[0] != MobAction.Return && away > MobBrain.PitchAvoid + MobBrain.PitchAvoidExtra - 0.3f, $"slant {slant}: walked off to {away:F2} m, action {store.Action[0]}");
        }
        // Put on the pitch (a push, a knock): it walks off, in no wall's way.
        {
            Vector2 start = WallField.At(0.5f, 0.9f) - WallOffset;
            (MobStore store, MobKindSettings[] kinds) = MummyAt(start, MobAction.Walk, 30f, 0f);
            var ground = new PlaneGround();
            var motion = new MobMotion(ground, new OpenObstacles(), ground, new MobMotionSettings { NearRadius = 1e4f });
            var senses = NoPlayer with { Field = WallField, WorldOffset = WallOffset };
            for (int n = 0; n < 60 * 120; n++)
                motion.Step(store, kinds, senses, MummyDt);
            Check(PitchGaps(store.Position[0]).Off > 0f, $"a mummy put on the pitch is still on it after 2 minutes ({PitchGaps(store.Position[0]).Off:F2} m)");
        }
    }
}
