using System;
using Godot;

namespace Meadow.Tests;

// Tests of the celebration after a goal (scripts/SoccerCelebration.cs, the rig's jumping jacks and hung head in
// scripts/MobRig.cs; docs/tasks-2026-11-08.md, task 2). Marked [Test], run by TestRunner (`--test-filter=celebration`).
public partial class TestRunner
{
    [Test("Soccer celebration: a plan's delay, pose and linger lie in their ranges, jumping jacks for the scorers and a hung head for the others, the same for the same stream, varying between streams")]
    private static void SoccerCelebrationPlan()
    {
        float earliest = float.MaxValue, latest = 0f;
        for (uint seed = 0; seed < 500; seed++)
        {
            uint rng = seed * 7919u + 1u, again = rng;
            bool scored = seed % 2 == 0;
            Celebration plan = SoccerCelebration.Plan(ref rng, scored);
            Check(plan.Kind == (scored ? CelebrationKind.Jacks : CelebrationKind.HangHead), $"{(scored ? "scorer" : "conceder")} plans {plan.Kind}");
            Check(plan.Start >= 0f && plan.Start < SoccerCelebration.MaxDelay, $"delay {plan.Start}");
            float pose = plan.End - plan.Start, linger = plan.Back - plan.End;
            Check(pose >= SoccerCelebration.MinPose && pose < SoccerCelebration.MaxPose + 1e-5f, $"pose {pose} s");
            Check(linger >= 0f && linger < SoccerCelebration.MaxLinger + 1e-5f, $"linger {linger} s");
            Check(plan.Back <= SoccerCelebration.LatestBack, $"back at {plan.Back} s, after {SoccerCelebration.LatestBack}");
            Check(SoccerCelebration.Plan(ref again, scored) == plan && again == rng, "the same stream planned otherwise");
            earliest = MathF.Min(earliest, plan.Start);
            latest = MathF.Max(latest, plan.Start);
        }
        Check(latest - earliest > 0.8f * SoccerCelebration.MaxDelay, $"the delays only span {earliest:F2} … {latest:F2} s");
    }

    [Test("Soccer celebration: the pose eases in from the start and out from the end, the player stands until it walks back, and a cut walks it back at once with the pose gone within the blend")]
    private static void SoccerCelebrationTiming()
    {
        var plan = new Celebration(CelebrationKind.Jacks, 0.4f, 1.9f, 2.5f);
        Check(SoccerCelebration.Weight(plan, 0.3f) == 0f && SoccerCelebration.Holds(plan, 0.3f), "before its delay: not standing still, or posing");
        Check(MathF.Abs(SoccerCelebration.Weight(plan, 1f) - 1f) < 1e-6f, "mid-pose not fully posed");
        float fading = SoccerCelebration.Weight(plan, 1.9f + SoccerCelebration.BlendOut * 0.5f);
        Check(fading > 0.2f && fading < 0.8f, $"half way out the pose shows {fading}");
        Check(SoccerCelebration.Weight(plan, 1.9f + SoccerCelebration.BlendOut) == 0f, "the pose outlasts its blend");
        Check(SoccerCelebration.Holds(plan, 2.49f) && !SoccerCelebration.Holds(plan, 2.5f), "not walking back at Back");
        Check(SoccerCelebration.Weight(default, 1f) == 0f && !SoccerCelebration.Holds(default, 1f), "no plan poses or stands");
        Check(SoccerCelebration.Weight(plan, float.PositiveInfinity) == 0f && !SoccerCelebration.Holds(plan, float.PositiveInfinity), "no goal this match, yet a pose");
        // Cut anywhere: back to play at once, the pose never grows, and it is gone within the blend.
        for (float t = 0f; t < 3f; t += 0.05f)
        {
            Celebration cut = SoccerCelebration.Cut(plan, t);
            Check(!SoccerCelebration.Holds(cut, t), $"cut at {t:F2} s it still stands");
            Check(SoccerCelebration.Weight(cut, t) <= SoccerCelebration.Weight(plan, t) + 1e-6f, $"cut at {t:F2} s the pose grew");
            Check(SoccerCelebration.Weight(cut, t + SoccerCelebration.BlendOut) == 0f, $"cut at {t:F2} s the pose outlasts the blend");
            Check(SoccerCelebration.Cut(cut, t + 0.5f) == cut, "a second cut later changed the plan");
        }
    }

    [Test("Soccer celebration: a goal plans the scoring team's jumping jacks and the other team's hung heads from each player's own stream, not the human's figure; a new match forgets them")]
    private static void SoccerCelebrationStart()
    {
        MobStore store = SoccerTeamsStore(), twin = SoccerTeamsStore();
        int human = SoccerHuman.Select(store, 1);
        SoccerHuman.Select(twin, 1);
        uint[] before = (uint[])store.Rng.Clone();
        SoccerCelebration.Start(store, 0);
        SoccerCelebration.Start(twin, 0);
        Check(store.Soccer.SinceGoal == 0f, "the goal's clock didn't start");
        int jacks = 0, hung = 0;
        for (int i = 0; i < store.Count; i++)
        {
            Celebration plan = store.Celebration[i];
            Check(plan == twin.Celebration[i], $"mob {i}: the same store planned otherwise");
            int team = SoccerTeams.TeamOf(store.Kind[i]);
            if (i == human || team < 0)
            {
                Check(plan.Kind == CelebrationKind.None && store.Rng[i] == before[i], $"{(i == human ? "the human's figure" : store.Kind[i].ToString())} celebrates");
                continue;
            }
            Check(plan.Kind == (team == 0 ? CelebrationKind.Jacks : CelebrationKind.HangHead), $"team {team} plays {plan.Kind}");
            Check(store.Rng[i] != before[i], $"mob {i} planned without its own stream");
            if (plan.Kind == CelebrationKind.Jacks) jacks++; else hung++;
        }
        Check(jacks == 11 && hung == 10, $"{jacks} jumping jacks (11: ten and the goalie) and {hung} hung heads (10: the human is one of them)");
        store.Soccer.Reset();
        Check(!SoccerCelebration.Holds(store, 0) && SoccerCelebration.Pose(store, 0) == default, "a new match keeps the last goal's celebration");
    }

    // Who still stands for its celebration, and whether any pose still shows.
    private static (int Standing, bool Posing) SoccerCelebrating(MobStore store)
    {
        int standing = 0;
        bool posing = false;
        for (int i = 0; i < store.Count; i++)
        {
            if (SoccerCelebration.Holds(store, i)) standing++;
            (float jacks, _, float gloom) = SoccerCelebration.Pose(store, i);
            posing |= jacks > 0f || gloom > 0f;
        }
        return (standing, posing);
    }

    [Test("Soccer celebration: after a goal the players stand still celebrating, then walk to their kick-off spots; the ghost setting the ball down early walks everyone off at once, the poses gone within the blend")]
    private static void SoccerCelebrationKickOff()
    {
        MobKindSettings[] kinds = MobKindSettings.Defaults();
        foreach (float dropAt in new[] { 0.9f, float.PositiveInfinity })
        {
            MobStore store = SoccerTeamsStore();
            store.Soccer.Phase = SoccerPhase.Play;
            var ball = new KickablePumpkin(1, SoccerField.At(0.8f, 0.6f) - SoccerOffset, PumpkinState.Resting);
            SoccerRun(store, kinds, SoccerSenses(ball), 1f);
            store.Soccer.BallId = 1;
            store.Soccer.Scored(0);
            SoccerCelebration.Start(store, 1);
            for (int i = 0; i < store.Count; i++)
                if (store.Role[i] >= 0)
                    store.Position[i] += SoccerField.Along * 4f; // off their spots: everyone has to walk back
            // The scored ball, glowing (in flight): it doesn't count for the kick-off, so only the drop makes it ready.
            MobSenses carried = SoccerSenses(ball with { State = PumpkinState.Flying, LastHitter = 5 });
            Vector2[] stood = (Vector2[])store.Position.Clone();
            SoccerRun(store, kinds, carried, 0.5f);
            int still = 0;
            for (int i = 0; i < store.Count; i++)
                if (SoccerCelebration.Holds(store, i))
                {
                    still++;
                    Check(store.Position[i].DistanceTo(stood[i]) < 1e-4f, $"mob {i} walked {store.Position[i].DistanceTo(stood[i]):F2} m while celebrating");
                }
            Check(still == 22, $"{still} players stand celebrating half a second after the goal, not all 22");
            if (float.IsFinite(dropAt))
            {
                SoccerRun(store, kinds, carried, dropAt - 0.5f);
                store.Soccer.BallDropped(); // the kick-off can be taken
                SoccerRun(store, kinds, carried, 1f / 60f);
                Check(SoccerCelebrating(store).Standing == 0, $"{SoccerCelebrating(store).Standing} players still stand celebrating once the kick-off can be taken");
                SoccerRun(store, kinds, carried, SoccerCelebration.BlendOut);
                Check(!SoccerCelebrating(store).Posing, "a pose still shows a blend after the kick-off could be taken");
                continue;
            }
            SoccerRun(store, kinds, carried, 1.5f);
            Check(SoccerCelebrating(store).Posing, "nobody celebrates 2 s after the goal");
            SoccerRun(store, kinds, carried, SoccerCelebration.LatestBack - 2f);
            (int standing, bool posing) = SoccerCelebrating(store);
            Check(standing == 0 && !posing, $"{standing} players still stand, posing {posing}, {SoccerCelebration.LatestBack} s after the goal");
            Check(!store.Soccer.KickOffReady && store.Soccer.Phase == SoccerPhase.KickOff, "the kick-off was taken with the ball still carried");
            // Then off to the kick-off spots: everyone not there yet gets nearer.
            var away = new float[store.Count];
            for (int i = 0; i < store.Count; i++)
                away[i] = (store.Position[i] + SoccerOffset).DistanceTo(store.Spot[i]);
            SoccerRun(store, kinds, carried, 1f);
            int off = 0, nearer = 0;
            for (int i = 0; i < store.Count; i++)
                if (store.Role[i] >= 0 && away[i] > 2.5f)
                {
                    off++;
                    if ((store.Position[i] + SoccerOffset).DistanceTo(store.Spot[i]) < away[i] - 0.3f)
                        nearer++;
                }
            Check(off >= 5 && nearer == off, $"{nearer} of the {off} field players off their kick-off spots walk there after celebrating");
        }
    }

    [Test("Rig: a jumping jack opens and closes twice a second, hopping out and in, the arms up over the head and the legs apart when open; a hung head pitches down")]
    private static void RigJacksAndHungHead()
    {
        (float open, float hop) = MobRig.JackCycle(0f);
        Check(open == 0f && hop == 0f, $"a jack starts at {open}, {hop}");
        float half = 0.5f / MobRig.JackHz;
        (open, hop) = MobRig.JackCycle(half);
        Check(MathF.Abs(open - 1f) < 1e-5f && hop < 1e-5f, $"half a jack in: open {open}, hop {hop}, expected landed apart");
        (open, hop) = MobRig.JackCycle(half / 2f);
        Check(MathF.Abs(open - 0.5f) < 1e-5f && MathF.Abs(hop - 1f) < 1e-5f, $"a quarter jack in: open {open}, hop {hop}, expected half open at the top");
        (open, hop) = MobRig.JackCycle(1f / MobRig.JackHz);
        Check(open < 1e-5f && hop < 1e-4f, $"a whole jack in: open {open}, hop {hop}, expected back together on the ground");

        MobKindSettings skeleton = MobKindSettings.Defaults()[(int)MobKind.Skeleton];
        Vector3[] pivots = MobMesh.LoadRig(MobKind.Skeleton).Pivots;
        Span<Transform3D> rest = stackalloc Transform3D[MobRig.BoneCount], bones = stackalloc Transform3D[MobRig.BoneCount];
        MobRig.Pose(default, 0f, skeleton, pivots, rest);
        var state = default(RigState);
        MobRig.Animate(ref state, new RigDrive(default, 0f, 0f, 0f, Jacks: 1f, JackTime: half), skeleton, RigDt);
        MobRig.Pose(state, 0f, skeleton, pivots, bones);
        foreach ((RigBone arm, float side) in new[] { (RigBone.ArmL, 1f), (RigBone.ArmR, -1f) })
        {
            Vector3 shoulder = pivots[(int)arm], hand = bones[(int)arm] * (shoulder + new Vector3(side * 0.6f, 0f, 0f));
            Check(hand.Y > shoulder.Y + 0.4f && side * (hand.X - shoulder.X) > 0.2f, $"{arm}'s hand at {hand}, expected up and out to its side of {shoulder}");
        }
        foreach ((RigBone leg, float side) in new[] { (RigBone.LegL, 1f), (RigBone.LegR, -1f) })
        {
            Vector3 sole = pivots[(int)leg] with { Y = 0f };
            float apart = side * ((bones[(int)leg] * sole).X - (rest[(int)leg] * sole).X);
            Check(apart > 0.1f, $"{leg}'s foot moved {apart:F2} m out to its side, expected more than 0.1 m");
        }
        // In the air a quarter jack in: the body hops.
        MobRig.Animate(ref state, new RigDrive(default, 0f, 0f, 0f, Jacks: 1f, JackTime: half / 2f), skeleton, RigDt);
        MobRig.Pose(state, 0f, skeleton, pivots, bones);
        float lift = (bones[(int)RigBone.Torso] * pivots[(int)RigBone.Torso]).Y - pivots[(int)RigBone.Torso].Y;
        Check(MathF.Abs(lift - MobRig.JackHopMetres) < 0.01f, $"the hop lifts the torso {lift:F3} m, not {MobRig.JackHopMetres}");

        // The hung head: the face (+Z) turns down, the look given up.
        var gloomy = default(RigState);
        MobRig.Animate(ref gloomy, new RigDrive(default, 0f, 0f, 0f, Look: new Vector2(0.5f, 0.3f), Gloom: 1f), skeleton, 1f);
        MobRig.Pose(gloomy, 0f, skeleton, pivots, bones);
        Vector3 face = bones[(int)RigBone.Head].Basis * Vector3.Back;
        Check(face.Y < -MathF.Sin(Mathf.DegToRad(MobRig.HangHeadDegrees)) + 0.05f && MathF.Abs(face.X) < 0.05f, $"the hung head faces {face}");
        // A stopped world keeps the pose as it was.
        var frozen = default(RigState);
        MobRig.Animate(ref frozen, new RigDrive(default, 0f, 0f, 0f, Jacks: 1f, Gloom: 1f), skeleton, 0f);
        Check(frozen.Jacks == 0f && frozen.Gloom == 0f, "a stopped world moved the celebration");
    }
}
