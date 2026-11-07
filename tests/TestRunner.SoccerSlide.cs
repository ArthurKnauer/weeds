using System;
using System.Collections.Generic;
using Godot;

namespace Meadow.Tests;

public partial class TestRunner
{
    private static MobStore SlidePair()
    {
        var store = new MobStore(4, 19);
        store.Add(Vector2.Zero, 0f, MobKind.Skeleton);
        store.Add(new Vector2(0f, 3.5f), Mathf.Pi, MobKind.Zombie);
        store.Role[0] = store.Role[1] = 5;
        store.Action[0] = store.Action[1] = MobAction.Play;
        store.Soccer.Phase = SoccerPhase.Play;
        store.Soccer.Chaser[0] = store.Id[0];
        store.Soccer.Dribbler = store.Id[1];
        return store;
    }

    [Test("Slide: swept hit catches a fast crossing, including moving targets, but misses wide targets")]
    private static void SlideSweptHits()
    {
        Check(SoccerSlide.SweptHit(Vector2.Zero, new(0f, 6f), new(0f, 3f), new(0f, 3f), 0.5f), "tunnelled through a body");
        Check(SoccerSlide.SweptHit(Vector2.Zero, new(0f, 4f), new(-2f, 2f), new(2f, 2f), 0.5f), "moving crossing missed");
        Check(!SoccerSlide.SweptHit(Vector2.Zero, new(0f, 6f), new(1f, 3f), new(1f, 3f), 0.5f), "wide target hit");
        Check(SoccerSlide.SweptHit(Vector2.Zero, Vector2.Zero, Vector2.Zero, Vector2.Zero, 0.5f), "initial overlap missed");
    }

    [Test("Slide: fixed burst direction, linear slowdown over 0.6 s, then a stationary recovery that other jobs cannot interrupt")]
    private static void SlideBurstAndRecovery()
    {
        MobStore store = SlidePair();
        SoccerSettings s = store.Soccer.Settings;
        Check(SoccerSlide.Begin(store, 0, Vector2.Down), "slide rejected");
        float distance = 0f, lastStep = float.PositiveInfinity;
        for (int n = 0; n < 36; n++)
        {
            Check(SoccerSlide.Move(store, 0, 1f / 60f), "slide ended before recovery");
            float step = store.Desired[0].Length();
            Check(step <= lastStep + 1e-5f && MathF.Abs(store.Desired[0].X) < 1e-6f, "slide accelerated or turned");
            distance += step;
            lastStep = step;
        }
        Check(MathF.Abs(distance - 0.5f * s.SlideSpeed * s.SlideSeconds) < 1e-3f, $"slide travelled {distance}");
        SoccerSlide.Move(store, 0, 0.1f);
        Check(store.Desired[0] == Vector2.Zero && !MobBrain.Overridable(store, 0), "recovery moved or allowed a new job");
        while (SoccerSlide.Move(store, 0, 1f / 60f)) { }
        Check(store.Left[0] >= s.SlideSeconds + s.SlideGetUpSeconds - 1e-4f, "recovery too short");
    }

    [Test("Slide: a low ball is knocked once along the slide with bounded spread; high balls and recovery cannot be hit")]
    private static void SlideBallContact()
    {
        var store = SlidePair();
        SoccerSlide.Begin(store, 0, Vector2.Down);
        store.Left[0] = 0.2f;
        Vector2[] before = [Vector2.Zero, store.Position[1]];
        store.Position[0] = new(0f, 2f);
        store.Position[1] = before[1] = new(100f, 100f);
        var ball = new KickablePumpkin(7, new(0f, 1.5f), PumpkinState.Loose);
        var senses = new MobSenses { Balls = [ball], BallCount = 1 };
        var events = new List<MobEvent>();
        SoccerSlide.Hits(store, MobKindSettings.Defaults(), senses, before, 0.2f, events);
        Check(events.Count == 1 && events[0].What == MobEventKind.TackledBall && events[0].Pumpkin == 7, "no ball hit");
        Vector2 velocity = events[0].Velocity;
        Check(velocity.Y > 0f && MathF.Abs(Vector2.Down.AngleTo(velocity)) <= Mathf.DegToRad(store.Soccer.Settings.SlideSpreadDegrees) + 1e-4f, "wrong knock direction");
        SoccerSlide.Hits(store, MobKindSettings.Defaults(), senses, before, 0.2f, events);
        Check(events.Count == 1, "same slide hit the ball twice");
        store.SlideBall[0] = int.MinValue;
        SoccerSlide.Hits(store, MobKindSettings.Defaults(), senses with { Balls = [ball with { Height = 2f }] }, before, 0.2f, events);
        Check(events.Count == 1, "high ball hit");
        store.Left[0] = 0.9f;
        SoccerSlide.Hits(store, MobKindSettings.Defaults(), senses, before, 0.2f, events);
        Check(events.Count == 1, "getting up hit the ball");
    }

    [Test("Slide: body hits stun once, cancel a charge, and give recovery immunity against tackle and ball stun chains")]
    private static void SlideBodyStunProtection()
    {
        var store = SlidePair();
        var kinds = MobKindSettings.Defaults();
        store.Position[1] = new(0f, 1.5f);
        store.Charge[1] = 0.7f;
        store.KickKind[1] = SoccerKickKind.Low;
        SoccerSlide.Begin(store, 0, Vector2.Down);
        store.Left[0] = 0.2f;
        Vector2[] before = [Vector2.Zero, store.Position[1]];
        store.Position[0] = new(0f, 2f);
        var events = new List<MobEvent>();
        SoccerSlide.Hits(store, kinds, default, before, 0.2f, events);
        Check(store.Action[1] == MobAction.Stunned && store.KickKind[1] == SoccerKickKind.None, "body not stunned or charge not cancelled");
        float left = store.Left[1];
        SoccerSlide.Hits(store, kinds, default, before, 0.2f, events);
        Check(store.Left[1] == left && events.Count == 1, "tackle restarted the stun");
        Check(!MobBrain.StunFrom(store, 1, kinds[1], Vector2.Zero, Vector2.Down * 15f), "ball restarted tackle stun");
        store.Action[1] = MobAction.Play;
        store.Lift[1] = 0f; store.Flight[1] = Vector3.Zero;
        Check(!MobBrain.StunFrom(store, 1, kinds[1], Vector2.Zero, Vector2.Down), "no immunity after getting up");
        store.SlideImmune[1] = 0f;
        Check(MobBrain.StunFrom(store, 1, kinds[1], Vector2.Zero, Vector2.Down), "never vulnerable again");
    }

    [Test("Slide: NPCs choose only an opposing dribbler 3 to 4 m ahead, by probability and cooldown; no slides at kick-off")]
    private static void SlideNpcChoiceAndCooldown()
    {
        var store = SlidePair();
        var s = store.Soccer.Settings;
        s.SlideChance = 1f;
        var senses = new MobSenses { Balls = [new KickablePumpkin(7, new(0f, 2.5f), PumpkinState.Loose)], BallCount = 1 };
        SoccerSlide.Choose(store, senses);
        Check(store.Action[0] == MobAction.Slide && store.SlideCooldown[0] > 0f, "NPC did not slide");
        store.Action[0] = MobAction.Play;
        Check(!SoccerSlide.Begin(store, 0, Vector2.Down), "cooldown bypassed");
        store.SlideCooldown[0] = 0f;
        store.Heading[0] = Mathf.Pi;
        SoccerSlide.Choose(store, senses);
        Check(store.Action[0] != MobAction.Slide, "slid backwards");
        store.Heading[0] = 0f;
        store.Soccer.Phase = SoccerPhase.KickOff;
        SoccerSlide.Choose(store, senses);
        Check(store.Action[0] != MobAction.Slide, "slid at kick-off");
        store.Soccer.Phase = SoccerPhase.Play;
        s.SlideChance = 0f;
        SoccerSlide.Choose(store, senses);
        Check(store.Action[0] != MobAction.Slide, "ignored zero probability");
        s.SlideChance = 1f;
        foreach (float distance in new[] { 2f, 5f })
        {
            store.Position[1] = new(0f, distance);
            SoccerSlide.Choose(store, senses);
            Check(store.Action[0] != MobAction.Slide, $"slid at a dribbler {distance} m away");
        }
        store.Position[1] = new(0f, 3.5f);
        store.Kind[1] = MobKind.Skeleton;
        SoccerSlide.Choose(store, senses);
        Check(store.Action[0] != MobAction.Slide, "chose to tackle a teammate");
    }

    [Test("Slide: the NPC choice never slides the human's figure, as its team's chaser or presser")]
    private static void SlideNpcChoiceSkipsHuman()
    {
        foreach (bool presser in new[] { false, true })
        {
            var store = SlidePair();
            store.Soccer.Settings.SlideChance = 1f;
            store.Soccer.HumanId = store.Id[0];
            if (presser)
            {
                store.Soccer.Chaser[0] = PumpkinKicks.NoHitter;
                store.Soccer.Presser[0] = store.Id[0];
            }
            var senses = new MobSenses { Balls = [new KickablePumpkin(7, new(0f, 2.5f), PumpkinState.Loose)], BallCount = 1 };
            SoccerSlide.Choose(store, senses);
            Check(store.Action[0] != MobAction.Slide && store.SlideCooldown[0] == 0f,
                $"the human's figure slid without input as its team's {(presser ? "presser" : "chaser")}");
        }
    }

    [Test("Slide: in the running game the human's figure, idle with an opposing dribbler 3.5 m ahead, never slides, jumps or kicks")]
    private static void SlideHumanOnlyOnInput()
    {
        MobStore store = SoccerTeamsStore();
        MobKindSettings[] kinds = MobKindSettings.Defaults();
        SoccerMatch match = store.Soccer;
        match.Settings.SlideChance = 1f;
        int h = SoccerHuman.Select(store, 0);
        int o = -1;
        for (int i = 0; i < store.Count && o < 0; i++)
            if (store.Role[i] >= 0 && store.Goal[i] < 0 && SoccerTeams.TeamOf(store.Kind[i]) == 1)
                o = i;
        Check(h >= 0 && o >= 0, "no human or opponent");
        match.Phase = SoccerPhase.Play;
        store.Heading[h] = 0f;
        match.HumanInput = new(Vector2.Zero, 0f, 3f, false, false);
        Vector2 ahead = MobBrain.Forward(0f);
        bool chased = false, slid = false, jumped = false, kicked = false;
        const float dt = 1f / 60f;
        for (int n = 0; n < 180; n++)
        {
            // The opponent dribbles at the human, the ball at its feet, held in place each step.
            store.Position[o] = store.Position[h] + ahead * 3.5f;
            store.Heading[o] = MobBrain.HeadingTo(-ahead, store.Heading[o]);
            var ball = new KickablePumpkin(7, store.Position[o] - ahead * 0.8f, PumpkinState.Loose) { LastHitter = store.Id[o] };
            store.Action[o] = MobAction.Dribble;
            match.Dribbler = match.DribbleHitter = store.Id[o];
            match.DribbleBall = ball.Id;
            MobBrain.Decide(store, kinds, SoccerSenses(ball), dt);
            for (int i = 0; i < store.Count; i++)
                if (i != o)
                {
                    store.Velocity[i] = store.Desired[i] / dt;
                    store.Position[i] += store.Desired[i];
                }
            chased |= match.Chaser[0] == store.Id[h] || match.Presser[0] == store.Id[h];
            slid |= store.Action[h] == MobAction.Slide;
            jumped |= SoccerHeader.Jumping(store, h);
            kicked |= store.KickKind[h] != SoccerKickKind.None || MobBrain.Swinging(store, h);
        }
        Check(chased, "the human never was its team's chaser or presser: the test misses the NPC slide choice");
        Check(!slid, "the human's figure slid without input");
        Check(!jumped, "the human's figure jumped without input");
        Check(!kicked, "the human's figure planned or swung a kick without input");
    }

    [Test("Slide: cooldown and immunity follow a player when the mob store compacts; time stop freezes them")]
    private static void SlideStoreAndTimers()
    {
        var store = SlidePair();
        store.SlideCooldown[1] = 3f; store.SlideImmune[1] = 0.8f; store.SlideBall[1] = 9;
        store.RemoveAt(0);
        Check(store.SlideCooldown[0] == 3f && store.SlideImmune[0] == 0.8f && store.SlideBall[0] == 9, "state lost on compaction");
        MobBrain.Decide(store, MobKindSettings.Defaults(), default, 0f);
        Check(store.SlideCooldown[0] == 3f && store.SlideImmune[0] == 0.8f, "time stop advanced timers");
        MobBrain.Decide(store, MobKindSettings.Defaults(), default, 0.1f);
        Check(MathF.Abs(store.SlideCooldown[0] - 2.9f) < 1e-4f && MathF.Abs(store.SlideImmune[0] - 0.7f) < 1e-4f, "timers not advanced");
    }

    [Test("Slide motion: only actual travel hits the ball; a blocking wall prevents the distant contact")]
    private static void SlideResolvedMotion()
    {
        foreach (bool blocked in new[] { false, true })
        {
            var store = SlidePair();
            store.Position[1] = new(100f, 100f);
            SoccerSlide.Begin(store, 0, Vector2.Right);
            var motion = OpenMotion(blocked ? new WallObstacles { WallX = 0.8f } : null);
            var events = new List<MobEvent>();
            var senses = FarPlayer with { Balls = [new KickablePumpkin(7, new(2.8f, 0f), PumpkinState.Loose)], BallCount = 1 };
            motion.Step(store, MobKindSettings.Defaults(), senses, 0.2f, events);
            int contacts = events.FindAll(e => e.What == MobEventKind.TackledBall).Count; // not the slide's sound (Slid)
            Check(contacts == (blocked ? 0 : 1), $"blocked={blocked}: {contacts} contacts");
        }
    }

    [Test("Slide: airborne bodies, mummies and goalies are spared; immunity lasts through a stun and expires after recovery")]
    private static void SlideProtectedBodies()
    {
        var kinds = MobKindSettings.Defaults();
        foreach (int variant in new[] { 0, 1, 2 })
        {
            var store = SlidePair();
            store.Position[1] = new(0f, 1.5f);
            if (variant == 0) store.Lift[1] = 2f;
            if (variant == 1) store.Kind[1] = MobKind.Mummy;
            if (variant == 2) MobGoalie.Appoint(store, 1, 1);
            SoccerSlide.Begin(store, 0, Vector2.Down);
            store.Left[0] = 0.2f;
            Vector2[] before = [Vector2.Zero, store.Position[1]];
            store.Position[0] = new(0f, 2f);
            SoccerSlide.Hits(store, kinds, default, before, 0.2f, null);
            Check(store.Action[1] != MobAction.Stunned, $"protected body {variant} stunned");
        }
        var victim = new MobStore(1, 8);
        victim.Add(Vector2.Zero, 0f);
        MobBrain.StunFrom(victim, 0, kinds[0], Vector2.Left, Vector2.Right);
        float immunity = victim.SlideImmune[0];
        for (int n = 0; n < 121; n++)
            MobBrain.Decide(victim, kinds, FarPlayer, 1f / 60f);
        Check(victim.Action[0] != MobAction.Stunned && victim.SlideImmune[0] >= immunity - 0.05f, "immunity expired while stunned");
        for (int n = 0; n < 60; n++)
            MobBrain.Decide(victim, kinds, FarPlayer, 1f / 60f);
        Check(victim.SlideImmune[0] == 0f && MobBrain.StunFrom(victim, 0, kinds[0], Vector2.Left, Vector2.Right), "immunity never expired");
    }

    [Test("Slide: no wall at the pitch boundary, chaser or not: the whole burst is wanted")]
    private static void SlidePitchBoundary()
    {
        foreach (bool chaser in new[] { false, true })
        {
            var store = SlidePair();
            store.Position[0] = SoccerField.At(0.5f, 0.999f) - SoccerOffset;
            store.Soccer.Chaser[0] = chaser ? store.Id[0] : PumpkinKicks.NoHitter;
            SoccerSlide.Begin(store, 0, SoccerField.Across);
            SoccerSlide.Move(store, 0, 0.2f);
            bool inside = SoccerField.Contains(store.Position[0] + store.Desired[0] + SoccerOffset, -1e-3f);
            Check(!inside && store.Desired[0].Length() > 1f, $"chaser={chaser}: the slide was cut at the line (inside={inside}, {store.Desired[0].Length():F2} m)");
        }
    }

    [Test("Slide rig: the torso lies back and the right leg extends ahead, gait suppressed, then it stands up")]
    private static void SlidePose()
    {
        var kind = MobKindSettings.Defaults()[0];
        RigState rig = default;
        MobRig.Animate(ref rig, new RigDrive(Vector2.Down * 10f, 0f, 0f, 0f, Slide: 1f), kind, 1f / 60f);
        Span<Transform3D> bones = stackalloc Transform3D[6];
        MobRig.Pose(rig, 0f, kind, new Vector3[6], bones);
        Check((bones[0].Basis * Vector3.Up).Z < -0.7f, "torso not lying back");
        Check((bones[(int)RigBone.LegR].Basis * Vector3.Down).Z > 0.9f, "right leg not extended");
        Check(bones[0].Origin.Y < -0.2f, "hips not lowered");
        var store = SlidePair();
        SoccerSlide.Begin(store, 0, Vector2.Down);
        store.Left[0] = store.Soccer.Settings.SlideSeconds + store.Soccer.Settings.SlideGetUpSeconds;
        Check(SoccerSlide.Pose(store, 0) == 0f, "pose did not stand up at the end");
    }
}
