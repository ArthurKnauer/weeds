using System;
using System.Threading.Tasks;
using Godot;

namespace Meadow.Tests;

// Tests of the stomp (docs/spooky-mobs.md, task 21): the player coming down on a skeleton's
// skull squashes it (flat at once, a short wobble, no moves, no body), beside it, walking
// into it or rising past its head doesn't; several under the feet all squash, a stunned one
// too; after 2 s it is gone and the spawner refills the count; the player bounces off.
// Marked [Test], run by TestRunner.
public partial class TestRunner
{
    private const float StompDt = 1f / 60f;

    /// <summary>
    /// Senses of the player at <paramref name="at"/> with its feet at <paramref name="feet"/>
    /// (scene Y), having come down <paramref name="fall"/> m in the air this frame (negative: risen).
    /// </summary>
    private static MobSenses Landing(Vector2 at, float feet, float fall) => new()
    {
        Player = at, PlayerRadius = 0.3f, PlayerFeet = feet, PlayerHeight = 1.73f, PlayerFall = fall,
    };

    /// <summary>One <paramref name="kind"/> standing at <paramref name="spot"/>, waiting, and one brain step with <paramref name="senses"/>: whether it was squashed.</summary>
    private static bool SquashedBy(in MobSenses senses, Vector2 spot, MobKind kind = MobKind.Skeleton, float lift = 0f)
    {
        MobStore store = StandingMobs(kind, spot);
        if (lift > 0f)
        {
            // Up in a copied jump (Lift is the copied jump's, read by the pose and the body).
            store.Action[0] = MobAction.Mimic;
            store.Left[0] = 0f;
            store.Lift[0] = lift;
        }
        int squashed = MobBrain.Decide(store, MobKindSettings.Defaults(), senses, StompDt);
        bool now = store.Action[0] == MobAction.Squashed;
        Check(squashed == (now ? 1 : 0), $"Decide reported {squashed} squashed, the store has {(now ? 1 : 0)}");
        return now;
    }

    [Test("Skeleton stomp: a landing on the skull squashes; beside it, walking into it or rising past its head doesn't")]
    private static void SkeletonStompLanding()
    {
        MobKindSettings skeleton = MobKindSettings.Defaults()[(int)MobKind.Skeleton];
        Check(skeleton.SquashedSeconds == 2f, $"squashed for {skeleton.SquashedSeconds} s, the plan says 2 s");
        var spot = new Vector2(5f, 3f);
        float top = skeleton.Height, reach = skeleton.Radius + 0.3f;

        Check(SquashedBy(Landing(spot, top - 0.05f, 0.1f), spot), "landing straight on the skull didn't squash it");
        Check(SquashedBy(Landing(spot + new Vector2(reach - 0.01f, 0f), top - 0.05f, 0.1f), spot), "landing 1 cm inside the two radii didn't squash it");
        Check(SquashedBy(Landing(spot, top - 0.3f, 0.301f), spot), "coming down from 1 mm above the skull didn't squash it");
        Check(!SquashedBy(Landing(spot + new Vector2(0f, reach + 0.01f), top - 0.05f, 0.1f), spot), "landing 1 cm beyond the two radii squashed it");
        Check(!SquashedBy(Landing(spot + new Vector2(1.5f, 0f), top - 0.05f, 0.1f), spot), "landing 1.5 m beside it squashed it");

        // Walking into it: on the ground, nothing comes down (task 18's block stops the player).
        Check(!SquashedBy(Landing(spot + new Vector2(reach - 0.05f, 0f), 0f, 0f), spot), "walking into it squashed it");
        Check(!SquashedBy(Landing(spot + new Vector2(reach, 0f), 0f, 0f), spot), "touching it on foot squashed it");
        // Rising past its head, and the top of a jump: never coming down across the skull's top.
        Check(!SquashedBy(Landing(spot, top + 0.05f, -0.1f), spot), "rising past the skull squashed it");
        Check(!SquashedBy(Landing(spot, top - 0.3f, -0.1f), spot), "rising beside its head squashed it");
        Check(!SquashedBy(Landing(spot + new Vector2(0.6f, 0f), top - 0.3f, 0.1f), spot), "coming down from a jump that peaked below the skull squashed it");
        Check(!SquashedBy(Landing(spot, top + 0.05f, 0.1f), spot), "coming down still above the skull squashed it");

        // Up in a copied jump, its skull is higher: a landing there counts, one through its old top doesn't.
        Check(SquashedBy(Landing(spot, top + 0.5f - 0.05f, 0.1f), spot, lift: 0.5f), "landing on a jumping skeleton's lifted skull didn't squash it");
        Check(!SquashedBy(Landing(spot, top - 0.05f, 0.1f), spot, lift: 0.5f), "crossing a jumping skeleton's old top squashed it");

        // Only the skeleton is stomped; time stopped changes nothing.
        for (int k = 0; k < MobKinds.Count; k++)
            if ((MobKind)k != MobKind.Skeleton)
                Check(!SquashedBy(Landing(spot, top - 0.05f, 0.1f), spot, (MobKind)k), $"a {MobKinds.Name((MobKind)k)} was squashed");
        MobStore still = StandingMobs(MobKind.Skeleton, spot);
        MobBrain.Decide(still, MobKindSettings.Defaults(), Landing(spot, top - 0.05f, 0.1f), 0f);
        Check(still.Action[0] != MobAction.Squashed, "squashed while time stood still");
    }

    [Test("Skeleton stomp: several under the feet all squash; a stunned one too, and the stomp beats an attack")]
    private static void SkeletonStompSeveralAndStunned()
    {
        MobKindSettings[] kinds = MobKindSettings.Defaults();
        float top = kinds[(int)MobKind.Skeleton].Height;
        MobStore crowd = StandingMobs(MobKind.Skeleton, new Vector2(0f, 0f), new Vector2(0.4f, 0f), new Vector2(-0.3f, 0.3f), new Vector2(2f, 0f));
        int squashed = MobBrain.Decide(crowd, kinds, Landing(new Vector2(0.1f, 0.1f), top - 0.05f, 0.1f), StompDt);
        Check(squashed == 3, $"{squashed} squashed, expected the three under the feet");
        for (int i = 0; i < 3; i++)
            Check(crowd.Action[i] == MobAction.Squashed, $"skeleton {i} under the feet does {crowd.Action[i]}");
        Check(crowd.Action[3] != MobAction.Squashed, "the one 1.9 m away was squashed");

        // Stunned first (the attack from the origin along +X), then landed on.
        (MobStore store, _) = MobsAt(MobKind.Skeleton, 1.5f);
        MobSenses near = StrafingJumper();
        DecideFrames(store, kinds, near, 5);
        MobBrain.Decide(store, kinds, near with { Attack = HitAlongX }, StompDt);
        Check(store.Action[0] == MobAction.Stunned, $"the hit skeleton does {store.Action[0]}");
        DecideFrames(store, kinds, near, 60); // knocked back, it has landed
        Check(store.Action[0] == MobAction.Stunned && store.Lift[0] == 0f, $"1 s after the hit: {store.Action[0]}, lift {store.Lift[0]}, expected stunned on the ground");
        Check(MobBrain.Decide(store, kinds, Landing(store.Position[0], top - 0.05f, 0.1f), StompDt) == 1 && store.Action[0] == MobAction.Squashed,
            $"a stunned skeleton landed on does {store.Action[0]}, expected Squashed");
        // An attack on a squashed one does nothing: no stun, and its time runs on.
        float left = store.Left[0];
        MobBrain.Decide(store, kinds, near with { Attack = HitAlongX }, StompDt);
        Check(store.Action[0] == MobAction.Squashed && Mathf.IsEqualApprox(store.Left[0], left - StompDt, 1e-5f),
            $"hit while squashed: {store.Action[0]}, {store.Left[0]:F4} s left (was {left:F4})");

        // An attack and a landing in the same frame: the stomp wins.
        (MobStore both, _) = MobsAt(MobKind.Skeleton, 1.5f);
        MobBrain.Decide(both, kinds, Landing(new Vector2(1.5f, 0f), top - 0.05f, 0.1f) with { Attack = HitAlongX }, StompDt);
        Check(both.Action[0] == MobAction.Squashed, $"hit and landed on in one frame it does {both.Action[0]}");
    }

    [Test("Skeleton broken apart: every piece starts where it stood, flies off whole, lands above the ground, shrinks away at the end")]
    private static void SkeletonShatters()
    {
        MobKindSettings skeleton = MobKindSettings.Defaults()[(int)MobKind.Skeleton];
        Vector3[] pivots = MobMesh.LoadRig(MobKind.Skeleton).Pivots;
        Span<Transform3D> from = stackalloc Transform3D[MobRig.BoneCount], bones = stackalloc Transform3D[MobRig.BoneCount];
        Span<Transform3D> other = stackalloc Transform3D[MobRig.BoneCount];
        MobRig.Pose(default, 0f, skeleton, pivots, from);
        float total = skeleton.SquashedSeconds;

        MobRig.Shatter(from, pivots, 0f, total, 0.37f, skeleton, bones);
        for (int b = 0; b < MobRig.BoneCount; b++)
            Check(bones[b].IsEqualApprox(from[b]), $"at the stomp bone {(RigBone)b} is {bones[b]}, expected its pose {from[b]}");

        float apart = float.PositiveInfinity;
        for (float t = 0.05f; t < total - 0.35f; t += 0.05f)
        {
            MobRig.Shatter(from, pivots, t, total - t, 0.37f, skeleton, bones);
            for (int b = 0; b < MobRig.BoneCount; b++)
            {
                Basis turn = bones[b].Basis * from[b].Basis.Inverse();
                Check(Mathf.Abs(turn.Determinant() - 1f) < 1e-3f && (turn * turn.Transposed()).IsEqualApprox(Basis.Identity), $"{t:F2} s: bone {(RigBone)b} isn't a rigid turn ({turn})");
                Vector3 joint = bones[b] * pivots[b];
                Check(joint.Y >= MobRig.PieceRest - 1e-4f, $"{t:F2} s: bone {(RigBone)b}'s joint is at {joint.Y:F3} m, under the ground");
                if (t >= 0.5f)
                    apart = MathF.Min(apart, joint.DistanceTo(from[b] * pivots[b]));
            }
        }
        Check(apart > 0.5f, $"after 0.5 s a piece has flown only {apart:F2} m from where it stood");

        // Another mob breaks differently; the same mob the same.
        MobRig.Shatter(from, pivots, 0.6f, total - 0.6f, 0.37f, skeleton, bones);
        MobRig.Shatter(from, pivots, 0.6f, total - 0.6f, 0.81f, skeleton, other);
        Check(!bones[(int)RigBone.Head].IsEqualApprox(other[(int)RigBone.Head]), "two mobs' heads flew the same way");
        MobRig.Shatter(from, pivots, 0.6f, total - 0.6f, 0.37f, skeleton, other);
        Check(bones[(int)RigBone.Head].IsEqualApprox(other[(int)RigBone.Head]), "the same mob's head flew two ways");

        // At the end the pieces are gone: shrunk to nothing.
        MobRig.Shatter(from, pivots, total, 0f, 0.37f, skeleton, bones);
        for (int b = 0; b < MobRig.BoneCount; b++)
            Check(bones[b].Basis.Scale.Length() < 1e-4f, $"at the end bone {(RigBone)b} is scaled {bones[b].Basis.Scale}, expected nothing");
    }

    [Test("Skeleton squashed: stands where it was (its pieces fly), no moves, nothing rouses it; gone after 2 s")]
    private static void SkeletonSquashedLook()
    {
        MobKindSettings[] kinds = MobKindSettings.Defaults();
        MobKindSettings skeleton = kinds[(int)MobKind.Skeleton];
        (MobStore store, _) = MobsAt(MobKind.Skeleton, 1.5f);
        MobSenses near = StrafingJumper();
        DecideFrames(store, kinds, near, 30); // copying a strafing jump
        Vector2 position = store.Position[0];
        float heading = store.Heading[0];
        MobBrain.Decide(store, kinds, Landing(position, store.Lift[0] + skeleton.Height - 0.05f, 0.1f), StompDt);
        Check(store.Action[0] == MobAction.Squashed, $"landed on it does {store.Action[0]}");
        // The player jumps, crouches, hits it and strafes beside it: nothing changes but the time.
        var rousing = near with { Jumped = true, Crouching = true, Attack = HitAlongX, Player = position + new Vector2(0.5f, 0.5f) };
        int frames = 0; // brain steps since the stomp
        for (int n = 0; n < 300 && !MobBrain.Gone(store, 0); n++)
        {
            float elapsed = n * StompDt;
            MobPose pose = MobPose.Of(store, 0, skeleton);
            Check(pose == default, $"squashed {elapsed:F2} s its pose is {pose}: expected upright on the ground (the rig's pieces fly)");
            Check(store.Desired[0] == Vector2.Zero && store.Lift[0] == 0f && store.Anticipation[0] == 0f && store.Heading[0] == heading,
                $"squashed {elapsed:F2} s: step {store.Desired[0]}, lift {store.Lift[0]}, anticipation {store.Anticipation[0]}, heading {store.Heading[0]}");
            Check(store.Action[0] == MobAction.Squashed, $"squashed {elapsed:F2} s it does {store.Action[0]}");
            Check(MobPose.ShockOf(store, 0, skeleton) == 0f, "a squashed skeleton shakes");
            MobBrain.Decide(store, kinds, rousing with { Attack = n % 20 == 0 ? HitAlongX : default }, StompDt);
            frames++;
        }
        Check(MobBrain.Gone(store, 0), "still there 5 s after the stomp");
        Check(Mathf.Abs(frames * StompDt - skeleton.SquashedSeconds) <= 1.5f * StompDt, $"gone after {frames * StompDt:F3} s, expected {skeleton.SquashedSeconds} s");
        Check(MobBrain.Gone(store, 0) && store.Action[0] == MobAction.Squashed, "gone, it must stay squashed until the spawner takes it");
        (MobStore other, _) = MobsAt(MobKind.Skeleton, 1.5f);
        Check(!MobBrain.Gone(other, 0), "a waiting skeleton counts as gone");
    }

    [Test("Skeleton squashed: the spawner removes it after 2 s and refills the count out of sight")]
    private static void SkeletonSquashedDespawns()
    {
        MobKindSettings[] kinds = MobKindSettings.Defaults();
        float top = kinds[(int)MobKind.Skeleton].Height;
        var settings = new MobSpawnSettings { Count = 4, TeamSizeMax = 1 }; // the one squashed respawns alone
        var store = new MobStore(4, 9);
        MobSpawning.FirstFill(store, settings, Vector2.Zero, 9);
        store.Position[0] = Vector2.Zero; // under the player; the others are 15 m away or more
        for (int i = 0; i < store.Count; i++)
        {
            store.Action[i] = MobAction.Wait;
            store.Left[i] = 100f;
        }
        var standing = new MobSenses { Player = new Vector2(0f, 1f), PlayerRadius = 0.3f, PlayerHeight = 1.73f };
        Check(MobBrain.Decide(store, kinds, Landing(Vector2.Zero, top - 0.05f, 0.1f), StompDt) == 1, "the landing didn't squash the one under the player");
        int frames = 1;
        while (MobSpawning.Respawn(store, settings, Vector2.Zero) == 0 && frames < 300)
        {
            Check(store.Count == 4 && store.Action[0] == MobAction.Squashed, $"{frames * StompDt:F2} s after the stomp: {store.Count} mobs, the first does {store.Action[0]}");
            MobBrain.Decide(store, kinds, standing, StompDt);
            frames++;
        }
        Check(Mathf.Abs((frames - 1) * StompDt - kinds[(int)MobKind.Skeleton].SquashedSeconds) <= 1.5f * StompDt,
            $"the spawner took it {(frames - 1) * StompDt:F3} s after the stomp, expected 2 s");
        Check(store.Count == 4, $"{store.Count} mobs after the despawn, expected the count (4) refilled");
        for (int i = 0; i < store.Count; i++)
            Check(store.Action[i] != MobAction.Squashed, $"mob {i} is still squashed after the respawn");
        float newest = store.Position[store.Count - 1].Length();
        Check(newest >= settings.SpawnMinRadius - 1e-3f && newest <= settings.SpawnMaxRadius + 1e-3f,
            $"the new mob appeared {newest:F1} m from the player, expected in the ring {settings.SpawnMinRadius} … {settings.SpawnMaxRadius} m");
    }

    [Test("Skeleton squashed: no collisions, it neither pushes nor is pushed, and the player has nothing to stand on")]
    private static void SkeletonSquashedNoCollisions()
    {
        MobKindSettings[] kinds = MobKindSettings.Defaults();
        MobKindSettings skeleton = kinds[(int)MobKind.Skeleton];
        float top = skeleton.Height;
        // Two skeletons overlapping (0.5 m apart, radii 0.45 each); the player lands on the first only.
        Vector2 a = Vector2.Zero, b = new(0.5f, 0f), player = new(-0.4f, 0f);
        MobStore store = StandingMobs(MobKind.Skeleton, a, b);
        Check(MobBody.Has(store, 0, skeleton) && MobBody.Has(store, 1, skeleton), "standing skeletons have no body");
        MobMotion motion = OpenMotion();
        int squashed = motion.Step(store, kinds, Landing(player, top - 0.05f, 0.1f), StompDt);
        Check(squashed == 1 && store.Action[0] == MobAction.Squashed && store.Action[1] != MobAction.Squashed,
            $"the step squashed {squashed}: {store.Action[0]}, {store.Action[1]}, expected the first only");
        Check(!MobBody.Has(store, 0, skeleton) && MobBody.Has(store, 1, skeleton), "the squashed one still has a body, or the other lost its own");
        Check(motion.Collision.Count == 1, $"{motion.Collision.Count} bodies collide, expected the standing one only");
        // The player drops through to the ground on its spot: nobody is pushed.
        for (int n = 0; n < 30; n++)
            motion.Step(store, kinds, Landing(player, 0f, 0f), StompDt);
        Check(store.Position[0] == a && store.Position[1] == b, $"overlapping a squashed skeleton they moved to {store.Position[0]}, {store.Position[1]}");
        for (int i = 0; i < store.Count; i++)
            Check(store.Velocity[i] == Vector2.Zero, $"skeleton {i} moves at {store.Velocity[i]}");
        // A zombie has no body anyway (its kind doesn't collide).
        MobStore zombie = StandingMobs(MobKind.Zombie, a);
        Check(!MobBody.Has(zombie, 0, kinds[(int)MobKind.Zombie]), "a zombie has a body");
    }

    [Test("Player stomp: Fall says how far the feet came down in the air; a bounce off a skeleton lifts the player 1.1 jumps")]
    private async Task PlayerStompBounce()
    {
        var ground = new FlatGround { Elevation = 0f };
        var player = new PlayerController { Ground = ground };
        AddChild(ground);
        AddChild(player);
        await NextFrame();
        try
        {
            await NextFrame();
            Check(player.Grounded && player.Fall == 0f, $"standing on the ground: grounded {player.Grounded}, fall {player.Fall}");
            float jump = player.JumpVelocity * player.JumpVelocity / (2f * player.Gravity);
            float bounce = MobKindSettings.Defaults()[(int)MobKind.Skeleton].StompBounce;
            Check(bounce == 1.1f, $"the bounce off a skeleton is {bounce} of a jump, expected 1.1");

            // Up on a skull's height, falling.
            const float start = 2.1f;
            player.GlobalPosition = new Vector3(0f, start, 0f);
            for (int n = 0; n < 3; n++)
                await NextFrame();
            Check(player.Fall > 0f && !player.Grounded, $"falling from {start} m: fall {player.Fall}, grounded {player.Grounded}");

            // The bounce off it: up 1.1 jumps' height, then down to the ground.
            player.GlobalPosition = new Vector3(0f, start, 0f);
            player.Bounce(bounce);
            float apex = start;
            bool rose = false;
            ulong begin = Time.GetTicksMsec();
            for (int n = 0; n < 5000 && Time.GetTicksMsec() - begin < 3000 && !player.Grounded; n++)
            {
                await NextFrame();
                rose |= player.Fall < 0f;
                apex = Mathf.Max(apex, player.GlobalPosition.Y);
            }
            float height = apex - start;
            Check(rose, "Fall never went negative while rising");
            Check(height > 1.02f * jump && height < 1.15f * jump, $"the bounce rose {height:F3} m, expected about 1.1 jumps ({1.1f * jump:F3} m)");
            Check(player.Grounded && player.GlobalPosition.Y == 0f, $"after the bounce the player is at {player.GlobalPosition}, grounded {player.Grounded}");

            // Flying, a bounce does nothing.
            player.SetFlying(true);
            player.GlobalPosition = new Vector3(0f, start, 0f);
            await NextFrame();
            float y = player.GlobalPosition.Y;
            player.Bounce(bounce);
            await NextFrame();
            Check(Mathf.Abs(player.GlobalPosition.Y - y) < 0.05f && player.Fall == 0f, $"a bounce while flying moved the player from {y} to {player.GlobalPosition.Y}, fall {player.Fall}");
        }
        finally
        {
            player.QueueFree();
            ground.QueueFree();
            Input.MouseMode = Input.MouseModeEnum.Visible;
        }
    }

    [Test("Skeleton stomp: stomps, squashed poses and their despawns allocate nothing")]
    private static void SkeletonStompAllocatesNothing()
    {
        MobKindSettings[] kinds = MobKindSettings.Defaults();
        MobKindSettings skeleton = kinds[(int)MobKind.Skeleton];
        float top = skeleton.Height;
        var settings = new MobSpawnSettings { Count = 8, TeamSizeMax = 1, SpawnNearRadius = 0f, SpawnMinRadius = 0.5f, SpawnMaxRadius = 6f, DespawnRadius = 300f };
        var store = new MobStore(8, 21);
        MobSpawning.FirstFill(store, settings, Vector2.Zero, 21);
        MobMotion motion = OpenMotion();
        var idle = new MobSenses { Player = new Vector2(0f, 50f), PlayerRadius = 0.3f, PlayerHeight = 1.73f };
        for (int n = 0; n < 5; n++)
            motion.Step(store, kinds, idle, StompDt); // warm-up: the scratch arrays grow once
        int squashed = 0, removed = 0;
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int n = 0; n < 400; n++)
        {
            // Every half second land on another mob.
            MobSenses senses = n % 30 == 0 ? Landing(store.Position[n / 30 % store.Count], top - 0.05f, 0.1f) : idle;
            squashed += motion.Step(store, kinds, senses, StompDt);
            for (int i = 0; i < store.Count; i++)
                MobPose.Of(store, i, skeleton);
            removed += MobSpawning.Respawn(store, settings, Vector2.Zero);
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Check(allocated == 0, $"400 steps with stomps allocated {allocated} bytes");
        Check(squashed > 3 && removed > 3, $"{squashed} squashed and {removed} respawned in the allocation test, expected several");
    }
}
