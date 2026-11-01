using System;
using Godot;

namespace Meadow.Tests;

// Tests of the zombie's chase, give-up and hug (docs/spooky-mobs.md, task 6), from
// hand-made senses: it sees the player in its front cone only (and a crouching one only
// close by), chases slower than the player walks, gives up after a while, stands
// confused, ignores the player for a while, and hugs a player it reaches until the
// player leaves. Marked [Test], run by TestRunner.
public partial class TestRunner
{
    private const float ZombieDt = 1f / 60f;
    // PlayerController.WalkSpeed's default: the zombie is to chase at 0.8 × that.
    private const float PlayerWalkSpeed = 4.2f;

    /// <summary>One waiting zombie at <paramref name="position"/> facing <paramref name="heading"/>, with a long wait left.</summary>
    private static (MobStore Store, MobKindSettings[] Kinds) ZombieAt(Vector2 position, float heading = 0f, int seed = 31)
    {
        var store = new MobStore(1, seed);
        store.Add(position, heading, MobKind.Zombie);
        store.Action[0] = MobAction.Wait;
        store.Left[0] = 100f;
        return (store, MobKindSettings.Defaults());
    }

    /// <summary>A frame with nothing in the way: the brain, then every mob moves its whole wanted step.</summary>
    private static void ZombieStep(MobStore store, MobKindSettings[] kinds, in MobSenses senses)
    {
        MobBrain.Decide(store, kinds, senses, ZombieDt);
        for (int i = 0; i < store.Count; i++)
            MobBrain.Resolve(store, i, store.Position[i] + store.Desired[i], kinds[(int)store.Kind[i]].Brain);
    }

    [Test("Zombie sight: it sees the player in its ±60° front cone within 25 m, a crouching one only within 6 m, never behind")]
    private static void ZombieSeesInItsCone()
    {
        MobKindSettings zombie = MobKindSettings.Defaults()[(int)MobKind.Zombie];
        Check(zombie.SightRadius == 25f && zombie.SightHalfAngleDegrees == 60f && zombie.CrouchSightRadius == 6f,
            $"sight {zombie.SightRadius} m ±{zombie.SightHalfAngleDegrees}°, crouching {zombie.CrouchSightRadius} m; the plan says 25 m ±60°, 6 m");

        // The zombie stands at the origin facing +Z; the player at a bearing (degrees off its front) and distance.
        (float Bearing, float Distance, bool Crouching, bool Sees)[] cases =
        [
            (0f, 10f, false, true),
            (0f, 24f, false, true),
            (0f, 26f, false, false),
            (55f, 10f, false, true),
            (-55f, 10f, false, true),
            (65f, 10f, false, false),
            (-65f, 10f, false, false),
            (180f, 3f, false, false),
            (100f, 2f, false, false),
            (0f, 5f, true, true),
            (50f, 5f, true, true),
            (0f, 7f, true, false),
            (180f, 3f, true, false),
        ];
        foreach ((float bearing, float distance, bool crouching, bool sees) in cases)
        {
            (MobStore store, MobKindSettings[] kinds) = ZombieAt(Vector2.Zero);
            var senses = new MobSenses { Player = MobBrain.Forward(Mathf.DegToRad(bearing)) * distance, Crouching = crouching, PlayerRadius = 0.3f };
            MobBrain.Decide(store, kinds, senses, ZombieDt);
            MobBrain.Decide(store, kinds, senses, ZombieDt);
            bool chases = store.Action[0] == MobAction.Chase;
            Check(chases == sees, $"player {distance} m away {bearing}° off its front{(crouching ? ", crouching" : "")}: the zombie does {store.Action[0]}, expected {(sees ? "Chase" : "to keep waiting")}");
            if (sees)
                Check(store.Desired[0].Dot(senses.Player) > 0f, $"a chasing zombie wants to step {store.Desired[0]}, away from the player at {senses.Player}");
        }

        // Other kinds don't chase.
        for (int k = 0; k < MobKinds.Count; k++)
        {
            if ((MobKind)k == MobKind.Zombie)
                continue;
            var store = new MobStore(1, 31);
            store.Add(Vector2.Zero, 0f, (MobKind)k);
            store.Action[0] = MobAction.Wait;
            store.Left[0] = 100f;
            DecideFrames(store, MobKindSettings.Defaults(), new MobSenses { Player = new Vector2(0f, 20f), PlayerRadius = 0.3f }, 10);
            Check(store.Action[0] != MobAction.Chase, $"a {MobKinds.Name((MobKind)k)} chased the player");
        }
    }

    [Test("Zombie chase: it turns to the player and runs at 0.8 × the walk speed, so a walking player outruns it")]
    private static void ZombieIsOutrun()
    {
        (MobStore store, MobKindSettings[] kinds) = ZombieAt(Vector2.Zero);
        MobKindSettings zombie = kinds[(int)MobKind.Zombie];
        Check(Mathf.Abs(zombie.ChaseSpeed - 0.8f * PlayerWalkSpeed) < 0.05f, $"chase speed {zombie.ChaseSpeed} m/s, the plan says 0.8 × {PlayerWalkSpeed}");

        // The player 8 m ahead, 10° off, walks straight away along +Z for 4 s (less than the shortest chase).
        Vector2 player = MobBrain.Forward(Mathf.DegToRad(10f)) * 8f;
        var senses = new MobSenses { Player = player, PlayerRadius = 0.3f };
        ZombieStep(store, kinds, senses);
        Check(store.Action[0] == MobAction.Chase, $"the zombie does {store.Action[0]}, expected Chase");
        float startGap = store.Position[0].DistanceTo(player);
        float fastest = 0f;
        for (int n = 0; n < 4 * 60; n++)
        {
            player += new Vector2(0f, PlayerWalkSpeed * ZombieDt);
            ZombieStep(store, kinds, senses with { Player = player, Speed = PlayerWalkSpeed });
            Check(store.Action[0] == MobAction.Chase, $"{n * ZombieDt:F2} s into the chase the zombie does {store.Action[0]}");
            fastest = Mathf.Max(fastest, store.Desired[0].Length() / ZombieDt);
        }
        float endGap = store.Position[0].DistanceTo(player);
        Check(fastest <= zombie.ChaseSpeed + 1e-3f, $"the zombie ran at {fastest} m/s, faster than its chase speed {zombie.ChaseSpeed}");
        Check(endGap > startGap + 2f, $"the gap went from {startGap:F2} m to {endGap:F2} m in 4 s: the walking player didn't outrun the zombie");
        float bearing = Mathf.RadToDeg(Mathf.Abs(MobBrain.WrapAngle(store.Heading[0] - Mathf.Atan2(player.X - store.Position[0].X, player.Y - store.Position[0].Y))));
        Check(bearing < 5f, $"after 4 s the chasing zombie faces {bearing:F1}° off the player");

        // A standing player is caught up with.
        (MobStore caught, _) = ZombieAt(Vector2.Zero);
        var still = new MobSenses { Player = new Vector2(0f, 6f), PlayerRadius = 0.3f };
        for (int n = 0; n < 3 * 60 && caught.Action[0] != MobAction.Hug; n++)
            ZombieStep(caught, kinds, still);
        Check(caught.Action[0] == MobAction.Hug, $"3 s after spotting a standing player 6 m away the zombie does {caught.Action[0]}, expected Hug");
    }

    [Test("Zombie give-up: after 5–8 s of chasing it stands confused 1–2 s, spinning and wobbling, and ignores the player for 10 s")]
    private static void ZombieGivesUp()
    {
        MobKindSettings defaults = MobKindSettings.Defaults()[(int)MobKind.Zombie];
        Check(defaults.ChaseMinSeconds == 5f && defaults.ChaseMaxSeconds == 8f && defaults.ConfusedMinSeconds == 1f
            && defaults.ConfusedMaxSeconds == 2f && defaults.IgnoreSeconds == 10f,
            $"chase {defaults.ChaseMinSeconds}–{defaults.ChaseMaxSeconds} s, confused {defaults.ConfusedMinSeconds}–{defaults.ConfusedMaxSeconds} s, ignore {defaults.IgnoreSeconds} s; the plan says 5–8, 1–2, 10");
        float shortestChase = float.MaxValue, longestChase = 0f, shortestConfused = float.MaxValue, longestConfused = 0f;
        for (int seed = 0; seed < 12; seed++)
        {
            (MobStore store, MobKindSettings[] kinds) = ZombieAt(Vector2.Zero, 0f, seed);
            MobKindSettings zombie = kinds[(int)MobKind.Zombie];
            // The player always 10 m in front of the zombie: in sight the whole time.
            MobSenses Ahead() => new() { Player = store.Position[0] + MobBrain.Forward(store.Heading[0]) * 10f, PlayerRadius = 0.3f, Speed = PlayerWalkSpeed };

            ZombieStep(store, kinds, Ahead());
            Check(store.Action[0] == MobAction.Chase, $"seed {seed}: the zombie does {store.Action[0]}, expected Chase");
            int frames = 0;
            while (store.Action[0] == MobAction.Chase && frames < 20 * 60)
            {
                ZombieStep(store, kinds, Ahead());
                frames++;
            }
            float chased = frames * ZombieDt;
            shortestChase = Mathf.Min(shortestChase, chased);
            longestChase = Mathf.Max(longestChase, chased);
            Check(store.Action[0] == MobAction.Confused, $"seed {seed}: after the chase the zombie does {store.Action[0]}, expected Confused");

            // Confused: standing, spinning slowly, wobbling, upright again at the end.
            frames = 0;
            float spun = 0f, maxRoll = 0f;
            while (store.Action[0] == MobAction.Confused && frames < 20 * 60)
            {
                MobPose pose = MobPose.Of(store, 0, zombie);
                maxRoll = Mathf.Max(maxRoll, Mathf.Abs(pose.Roll));
                Check(pose.Hop == 0f && pose.Squash == 0f, $"seed {seed}: a confused zombie hops or squashes: {pose}");
                if (frames == 0)
                    Check(Mathf.Abs(pose.Roll) < 0.02f, $"seed {seed}: the wobble starts with a jolt, roll {pose.Roll}");
                float before = store.Heading[0];
                ZombieStep(store, kinds, Ahead());
                spun += Mathf.Abs(MobBrain.WrapAngle(store.Heading[0] - before));
                if (store.Action[0] == MobAction.Confused)
                    Check(store.Desired[0] == Vector2.Zero, $"seed {seed}: a confused zombie wants to move");
                frames++;
            }
            float confused = frames * ZombieDt;
            shortestConfused = Mathf.Min(shortestConfused, confused);
            longestConfused = Mathf.Max(longestConfused, confused);
            Check(spun > Mathf.DegToRad(30f), $"seed {seed}: the confused zombie turned only {Mathf.RadToDeg(spun):F1}°, expected a slow spin");
            Check(maxRoll > Mathf.DegToRad(3f), $"seed {seed}: the confused zombie wobbled only {Mathf.RadToDeg(maxRoll):F1}°");

            // Then it ignores the player in plain sight, 10 s from the give-up, and chases again after.
            float ignored = confused;
            frames = 0;
            while (store.Action[0] != MobAction.Chase && frames < 30 * 60)
            {
                Check(store.Action[0] is MobAction.Walk or MobAction.Turn or MobAction.Wait, $"seed {seed}: while ignoring the player the zombie does {store.Action[0]}");
                ZombieStep(store, kinds, Ahead());
                frames++;
            }
            ignored += frames * ZombieDt;
            Check(Mathf.Abs(ignored - zombie.IgnoreSeconds) <= 3f * ZombieDt,
                $"seed {seed}: the zombie ignored the player for {ignored:F3} s after giving up, expected {zombie.IgnoreSeconds} s");
        }
        Check(shortestChase >= 5f - 2f * ZombieDt && longestChase <= 8f + 2f * ZombieDt && longestChase - shortestChase > 0.5f,
            $"chases lasted {shortestChase:F2}–{longestChase:F2} s, expected spread over 5–8 s");
        Check(shortestConfused >= 1f - 2f * ZombieDt && longestConfused <= 2f + 2f * ZombieDt && longestConfused - shortestConfused > 0.2f,
            $"confusion lasted {shortestConfused:F2}–{longestConfused:F2} s, expected spread over 1–2 s");
    }

    [Test("Zombie hug: within 1 m it stops and bumps against the player, without giving up, until the player leaves")]
    private static void ZombieHugs()
    {
        (MobStore store, MobKindSettings[] kinds) = ZombieAt(Vector2.Zero);
        MobKindSettings zombie = kinds[(int)MobKind.Zombie];
        Check(zombie.HugRadius == 1f, $"hug radius {zombie.HugRadius} m, the plan says 1 m");
        var near = new MobSenses { Player = new Vector2(0f, 0.8f), PlayerRadius = 0.3f };
        ZombieStep(store, kinds, near);
        ZombieStep(store, kinds, near);
        Check(store.Action[0] == MobAction.Hug, $"a zombie 0.8 m from the player in front does {store.Action[0]}, expected Hug");

        // Hugging: standing, facing the player, pitching forward in repeated bumps, never back; it doesn't give up.
        float maxPitch = 0f, minPitch = float.MaxValue, previous = 0f;
        int bumps = 0;
        for (int n = 0; n < 12 * 60; n++)
        {
            ZombieStep(store, kinds, near);
            Check(store.Action[0] == MobAction.Hug, $"{n * ZombieDt:F2} s into the hug the zombie does {store.Action[0]}");
            Check(store.Desired[0] == Vector2.Zero, "a hugging zombie wants to move");
            MobPose pose = MobPose.Of(store, 0, zombie);
            Check(pose.Hop == 0f && pose.Roll == 0f && pose.Squash == 0f, $"hug pose {pose}, expected a pitch only");
            maxPitch = Mathf.Max(maxPitch, pose.Pitch);
            minPitch = Mathf.Min(minPitch, pose.Pitch);
            if (previous < 0.5f * Mathf.DegToRad(zombie.HugPitchDegrees) && pose.Pitch >= 0.5f * Mathf.DegToRad(zombie.HugPitchDegrees))
                bumps++;
            previous = pose.Pitch;
        }
        Check(minPitch >= 0f && maxPitch > Mathf.DegToRad(5f) && maxPitch < Mathf.DegToRad(25f),
            $"the hug pitched {Mathf.RadToDeg(minPitch):F1}…{Mathf.RadToDeg(maxPitch):F1}°, expected a small forward pitch");
        Check(bumps >= 5, $"{bumps} bumps in 12 s of hugging, expected repeating");

        // The player turning the zombie around: a hug that started stays while the player is close, even beside it.
        ZombieStep(store, kinds, near with { Player = new Vector2(0.9f, 0f) });
        Check(store.Action[0] == MobAction.Hug, $"with the player beside it the hugging zombie does {store.Action[0]}");
        DecideFrames(store, kinds, near with { Player = new Vector2(0.9f, 0f) }, 60);
        Check(Mathf.Abs(MobBrain.WrapAngle(store.Heading[0] - Mathf.Pi / 2f)) < 0.05f, $"the hugging zombie faces {store.Heading[0]:F3}, the player is at +X (π/2)");

        // The player leaves: the hug ends.
        var away = near with { Player = new Vector2(3f, 0f) };
        ZombieStep(store, kinds, away);
        Check(store.Action[0] != MobAction.Hug, $"with the player 3 m away the zombie still does {store.Action[0]}");
        Check(store.Action[0] == MobAction.Chase || store.Action[0] is MobAction.Walk or MobAction.Turn or MobAction.Wait,
            $"after the hug: {store.Action[0]}");

        // A zombie that doesn't see the player (behind it) doesn't hug.
        (MobStore behind, _) = ZombieAt(Vector2.Zero);
        DecideFrames(behind, kinds, near with { Player = new Vector2(0f, -0.8f) }, 10);
        Check(behind.Action[0] != MobAction.Hug, $"a zombie with the player 0.8 m behind does {behind.Action[0]}");
    }

    [Test("Zombie: a player jump within 6 m still startles a chasing, hugging or confused zombie into its hop")]
    private static void ZombieStillStartles()
    {
        (MobStore store, MobKindSettings[] kinds) = ZombieAt(Vector2.Zero);
        MobKindSettings zombie = kinds[(int)MobKind.Zombie];
        var senses = new MobSenses { Player = new Vector2(0f, 4f), PlayerRadius = 0.3f };
        ZombieStep(store, kinds, senses);
        Check(store.Action[0] == MobAction.Chase, $"the zombie does {store.Action[0]}, expected Chase");
        ZombieStep(store, kinds, senses with { Jumped = true });
        Check(store.Action[0] == MobAction.Startled, $"a chasing zombie does {store.Action[0]} after a jump at 4 m, expected the hop");

        // Hugging: the hop, then back to the hug.
        (MobStore hugger, _) = ZombieAt(Vector2.Zero);
        var near = senses with { Player = new Vector2(0f, 0.8f) };
        DecideFrames(hugger, kinds, near, 3);
        Check(hugger.Action[0] == MobAction.Hug, $"the zombie does {hugger.Action[0]}, expected Hug");
        MobBrain.Decide(hugger, kinds, near with { Jumped = true }, ZombieDt);
        Check(hugger.Action[0] == MobAction.Startled, $"a hugging zombie does {hugger.Action[0]} after a jump, expected the hop");
        DecideFrames(hugger, kinds, near, (int)(zombie.HopSeconds / ZombieDt) + 3);
        Check(hugger.Action[0] == MobAction.Hug, $"after its hop the zombie does {hugger.Action[0]}, expected Hug again");

        // Confused: it hops too, and still ignores the player after.
        (MobStore confused, _) = ZombieAt(Vector2.Zero);
        confused.Action[0] = MobAction.Confused;
        confused.Left[0] = 1.5f;
        confused.Cooldown[0] = zombie.IgnoreSeconds;
        MobBrain.Decide(confused, kinds, senses with { Jumped = true }, ZombieDt);
        Check(confused.Action[0] == MobAction.Startled, $"a confused zombie does {confused.Action[0]} after a jump, expected the hop");
        DecideFrames(confused, kinds, senses, 60);
        Check(confused.Action[0] != MobAction.Chase, "after its hop a zombie that gave up chases again at once");
    }

    [Test("Zombie: a boulder in the way of a chase slides it along, it keeps chasing")]
    private static void ZombieChaseBlocked()
    {
        (MobStore store, MobKindSettings[] kinds) = ZombieAt(Vector2.Zero);
        MobKindSettings zombie = kinds[(int)MobKind.Zombie];
        var senses = new MobSenses { Player = new Vector2(0f, 10f), PlayerRadius = 0.3f };
        MobBrain.Decide(store, kinds, senses, ZombieDt);
        MobBrain.Decide(store, kinds, senses, ZombieDt);
        Check(store.Action[0] == MobAction.Chase && store.Desired[0] != Vector2.Zero, $"the zombie does {store.Action[0]}, wanting {store.Desired[0]}");
        // The slide moved it sideways only.
        Vector2 slid = store.Position[0] + new Vector2(0.03f, 0f);
        MobBrain.Resolve(store, 0, slid, zombie.Brain);
        Check(store.Action[0] == MobAction.Chase, $"a blocked chase became {store.Action[0]}");
        Check(store.Position[0] == slid, "Resolve didn't store where the blocked zombie ended up");
    }

    [Test("Zombie: with time stopped, a chase, a hug, a confusion and the cooldown change nothing")]
    private static void ZombieTimeStop()
    {
        var store = new MobStore(3, 31);
        for (int i = 0; i < 3; i++)
            store.Add(new Vector2(i * 30f, 0f), 0f, MobKind.Zombie);
        MobKindSettings[] kinds = MobKindSettings.Defaults();
        store.Action[1] = MobAction.Hug;
        store.Action[2] = MobAction.Confused;
        store.Left[2] = 1.5f;
        store.Cooldown[2] = 9f;
        var senses = new MobSenses { Player = new Vector2(0f, 5f), PlayerRadius = 0.3f };
        MobBrain.Decide(store, kinds, senses, ZombieDt);
        Check(store.Action[0] == MobAction.Chase, $"mob 0 does {store.Action[0]}, expected Chase");
        MobAction[] action = (MobAction[])store.Action.Clone();
        float[] heading = (float[])store.Heading.Clone(), left = (float[])store.Left.Clone(), cooldown = (float[])store.Cooldown.Clone();
        // A jump, a crouch and the player next to the hugging zombie: none of it counts with time stopped.
        var everything = senses with { Player = new Vector2(30f, 0.5f), Speed = 5f, Jumped = true, Crouching = true };
        for (int n = 0; n < 10; n++)
            MobBrain.Decide(store, kinds, everything, 0f);
        for (int i = 0; i < store.Count; i++)
            Check(store.Action[i] == action[i] && store.Heading[i] == heading[i] && store.Left[i] == left[i] && store.Cooldown[i] == cooldown[i]
                && store.Desired[i] == Vector2.Zero,
                $"zombie {i} changed with time stopped: {store.Action[i]} {store.Heading[i]} {store.Left[i]} {store.Cooldown[i]}");
    }

    [Test("Zombie: the store keeps each mob's cooldown through RemoveAt, Add starts it at 0")]
    private static void ZombieCooldownInStore()
    {
        var store = new MobStore(4, 31);
        for (int i = 0; i < 4; i++)
        {
            store.Add(new Vector2(i, 0f), 0f, MobKind.Zombie);
            store.Cooldown[i] = i + 1f;
        }
        store.RemoveAt(1); // the last (cooldown 4) moves into slot 1
        Check(store.Cooldown[0] == 1f && store.Cooldown[1] == 4f && store.Cooldown[2] == 3f, $"cooldowns after RemoveAt: {store.Cooldown[0]}, {store.Cooldown[1]}, {store.Cooldown[2]}");
        int added = store.Add(Vector2.Zero, 0f, MobKind.Zombie);
        Check(store.Cooldown[added] == 0f, $"a new mob starts with a cooldown of {store.Cooldown[added]}");
        store.Clear(5);
        added = store.Add(Vector2.Zero, 0f, MobKind.Zombie);
        Check(store.Cooldown[added] == 0f, $"a mob added after Clear starts with a cooldown of {store.Cooldown[added]}");
    }

    [Test("Zombie: the chase, the hug, the confusion and the cooldown allocate nothing")]
    private static void ZombieStepAllocatesNothing()
    {
        var store = new MobStore(8, 31);
        for (int i = 0; i < 8; i++)
            store.Add(new Vector2((i - 3.5f) * 0.85f, -2f), 0f, MobKind.Zombie);
        MobKindSettings[] kinds = MobKindSettings.Defaults();
        var senses = new MobSenses { Player = Vector2.Zero, PlayerRadius = 0.3f };
        for (int step = 0; step < 10; step++)
            ZombieStep(store, kinds, senses);
        int seen = 0; // a bit per action
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int step = 0; step < 60 * 20; step++)
        {
            // The player stands among them (hugs, a jump), then walks off along +Z (chases, give-ups).
            var now = senses with { Jumped = step % 200 == 0, Player = new Vector2(0f, Mathf.Max(0, step - 200) * ZombieDt * PlayerWalkSpeed) };
            ZombieStep(store, kinds, now);
            for (int i = 0; i < store.Count; i++)
            {
                _ = MobPose.Of(store, i, kinds[(int)store.Kind[i]]);
                seen |= 1 << (int)store.Action[i];
            }
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Check(allocated == 0, $"20 s of zombie steps allocated {allocated} bytes");
        foreach (MobAction a in new[] { MobAction.Chase, MobAction.Hug, MobAction.Confused, MobAction.Startled })
            Check((seen & (1 << (int)a)) != 0, $"no zombie did {a} in the allocation test");
    }
}
