using System;
using Godot;

namespace Meadow.Tests;

// Tests of the skeleton's acts (docs/spooky-mobs.md, task 22): a mirroring skeleton standing still
// in front of the player plays a head bob, a waddle or a head spin after random gaps, from its own
// stream; none behind or beside the player, none while it copies a step, a crouch or a jump, none
// while stunned or squashed; a cut restarts the gap; the rig plays each act as a layer that blends
// in and out, and the head spin ends where it started. Marked [Test], run by TestRunner.
public partial class TestRunner
{
    private const float ActDt = 1f / 60f;

    // The game's camera: 72° vertical at 16:9.
    private static readonly float ActCosHalfView = Mathf.Cos(MobSenses.HorizontalHalfView(72f, 16f / 9f, false));

    /// <summary>Skeletons at <paramref name="spots"/> (scene XZ) facing the origin, waiting, with store seed <paramref name="seed"/>.</summary>
    private static (MobStore Store, MobKindSettings[] Kinds) Actors(int seed, params Vector2[] spots)
    {
        var store = new MobStore(spots.Length, seed);
        foreach (Vector2 spot in spots)
        {
            int i = store.Add(spot, MobBrain.HeadingTo(-spot, 0f), MobKind.Skeleton);
            store.Action[i] = MobAction.Wait;
            store.Left[i] = 100f;
        }
        return (store, MobKindSettings.Defaults());
    }

    /// <summary>An echo of the player doing <paramref name="sample"/> for the last second, read at 1 s.</summary>
    private static PlayerEcho SteadyEcho(EchoSample sample)
    {
        var echo = new PlayerEcho();
        for (int n = 0; n <= 60; n++)
            echo.Record(n / 60.0, sample);
        return echo;
    }

    private static readonly EchoSample StandingStill = default;
    private static readonly EchoSample SteppingSideways = new(1f, false, false);
    private static readonly EchoSample CrouchingDown = new(0f, false, true);
    private static readonly EchoSample Jumping = new(0f, true, false); // pressed every frame: it jumps again as it lands

    /// <summary>
    /// Senses of the player at the origin doing <paramref name="sample"/>, its camera there too,
    /// looking along +X (so a skeleton on +X is in front, one on −X behind).
    /// </summary>
    private static MobSenses FacingX(EchoSample sample) => new()
    {
        Player = Vector2.Zero, Camera = Vector2.Zero, View = new Vector2(1f, 0f), CosHalfView = ActCosHalfView,
        Heading = Mathf.Pi / 2f, PlayerRadius = 0.3f, PlayerHeight = 1.73f, Echo = SteadyEcho(sample), Time = 1.0,
    };

    /// <summary>Steps the brain until mob <paramref name="i"/> acts (at most <paramref name="seconds"/>): whether it did.</summary>
    private static bool UntilActing(MobStore store, MobKindSettings[] kinds, in MobSenses senses, int i, float seconds = 10f)
    {
        for (float t = 0f; t < seconds; t += ActDt)
        {
            MobBrain.Decide(store, kinds, senses, ActDt);
            if (store.Act[i] != MobAct.None)
                return true;
        }
        return false;
    }

    /// <summary>Steps the brain for <paramref name="seconds"/>: how many frames each mob acted. Checks an acting mob mirrors and stands.</summary>
    private static int[] FramesActing(MobStore store, MobKindSettings[] kinds, in MobSenses senses, float seconds)
    {
        var acting = new int[store.Count];
        for (float t = 0f; t < seconds; t += ActDt)
        {
            MobBrain.Decide(store, kinds, senses, ActDt);
            for (int i = 0; i < store.Count; i++)
            {
                if (store.Act[i] == MobAct.None)
                    continue;
                acting[i]++;
                Check(store.Action[i] == MobAction.Mimic && store.Desired[i] == Vector2.Zero && store.Lift[i] == 0f && store.Left[i] == 0f,
                    $"mob {i} plays {store.Act[i]} while it does {store.Action[i]}, step {store.Desired[i]}, lift {store.Lift[i]}, squash {store.Left[i]}");
            }
        }
        return acting;
    }

    [Test("Skeleton acts: only mirroring in front of the player and standing; none behind or beside it, none while copying a step, crouch or jump")]
    private static void SkeletonActsInFrontStanding()
    {
        // In front (in the camera's view), behind the player, beside it (90° off the view).
        (MobStore store, MobKindSettings[] kinds) = Actors(31, new Vector2(4f, 0f), new Vector2(-4f, 0f), new Vector2(0f, 4f));
        MobSenses standing = FacingX(StandingStill);
        int[] acting = FramesActing(store, kinds, standing, 20f);
        for (int i = 0; i < store.Count; i++)
            Check(store.Action[i] == MobAction.Mimic, $"skeleton {i} does {store.Action[i]}, expected to mirror the player 4 m away");
        Check(acting[0] > 0, "the skeleton in front of the player never acted in 20 s");
        Check(acting[1] == 0, $"the skeleton behind the player acted for {acting[1]} frames");
        Check(acting[2] == 0, $"the skeleton beside the player (out of view) acted for {acting[2]} frames");

        foreach ((string what, EchoSample move) in new[] { ("a sideways step", SteppingSideways), ("a crouch", CrouchingDown), ("a jump", Jumping) })
        {
            Check(UntilActing(store, kinds, standing, 0), $"before {what} the skeleton in front didn't act within 10 s");
            MobSenses moving = FacingX(move);
            MobBrain.Decide(store, kinds, moving, ActDt);
            Check(store.Act[0] == MobAct.None, $"{what} copied didn't cut the act off: it plays {store.Act[0]}");
            int[] meanwhile = FramesActing(store, kinds, moving, 8f);
            Check(meanwhile[0] == 0, $"while copying {what} it acted for {meanwhile[0]} frames");

            // Standing again: the gap starts again once it stands still (landed, slowed down, the crouch
            // eased out), a whole one (1–4 s).
            float until = 0f, since = 0f;
            MobKindSettings skeleton = kinds[(int)MobKind.Skeleton];
            while (until < 10f && store.Act[0] == MobAct.None)
            {
                MobBrain.Decide(store, kinds, standing, ActDt);
                until += ActDt;
                since = MobActs.CanAct(store, 0, skeleton, standing, ActDt) ? since + ActDt : 0f;
            }
            Check(since >= 1f && since <= 4.05f, $"after {what} the next act began {since:F2} s after standing still again, expected a whole gap of 1–4 s");
        }
    }

    [Test("Skeleton acts: none while stunned or squashed; a hit or a stomp cuts the act off")]
    private static void SkeletonActsNotStunnedOrSquashed()
    {
        // 1.5 m along +X: inside the attack sphere of the player at the origin facing +X.
        (MobStore store, MobKindSettings[] kinds) = Actors(31, new Vector2(1.5f, 0f));
        MobKindSettings skeleton = kinds[(int)MobKind.Skeleton];
        MobSenses standing = FacingX(StandingStill);
        Check(UntilActing(store, kinds, standing, 0), "the skeleton in front didn't act within 10 s");
        MobBrain.Decide(store, kinds, standing with { Attack = HitAlongX }, ActDt);
        Check(store.Action[0] == MobAction.Stunned && store.Act[0] == MobAct.None, $"hit: {store.Action[0]}, act {store.Act[0]}, expected stunned, no act");
        int frames = 0;
        while (store.Action[0] == MobAction.Stunned && frames++ < 200)
        {
            MobBrain.Decide(store, kinds, standing, ActDt);
            Check(store.Act[0] == MobAct.None, $"stunned {frames} frames it plays {store.Act[0]}");
        }
        // The stun ends in a wander action; the next step it mirrors again.
        MobBrain.Decide(store, kinds, standing, ActDt);
        Check(store.Action[0] == MobAction.Mimic, $"after the stun it does {store.Action[0]}, expected to mirror again");
        Check(UntilActing(store, kinds, standing, 0), "after the stun it didn't act again within 10 s");

        // The player comes down on its skull.
        var stomp = standing with { Player = store.Position[0], PlayerFeet = skeleton.Height - 0.05f, PlayerFall = 0.1f };
        MobBrain.Decide(store, kinds, stomp, ActDt);
        Check(store.Action[0] == MobAction.Squashed && store.Act[0] == MobAct.None, $"stomped: {store.Action[0]}, act {store.Act[0]}, expected squashed, no act");
        for (frames = 0; !MobBrain.Gone(store, 0) && frames < 200; frames++)
        {
            MobBrain.Decide(store, kinds, standing, ActDt);
            Check(store.Act[0] == MobAct.None, $"squashed {frames} frames it plays {store.Act[0]}");
        }
    }

    // Skeletons spread in front of the player at the origin looking along +X, all in view.
    private static readonly Vector2[] Audience =
    [
        new(3f, 0f), new(4f, 1f), new(5f, -1.5f), new(6f, 2f), new(7f, -2.5f), new(8f, 0.5f), new(9f, -0.5f), new(10f, 3f),
    ];

    [Test("Skeleton acts: gaps within the range, each act's length within its own, every act played by its weight")]
    private static void SkeletonActGapsAndLengths()
    {
        (MobStore store, MobKindSettings[] kinds) = Actors(5, Audience);
        MobKindSettings skeleton = kinds[(int)MobKind.Skeleton];
        Check(skeleton.ActGapMinSeconds == 1f && skeleton.ActGapMaxSeconds == 4f, $"gaps {skeleton.ActGapMinSeconds}–{skeleton.ActGapMaxSeconds} s, the plan says 1–4 s");
        (float shortest, float longest, int[] played) = ActStats(store, kinds, FacingX(StandingStill), 200f, skeleton.ActGapMinSeconds, skeleton.ActGapMaxSeconds);
        int total = played[1] + played[2] + played[3];
        Check(total >= 100, $"{total} acts in 200 s by 8 skeletons, expected about one per 4.5 s each");
        Check(shortest < 1.3f && longest > 3.7f, $"gaps ran {shortest:F2} … {longest:F2} s, expected them spread over 1–4 s");
        for (int a = 1; a <= 3; a++)
            Check(played[a] > total / 5, $"{(MobAct)a} played {played[a]} of {total} times, expected about a third");

        // Tuned: short gaps, no head spins.
        skeleton.ActGapMinSeconds = 0.5f;
        skeleton.ActGapMaxSeconds = 0.6f;
        skeleton.HeadSpinWeight = 0f;
        (shortest, longest, played) = ActStats(store, kinds, FacingX(StandingStill), 40f, 0.5f, 0.6f);
        Check(played[(int)MobAct.HeadSpin] == 0 && played[(int)MobAct.HeadBob] > 10 && played[(int)MobAct.Waddle] > 10,
            $"with no head spin weight: {played[1]} head bobs, {played[2]} waddles, {played[3]} head spins");
        skeleton.HeadBobWeight = skeleton.WaddleWeight = 0f;
        (_, _, played) = ActStats(store, kinds, FacingX(StandingStill), 20f, 0.5f, 0.6f);
        Check(played[1] + played[2] + played[3] == 0, "with every weight 0 it still acts");
    }

    /// <summary>
    /// Steps the brain for <paramref name="seconds"/>, checking every gap between two acts lies in
    /// [<paramref name="gapMin"/>, <paramref name="gapMax"/>] and every act's length in its range (to a
    /// frame): the shortest and longest gap seen and how often each act began (indexed by <see cref="MobAct"/>).
    /// </summary>
    private static (float Shortest, float Longest, int[] Played) ActStats(MobStore store, MobKindSettings[] kinds, in MobSenses senses,
        float seconds, float gapMin, float gapMax)
    {
        int n = store.Count;
        var began = new int[n];
        var ended = new int[n];
        var was = new MobAct[n];
        var played = new int[4];
        Array.Fill(began, -1);
        Array.Fill(ended, -1);
        for (int i = 0; i < n; i++)
            was[i] = store.Act[i];
        float shortest = float.MaxValue, longest = 0f;
        const float slack = 1.5f * ActDt;
        int frames = (int)(seconds / ActDt);
        for (int f = 0; f < frames; f++)
        {
            MobBrain.Decide(store, kinds, senses, ActDt);
            for (int i = 0; i < n; i++)
            {
                MobAct now = store.Act[i];
                if (now == was[i])
                    continue;
                if (was[i] != MobAct.None)
                {
                    // An act ended (it isn't cut here: the senses don't change).
                    (float min, float max) = MobActs.Length(was[i]);
                    float length = (f - began[i]) * ActDt;
                    Check(began[i] < 0 || length >= min - slack && length <= max + slack, $"{was[i]} lasted {length:F3} s, expected {min}–{max} s");
                    ended[i] = f;
                }
                if (now != MobAct.None)
                {
                    played[(int)now]++;
                    if (ended[i] >= 0)
                    {
                        float gap = (f - ended[i]) * ActDt;
                        Check(gap >= gapMin - slack && gap <= gapMax + slack, $"a gap of {gap:F3} s, expected {gapMin}–{gapMax} s");
                        shortest = Mathf.Min(shortest, gap);
                        longest = Mathf.Max(longest, gap);
                    }
                    began[i] = f;
                }
                was[i] = now;
            }
        }
        return (shortest, longest, played);
    }

    [Test("Skeleton acts: the same seed plays the same acts at the same times, another seed others")]
    private static void SkeletonActsAreDeterministic()
    {
        (MobStore a, MobKindSettings[] kinds) = Actors(7, Audience);
        (MobStore b, _) = Actors(7, Audience);
        (MobStore c, _) = Actors(8, Audience);
        MobSenses senses = FacingX(StandingStill);
        int same = 0, differ = 0, acting = 0;
        for (int f = 0; f < 60 * 60; f++)
        {
            MobBrain.Decide(a, kinds, senses, ActDt);
            MobBrain.Decide(b, kinds, senses, ActDt);
            MobBrain.Decide(c, kinds, senses, ActDt);
            for (int i = 0; i < a.Count; i++)
            {
                if (a.Act[i] == b.Act[i] && a.ActLeft[i] == b.ActLeft[i] && a.ActLength[i] == b.ActLength[i])
                    same++;
                if (a.Act[i] != c.Act[i])
                    differ++;
                if (a.Act[i] != MobAct.None)
                    acting++;
            }
        }
        Check(same == 60 * 60 * a.Count, $"the same seed differs in {60 * 60 * a.Count - same} mob-frames");
        Check(acting > 0, "nobody acted in a minute");
        Check(differ > acting / 4, $"another seed plays differently in only {differ} mob-frames of {acting} acting");
    }

    /// <summary>Animates two standing rigs, one calm, one with <paramref name="act"/> of <paramref name="length"/> s cut off at <paramref name="cut"/> s, for <paramref name="seconds"/>; calls <paramref name="each"/> with the time, both rigs and both poses every frame.</summary>
    private delegate void RigFrame(float t, in RigState calm, in RigState acting, ReadOnlySpan<Transform3D> calmBones, ReadOnlySpan<Transform3D> actBones);

    private static void PlayAct(MobAct act, float length, float cut, float seconds, RigFrame each)
    {
        MobKindSettings skeleton = MobKindSettings.Defaults()[(int)MobKind.Skeleton];
        Vector3[] pivots = MobMesh.LoadRig(MobKind.Skeleton).Pivots;
        Span<Transform3D> calmBones = stackalloc Transform3D[MobRig.BoneCount], actBones = stackalloc Transform3D[MobRig.BoneCount];
        RigState calm = default, acting = default;
        var stand = new RigDrive(Vector2.Zero, 0f, 0f, 0f);
        for (int n = 0; n * ActDt < seconds; n++)
        {
            // As the brain counts: the act shows while its time left is above 0.
            float t = n * ActDt;
            bool on = t < MathF.Min(length, cut);
            MobRig.Animate(ref calm, stand, skeleton, ActDt);
            MobRig.Animate(ref acting, on ? stand with { Act = act, ActTime = t, ActLength = length } : stand, skeleton, ActDt);
            MobRig.Pose(calm, 0f, skeleton, pivots, calmBones);
            MobRig.Pose(acting, 0f, skeleton, pivots, actBones);
            each(t, calm, acting, calmBones, actBones);
        }
    }

    // Where the skull faces, level (the head bone turns the mesh's front, +Z).
    private static Vector3 Face(ReadOnlySpan<Transform3D> bones)
    {
        Vector3 face = bones[(int)RigBone.Head].Basis * Vector3.Back;
        return new Vector3(face.X, 0f, face.Z).Normalized();
    }

    [Test("Skeleton head spin: the skull turns one full turn about its neck, eased, the body still, and ends where it started; a cut fades out smoothly")]
    private static void SkeletonHeadSpin()
    {
        const float length = 1.4f;
        float turned = 0f, farthest = 0f, fastest = 0f;
        Vector3 last = Vector3.Back;
        bool still = true, springs = true;
        Transform3D endCalm = default, endAct = default;
        PlayAct(MobAct.HeadSpin, length, float.MaxValue, length + MobRig.ActBlendSeconds + 0.1f, (float t, in RigState calm, in RigState acting, ReadOnlySpan<Transform3D> c, ReadOnlySpan<Transform3D> a) =>
        {
            for (int b = 0; b < MobRig.BoneCount; b++)
                still &= b == (int)RigBone.Head || c[b] == a[b];
            springs &= calm.Head == acting.Head && calm.Lean == acting.Lean && calm.Squash == acting.Squash;
            Vector3 face = Face(a);
            float step = Mathf.Atan2(last.Cross(face).Y, last.Dot(face));
            turned += step;
            fastest = Mathf.Max(fastest, Mathf.Abs(step));
            farthest = Mathf.Max(farthest, face.AngleTo(Vector3.Back));
            last = face;
            endCalm = c[(int)RigBone.Head];
            endAct = a[(int)RigBone.Head];
        });
        Check(still, "the head spin moved a bone other than the head");
        Check(springs, "the head spin changed the springs");
        Check(Mathf.Abs(Mathf.Abs(turned) - Mathf.Tau) < 0.05f, $"the skull turned {Mathf.RadToDeg(turned):F1}° in all, expected one full turn");
        Check(farthest > Mathf.DegToRad(175f), $"the skull faced at most {Mathf.RadToDeg(farthest):F1}° away, expected round to the back");
        Check(fastest < 0.2f, $"the skull turned up to {fastest:F3} rad in a frame, expected an eased spin");
        Check(endAct == endCalm, "after the spin and the fade the head isn't where it started");

        // Cut off past half way (the skull facing back): it turns on to the front, smoothly, within the fade.
        turned = 0f;
        fastest = 0f;
        last = Vector3.Back;
        const float cut = 0.6f * length;
        bool settled = true;
        PlayAct(MobAct.HeadSpin, length, cut, cut + MobRig.ActBlendSeconds + 0.1f, (float t, in RigState calm, in RigState acting, ReadOnlySpan<Transform3D> c, ReadOnlySpan<Transform3D> a) =>
        {
            Vector3 face = Face(a);
            float step = Mathf.Atan2(last.Cross(face).Y, last.Dot(face));
            turned += step;
            fastest = Mathf.Max(fastest, Mathf.Abs(step));
            last = face;
            if (t > cut + MobRig.ActBlendSeconds + 2f * ActDt)
                settled &= a[(int)RigBone.Head] == c[(int)RigBone.Head];
        });
        Check(fastest < 0.35f, $"the cut spin jumped {fastest:F3} rad in a frame, expected a smooth fade");
        Check(settled, $"the cut spin isn't back at rest {MobRig.ActBlendSeconds} s after the cut");
        Check(Mathf.Abs(Mathf.Abs(turned) - Mathf.Tau) < 0.05f, $"the cut spin turned {Mathf.RadToDeg(turned):F1}° in all, expected on round to the front (360°)");
    }

    [Test("Skeleton head bob and waddle: the head nods to a beat; the body rolls left and right, the legs stepping in turn; both fade back to rest")]
    private static void SkeletonHeadBobAndWaddle()
    {
        // Head bob: nods down and up again a few times, by a clear angle.
        float deepest = 0f;
        int nods = 0;
        bool down = false, rested = true;
        PlayAct(MobAct.HeadBob, 1.5f, float.MaxValue, 1.5f + MobRig.ActBlendSeconds + 0.1f, (float t, in RigState calm, in RigState acting, ReadOnlySpan<Transform3D> c, ReadOnlySpan<Transform3D> a) =>
        {
            Vector3 face = a[(int)RigBone.Head].Basis * Vector3.Back, rest = c[(int)RigBone.Head].Basis * Vector3.Back;
            float nod = Mathf.Asin(Mathf.Clamp(rest.Y - face.Y, -1f, 1f)); // + down
            deepest = Mathf.Max(deepest, nod);
            if (!down && nod > Mathf.DegToRad(8f))
            {
                down = true;
                nods++;
            }
            else if (down && nod < Mathf.DegToRad(3f))
                down = false;
            if (t > 1.5f + MobRig.ActBlendSeconds + 2f * ActDt)
                for (int b = 0; b < MobRig.BoneCount; b++)
                    rested &= a[b] == c[b];
        });
        Check(nods >= 2, $"the head bob nodded {nods} times in 1.5 s, expected a beat");
        Check(deepest > Mathf.DegToRad(10f) && deepest < Mathf.DegToRad(40f), $"the deepest nod {Mathf.RadToDeg(deepest):F1}°");
        Check(rested, "after the head bob the rig isn't at rest");

        // Waddle: the torso rolls both ways; each leg lifts forward while the other stands.
        float rollLeft = 0f, rollRight = 0f;
        bool leftAlone = false, rightAlone = false;
        rested = true;
        PlayAct(MobAct.Waddle, 2f, float.MaxValue, 2f + MobRig.ActBlendSeconds + 0.1f, (float t, in RigState calm, in RigState acting, ReadOnlySpan<Transform3D> c, ReadOnlySpan<Transform3D> a) =>
        {
            Vector3 up = a[(int)RigBone.Torso].Basis * Vector3.Up;
            rollLeft = Mathf.Max(rollLeft, Mathf.Atan2(up.X, up.Y));
            rollRight = Mathf.Max(rollRight, -Mathf.Atan2(up.X, up.Y));
            float LiftOf(ReadOnlySpan<Transform3D> bones, RigBone leg)
            {
                Vector3 along = bones[(int)leg].Basis * Vector3.Down;
                return Mathf.Atan2(along.Z, -along.Y); // + forward
            }
            float left = LiftOf(a, RigBone.LegL) - LiftOf(c, RigBone.LegL), right = LiftOf(a, RigBone.LegR) - LiftOf(c, RigBone.LegR);
            leftAlone |= left > Mathf.DegToRad(8f) && right < Mathf.DegToRad(2f);
            rightAlone |= right > Mathf.DegToRad(8f) && left < Mathf.DegToRad(2f);
            if (t > 2f + MobRig.ActBlendSeconds + 2f * ActDt)
                for (int b = 0; b < MobRig.BoneCount; b++)
                    rested &= a[b] == c[b];
        });
        Check(rollLeft > Mathf.DegToRad(4f) && rollRight > Mathf.DegToRad(4f), $"the waddle rolled {Mathf.RadToDeg(rollLeft):F1}° one way and {Mathf.RadToDeg(rollRight):F1}° the other");
        Check(leftAlone && rightAlone, $"the legs didn't step in turn (left alone {leftAlone}, right alone {rightAlone})");
        Check(rested, "after the waddle the rig isn't at rest");
    }

    [Test("Skeleton acts: picking, playing and cutting acts allocate nothing")]
    private static void SkeletonActsAllocateNothing()
    {
        (MobStore store, MobKindSettings[] kinds) = Actors(9, Audience);
        MobKindSettings skeleton = kinds[(int)MobKind.Skeleton];
        Vector3[] pivots = MobMesh.LoadRig(MobKind.Skeleton).Pivots;
        Span<Transform3D> bones = stackalloc Transform3D[MobRig.BoneCount];
        MobSenses standing = FacingX(StandingStill), stepping = FacingX(SteppingSideways);
        for (int step = 0; step < 10; step++)
            MobBrain.Decide(store, kinds, standing, ActDt);
        int acted = 0;
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int step = 0; step < 1200; step++)
        {
            MobBrain.Decide(store, kinds, step % 400 < 350 ? standing : stepping, ActDt);
            for (int i = 0; i < store.Count; i++)
            {
                var drive = new RigDrive(store.Velocity[i], store.Heading[i], store.Lift[i], store.Anticipation[i], 0f, 0f,
                    store.Act[i], MobActs.TimeIn(store, i), store.ActLength[i]);
                MobRig.Animate(ref store.Rig[i], drive, skeleton, ActDt);
                MobRig.Pose(store.Rig[i], store.Anticipation[i], skeleton, pivots, bones);
                if (store.Act[i] != MobAct.None)
                    acted++;
            }
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Check(allocated == 0, $"1200 steps with acts allocated {allocated} bytes");
        Check(acted > 0, "nobody acted in the allocation test");
    }
}
