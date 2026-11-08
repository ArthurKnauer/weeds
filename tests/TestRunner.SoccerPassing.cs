using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

namespace Meadow.Tests;

public partial class TestRunner
{
    [Test("Passing assist: a safe mate in front outranks one behind nearer goal; a marked forward yields to the safe fallback")]
    private static void PassingAssistForward()
    {
        var settings = ExactSoccer();
        var field = new PlayingField(Vector2.Zero, 0.5f, 105f, 68f);
        Vector2 forward = -MobGoalie.GoalOf(field, 0).Inward, side = new(-forward.Y, forward.X);
        var situation = new SoccerSituation { Field = field, Attacks = 0, Facing = -forward, Ball = Vector2.Zero,
            Mates = new[] { new SoccerPlayer(-forward * 12f + side * 8f, Vector2.Zero, 7f, 1f),
                new SoccerPlayer(forward * 22f, Vector2.Zero, 7f, 1f) }, RollDeceleration = 1.2f, Gravity = 9.8f };
        int[] ids = [11, 22];
        Check(SoccerAssist.Pass(situation, settings, ids, 22, out _, out int receiver) && receiver == 11,
            "goal progress or preview stickiness outranked a safe mate in front of the player");
        var marked = situation with { Opponents = new[] { new SoccerPlayer(situation.Mates[0].At, Vector2.Zero, 0.1f, 1.2f) } };
        Check(SoccerAssist.Pass(marked, settings, ids, 11, out _, out receiver) && receiver == 22, "passed to a marked forward instead of the safe mate");
    }

    [Test("Passing assist: a moving dribbler's new direction chooses a nearby forward mate before its avatar turns")]
    private static void PassingAssistPlayerFacing()
    {
        foreach (Vector2 facing in new[] { SoccerField.Along, -SoccerField.Along, SoccerField.Across, -SoccerField.Across })
        {
            (MobStore store, int human, KickablePumpkin ball) = SoccerTapStore(-facing);
            int front = SoccerPlaceMate(store, human, SoccerField.Centre + facing * 3.5f);
            int back = SoccerPlaceMate(store, human, SoccerField.Centre - facing * 12f);
            store.Soccer.Dribbler = store.Id[human];
            store.Soccer.DribbleBall = ball.Id;
            store.Soccer.HumanPassReceiver = back;
            store.Velocity[human] = -facing * 8f; // momentum and pose still point the previous way
            store.Soccer.HumanInput = new(facing, MobBrain.HeadingTo(facing, 0f), 3f, false, false, PassPressed: true, Assisted: true);
            var events = new List<MobEvent>();
            SoccerHuman.Step(store, human, SoccerSenses(ball), 1f / 60f, events);
            Check(MobBrain.Forward(store.Heading[human]).Dot(facing) < 0f, "test avatar already finished its turn");
            Check(events.Count == 1 && events[0].Target == front && events[0].LoftDegrees == 0f
                && events[0].Kick == SoccerKickKind.Low && events[0].Speed >= SoccerPassing.ArriveSpeed,
                "turn lag, the six-metre NPC minimum or preview stickiness sent J behind the requested run");
        }
    }

    [Test("Passing assist: an idle dribbler uses the intended view, and a forward mate is measured from the player's feet")]
    private static void PassingAssistIdleFacing()
    {
        Vector2 facing = SoccerField.Across;
        (MobStore store, int human, KickablePumpkin original) = SoccerTapStore(-facing);
        Vector2 side = SoccerField.Along;
        int front = SoccerPlaceMate(store, human, SoccerField.Centre + facing + side * 3f);
        SoccerPlaceMate(store, human, SoccerField.Centre - facing * 12f);
        var ball = original with { Position = store.Position[human] + facing * 2.8f };
        store.Soccer.Dribbler = store.Id[human];
        store.Soccer.HumanInput = new(Vector2.Zero, MobBrain.HeadingTo(facing, 0f), 3f, false, false, Assisted: true);
        SoccerAssist.Preview(store, human, SoccerSenses(ball), ball);
        Check(store.Soccer.HumanPassReceiver == front, "lagging pose or the ball's offset reclassified the visible forward mate as behind");
    }

    [Test("Passing assist: blocked ground lanes decline the pass rather than producing a slow lob")]
    private static void PassingAssistArc()
    {
        var settings = ExactSoccer();
        var field = new PlayingField(Vector2.Zero, 0f, 105f, 68f);
        Vector2 forward = field.Along;
        var situation = new SoccerSituation { Field = field, Attacks = 0, Ball = Vector2.Zero, Facing = forward,
            Mates = new[] { new SoccerPlayer(forward * 30f, Vector2.Zero, 7f, 1f) },
            Opponents = new[] { new SoccerPlayer(forward * 15f, Vector2.Zero, 0.1f, 1.2f) },
            RollDeceleration = 1.2f, Gravity = 9.8f };
        Check(!SoccerPassing.TryReceiver(situation, settings, 0, out _), "a blocked lane silently changed J to a lob");
        Check(!SoccerPassing.TryReceiver(situation with { Opponents = new[] { new SoccerPlayer(forward * 2f, Vector2.Zero, 0.1f, 1.2f) } },
            settings, 0, out _), "a ground pass passed through an opponent next to the ball");
        Check(!SoccerPassing.TryReceiver(situation with { Opponents = new[] { new SoccerPlayer(forward * 29f, Vector2.Zero, 0.1f, 1.2f) } },
            settings, 0, out _), "a pass was allowed into a marked receiver");
    }

    [Test("Passing assist: fast arrival keeps a forward runner available when a slow rolling plan would be intercepted")]
    private static void PassingAssistFastLead()
    {
        var settings = ExactSoccer();
        Vector2 facing = SoccerField.Along, side = SoccerField.Across;
        var mate = new SoccerPlayer(SoccerField.Centre + facing * 20f, facing * 6f, 7f, 1f);
        var opponents = new[] { new SoccerPlayer(SoccerField.Centre + facing * 10f + side * 6f, Vector2.Zero, 7f, 1.2f) };
        var situation = new SoccerSituation { Field = SoccerField, Attacks = 0, Ball = SoccerField.Centre,
            Kicker = SoccerField.Centre, Facing = facing, Mates = new[] { mate }, Opponents = opponents,
            RollDeceleration = 1.2f, Gravity = 9.8f };
        Vector2 slow = SoccerPlay.Lead(situation.Ball, mate, SoccerKickKind.Low, settings,
            situation.RollDeceleration, situation.Gravity, SoccerField, out float slowSpeed, out _);
        Check(SoccerPlay.LineMargin(situation.Ball, slow, slowSpeed, situation.RollDeceleration, opponents, SoccerPlay.OpponentReaction) < 0f,
            "regression setup no longer exposes the slow planner rejecting a free forward runner");
        Check(SoccerPassing.TryReceiver(situation, settings, 0, out SoccerKickPlan pass) && pass.Kind == SoccerKickKind.Low
            && pass.Speed >= SoccerPassing.ArriveSpeed && pass.Aim.DistanceTo(mate.At) < 15f,
            "fast assisted plan still rejected or over-led the forward runner");
    }

    [Test("Passing assist: J next to an opponent's ball calls for a pass without kicking")]
    private static void PassingAssistCallWithoutBall()
    {
        (MobStore store, int human, KickablePumpkin ball) = SoccerTapStore(SoccerField.Along);
        for (int j = 0; j < store.Count; j++)
            if (SoccerTeams.TeamOf(store.Kind[j]) != SoccerTeams.TeamOf(store.Kind[human]) && store.Role[j] >= 0)
            { store.Soccer.Dribbler = store.Id[j]; break; }
        store.Soccer.HumanInput = new(Vector2.Zero, store.Heading[human], 3f, false, false, PassPressed: true, Assisted: true);
        var events = new List<MobEvent>();
        SoccerHuman.Step(store, human, SoccerSenses(ball), 1f / 60f, events);
        Check(store.Soccer.HumanCallPending && store.Soccer.HumanCallLeft > 0f && store.KickKind[human] == SoccerKickKind.None
            && !MobBrain.Swinging(store, human) && events.Count == 0, "J off the ball kicked instead of calling");
    }

    [Test("Passing assist: a team-mate honours a safe call, declines a marked receiver and never honours an opponent's call")]
    private static void PassingAssistRequested()
    {
        Vector2 forward = SoccerField.Along;
        (MobStore store, int human, _) = SoccerTapStore(forward);
        int mateId = SoccerPlaceMate(store, human, SoccerField.Centre);
        int mate = SoccerDribble.IndexOf(store, mateId);
        store.Position[human] = SoccerField.Centre + forward * 20f - SoccerOffset;
        store.Soccer.Dribbler = mateId;
        store.Soccer.DribbleDir = forward;
        var ball = new KickablePumpkin(7, SoccerField.Centre + forward * 1.2f - SoccerOffset, PumpkinState.Loose);
        store.Soccer.HumanCallPending = true;
        store.Soccer.HumanCallLeft = 4f;
        Check(SoccerPassing.Requested(store, mate, SoccerSenses(ball), ball) && store.KickAimMob[mate] == store.Id[human]
            && store.KickSafePass[mate] && !store.Soccer.HumanCallPending, "team-mate ignored an open call");
        SoccerKick.Cancel(store, mate);
        store.Soccer.HumanCallPending = true;
        int opponent = -1;
        for (int j = 0; j < store.Count; j++)
            if (SoccerTeams.TeamOf(store.Kind[j]) != SoccerTeams.TeamOf(store.Kind[human]) && store.Role[j] >= 0 && store.Goal[j] < 0)
            { opponent = j; break; }
        store.Position[opponent] = store.Position[human];
        Check(!SoccerPassing.Requested(store, mate, SoccerSenses(ball), ball) && store.KickKind[mate] == SoccerKickKind.None,
            "team-mate passed to the caller despite a blocked landing");
        store.Soccer.Dribbler = store.Id[opponent];
        Check(!SoccerPassing.Requested(store, opponent, SoccerSenses(ball), ball), "opponent honoured the call");
    }

    [Test("Passing assist: J emits its exact launch on the first step, releases possession and rejects a stale blocked preview")]
    private static void PassingAssistContact()
    {
        Vector2 facing = SoccerField.Across;
        (MobStore store, int human, KickablePumpkin ball) = SoccerTapStore(facing);
        int receiver = SoccerPlaceMate(store, human, SoccerField.Centre + facing * 16f);
        store.Soccer.Dribbler = store.Id[human];
        store.Soccer.DribbleBall = ball.Id;
        store.Velocity[human] = facing * 10f;
        store.Soccer.HumanInput = new(Vector2.Zero, store.Heading[human], 3f, false, false, PassPressed: true, Assisted: true);
        SoccerAssist.Preview(store, human, SoccerSenses(ball), ball);
        float speed = store.Soccer.HumanPassPlan.Speed;
        var events = new List<MobEvent>();
        SoccerHuman.Step(store, human, SoccerSenses(ball), 1f / 60f, events);
        Check(events.Count == 1 && events[0].What == MobEventKind.Kicked && events[0].AssistedPass
            && events[0].Target == receiver && MathF.Abs(events[0].Speed - speed) < 1e-4f,
            "the human's running speed overpowered the pass");
        Check(store.Soccer.Dribbler == PumpkinKicks.NoHitter && store.Cooldown[human] == store.Soccer.Settings.RegainSeconds
            && !MobBrain.Swinging(store, human) && store.KickKind[human] == SoccerKickKind.None,
            "immediate pass retained possession or waited for a physical swing");
        store.Soccer.Dribbler = store.Id[human];
        int recipient = SoccerDribble.IndexOf(store, receiver);
        for (int j = 0; j < store.Count; j++)
            if (SoccerTeams.TeamOf(store.Kind[j]) != SoccerTeams.TeamOf(store.Kind[human]) && store.Role[j] >= 0 && store.Goal[j] < 0)
            { store.Position[j] = store.Position[recipient]; store.Action[j] = MobAction.Stunned; break; }
        events.Clear();
        Check(!SoccerPassing.PlayImmediate(store, human, SoccerSenses(ball), ball, store.Soccer.HumanPassPlan, receiver, events)
            && events.Count == 0 && store.Soccer.Dribbler == store.Id[human],
            "a stale preview passed through a stunned opponent or relinquished possession on failure");
        SoccerKick.Plan(store, human, store.Soccer.HumanPassPlan, receiver, ball.Position, SoccerOffset,
            store.Soccer.Settings, safePass: true);
        SoccerPassing.Refresh(store, human, SoccerSenses(ball), ball);
        Check(store.KickKind[human] == SoccerKickKind.None, "a physical safe pass ignored the newly blocked landing");
    }

    [Test("Passing assist: the real ball receives J's full impulse immediately outside the foot cone, with no turn or swing")]
    private async Task PassingAssistImmediatePhysics()
    {
        PhysicsScene s = await SoccerPhysicsScene();
        try
        {
            int human = SoccerDribble.IndexOf(s.Store, s.Store.Soccer.HumanId), mate = -1;
            Vector2 facing = s.Field.Along, start = s.Field.Centre;
            for (int j = 0; j < s.Store.Count; j++)
            {
                if (j == human || SoccerTeams.TeamOf(s.Store.Kind[j]) < 0) continue;
                s.Place(j, start - facing * 80f, facing);
                if (mate < 0 && s.Store.Role[j] >= 0 && s.Store.Goal[j] < 0 && SoccerTeams.TeamOf(s.Store.Kind[j]) == 0) mate = j;
            }
            Vector2 destination = start + facing.Rotated(Mathf.DegToRad(75f)) * 16f;
            s.Place(mate, destination, facing);
            s.Place(human, start - facing * 10f, facing);
            Vector2 ballAt = start - facing * 1.2f; // even the ball is behind the cosmetic kicking foot
            await s.Send(PhysicsScene.Above(ballAt), Vector3.Zero);
            s.Place(human, start, facing);
            SoccerKick.Cancel(s.Store, human);
            s.Store.SwingLeft[human] = 0f;
            s.Store.Soccer.Phase = SoccerPhase.Play;
            s.Store.Soccer.HumanStart = false;
            s.Store.Soccer.Dribbler = s.Store.Id[human];
            s.Store.Soccer.DribbleBall = 0;
            s.Store.Soccer.HumanInput = new(Vector2.Zero, s.Store.Heading[human], 3f, false, false, PassPressed: true, Assisted: true);
            var ball = new KickablePumpkin(0, ballAt - s.Offset, PumpkinState.Loose) { Height = PumpkinKicks.Radius };
            var senses = new MobSenses { Field = s.Field, WorldOffset = s.Offset, Balls = new[] { ball }, BallCount = 1,
                BallDeceleration = s.Pumpkins.RollResistance * PhysicsScene.Gravity, BallGravity = PhysicsScene.Gravity };
            float heading = s.Store.Heading[human];
            var events = new List<MobEvent>();
            SoccerHuman.Step(s.Store, human, senses, PhysicsScene.Dt, events);
            Check(events.Count == 1 && events[0].Target == s.Store.Id[mate], "J failed to select or emit its immediate pass");
            MobEvent kick = events[0];
            Check(!SoccerPlay.MayKick(s.Store.Position[human], heading, ball.Position, kick.Aim,
                s.Settings.ControlReach * s.Store.Scale[human], s.Settings.ConeDegrees), "test pass unexpectedly fit the foot cone");
            var happened = (Action<MobEvent>)typeof(Mobs).GetField("Happened", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(s.Mobs)!;
            happened(kick); // same event dispatch as Mobs._Process, before any following physics frame
            Vector2 direction = (kick.Aim - new Vector2(s.Body.GlobalPosition.X, s.Body.GlobalPosition.Z)).Normalized();
            Vector3 expected = new Vector3(direction.X, 0f, direction.Y) * kick.Speed;
            Check(s.Body.LinearVelocity.DistanceTo(expected) < 0.01f, "the real ball waited for contact or received the wrong initial impulse");
            Check(MathF.Abs(s.Body.LinearVelocity.Y) < 1e-5f && s.Body.LinearVelocity.Length() >= SoccerPassing.ArriveSpeed,
                "J launched a slow or airborne pass");
            Check(s.Store.Heading[human] == heading && !MobBrain.Swinging(s.Store, human), "J turned the avatar or waited for its leg");
            s.Store.Soccer.HumanInput = s.Store.Soccer.HumanInput with { PassPressed = false };
            SoccerHuman.Step(s.Store, human, senses, PhysicsScene.Dt, events);
            Check(events.Count == 1, "J launched a second impulse on the following frame");
        }
        finally { FreePhysicsScene(s); }
    }

    [Test("Passing assist: a real dribbling game tick passes ahead of a new movement command while the body faces backwards")]
    private async Task PassingAssistDirectionChangePhysics()
    {
        PhysicsScene s = await SoccerPhysicsScene();
        try
        {
            int human = SoccerDribble.IndexOf(s.Store, s.Store.Soccer.HumanId), front = -1, back = -1;
            Vector2 start = s.Field.Centre, facing = s.Field.Along;
            for (int j = 0; j < s.Store.Count; j++)
            {
                if (j == human || SoccerTeams.TeamOf(s.Store.Kind[j]) < 0) continue;
                s.Place(j, start - facing * 80f, facing);
                if (s.Store.Role[j] >= 0 && s.Store.Goal[j] < 0 && SoccerTeams.TeamOf(s.Store.Kind[j]) == 0)
                {
                    if (front < 0) front = j;
                    else if (back < 0) back = j;
                }
            }
            s.Place(human, start - facing * 10f, -facing);
            await s.Send(PhysicsScene.Above(start - facing * 1.2f), Vector3.Zero);
            s.Place(human, start, -facing);
            s.Place(front, start + facing * 12f, facing);
            s.Place(back, start - facing * 12f, -facing);
            s.Store.Action[human] = MobAction.Dribble;
            s.Store.Velocity[human] = -facing * 8f;
            s.Store.Soccer.HumanStart = false;
            s.Store.Soccer.Dribbler = s.Store.Id[human];
            s.Store.Soccer.DribbleBall = 0;
            s.Store.Soccer.DribbleHitter = PumpkinKicks.NoHitter;
            s.Store.Soccer.DribbleDir = -facing;
            s.Store.Soccer.HumanPassReceiver = s.Store.Id[back];
            s.Store.Soccer.HumanInput = new(facing, MobBrain.HeadingTo(facing, 0f), 3f, false, false,
                PassPressed: true, Assisted: true);
            MobEvent? delivered = null;
            s.Pumpkins.SoccerKicked += kick => { if (kick.Mob == s.Store.Id[human]) delivered = kick; };
            await s.Run(1, _ =>
            {
                Check(delivered is MobEvent kick && kick.Target == s.Store.Id[front] && kick.LoftDegrees == 0f,
                    "real game tick selected the old/backward mate or did not immediately launch J");
                Vector2 velocity = new(s.Body.LinearVelocity.X, s.Body.LinearVelocity.Z);
                Check(velocity.Dot(facing) > 17f && MathF.Abs(s.Body.LinearVelocity.Y) < 0.01f,
                    "the actual tick launched a slow, backwards or lofted pass");
                Check(MobBrain.Forward(s.Store.Heading[human]).Dot(facing) < 0f && !MobBrain.Swinging(s.Store, human),
                    "J still required the avatar to turn or animate before launch");
                return true;
            });
        }
        finally { FreePhysicsScene(s); }
    }

    [Test("Passing assist: an opponent's touch or possession ends receiving assistance; a quick return pass can still be collected")]
    private static void PassingAssistInterception()
    {
        (MobStore store, int human, KickablePumpkin original) = SoccerTapStore(SoccerField.Along);
        int mateId = SoccerPlaceMate(store, human, SoccerField.Centre + SoccerField.Along * 12f);
        int opponent = -1;
        for (int j = 0; j < store.Count; j++)
            if (SoccerTeams.TeamOf(store.Kind[j]) != SoccerTeams.TeamOf(store.Kind[human]) && store.Role[j] >= 0) { opponent = j; break; }
        var ball = original with { LastHitter = mateId, Receiver = store.Id[human], SinceLaunch = 0.8f, Toucher = mateId };
        store.Soccer.Dribbler = PumpkinKicks.NoHitter;
        store.Cooldown[human] = 0.5f; // a legitimate return pass after the human's own kick
        Check(SoccerPassing.CanReceive(store, human, ball), "a return pass could not be collected during regain cooldown");
        Check(!SoccerPassing.CanReceive(store, human, ball with { Toucher = store.Id[opponent] }), "a touched interception was still assisted");
        store.Soccer.Dribbler = store.Id[opponent];
        Check(!SoccerPassing.CanReceive(store, human, ball), "receiving assistance stole an opponent's dribble");
    }

    [Test("Passing assist: calling lifts only the right arm and eases back down")]
    private static void PassingAssistArm()
    {
        var kind = MobKindSettings.Defaults()[(int)MobKind.Skeleton];
        RigState rest = default, call = default;
        Vector3[] pivots = new Vector3[MobRig.BoneCount];
        Transform3D[] normal = new Transform3D[MobRig.BoneCount], raised = new Transform3D[MobRig.BoneCount];
        MobRig.Pose(rest, 0f, kind, pivots, normal);
        for (int n = 0; n < 60; n++) MobRig.Animate(ref call, new RigDrive(Vector2.Zero, 0f, 0f, 0f, Call: 1f), kind, 1f / 60f);
        MobRig.Pose(call, 0f, kind, pivots, raised);
        Check(raised[(int)RigBone.ArmL].Basis.IsEqualApprox(normal[(int)RigBone.ArmL].Basis)
            && !raised[(int)RigBone.ArmR].Basis.IsEqualApprox(normal[(int)RigBone.ArmR].Basis), "calling changed the wrong arm");
        for (int n = 0; n < 60; n++) MobRig.Animate(ref call, new RigDrive(Vector2.Zero, 0f, 0f, 0f), kind, 1f / 60f);
        Check(call.Call < 0.01f, "the calling arm did not come back down");
    }

    [Test("Passing assist: a fast low pass and a descending lob are cushioned into the intended team-mate's dribble")]
    private async Task PassingAssistReception()
    {
        foreach (SoccerKickKind kind in new[] { SoccerKickKind.Low, SoccerKickKind.Lob })
        {
            PhysicsScene s = await SoccerPhysicsScene();
            try
            {
                int kicker = SoccerDribble.IndexOf(s.Store, s.Store.Soccer.HumanId), receiver = -1;
                for (int j = 0; j < s.Store.Count; j++)
                    if (j != kicker && s.Store.Role[j] >= 0 && s.Store.Goal[j] < 0 && SoccerTeams.TeamOf(s.Store.Kind[j]) == 0) { receiver = j; break; }
                s.Settings.ReactionSeconds = 10f;
                s.Store.Soccer.HumanStart = false;
                Vector2 forward = s.Field.Along, start = s.Field.Centre - forward * 10f, destination = start + forward * 20f;
                s.Place(kicker, start - forward * 10f, forward);
                s.Place(receiver, destination, forward); // incoming ball is behind its facing
                await s.Send(PhysicsScene.Above(start), Vector3.Zero);
                s.Place(kicker, start - forward * 1.2f, forward);
                var happened = (Action<MobEvent>)typeof(Mobs).GetField("Happened", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(s.Mobs)!;
                float speed = kind == SoccerKickKind.Low ? 22f : SoccerPlay.LobSpeed(20f, PhysicsScene.Gravity, s.Settings);
                // This test injects contact directly; mirror the real kicker's regain cooldown so it cannot trap its own take-off.
                s.Store.Cooldown[kicker] = s.Settings.RegainSeconds;
                happened(MobEvent.Of(s.Store, kicker, MobEventKind.Kicked) with
                {
                    Pumpkin = 0, Mob = s.Store.Id[kicker], Target = s.Store.Id[receiver], Aim = destination - s.Offset,
                    Kick = kind, Speed = speed, LoftDegrees = -1f,
                });
                var incoming = new KickablePumpkin(0, start - s.Offset, PumpkinState.Flying, forward * 12f, s.Store.Id[kicker])
                    { Receiver = s.Store.Id[receiver], Height = 2f, RiseSpeed = -3f, SinceLaunch = 1f };
                Check(!SoccerHeader.WantsJump(s.Store, receiver, MobKindSettings.Defaults()[(int)s.Store.Kind[receiver]], incoming),
                    "the named receiver tried to head its own team-mate's pass");
                bool received = false;
                await s.Run(240, _ => received = s.Store.Soccer.Dribbler == s.Store.Id[receiver]);
                Check(received, $"{kind} pass did not enter the intended receiver's dribble (headers {s.Store.Soccer.Headers})");
                Vector2 velocity = new(s.Body.LinearVelocity.X, s.Body.LinearVelocity.Z);
                Check((velocity - s.Store.Velocity[receiver]).Length() < s.Settings.ControlSpeed,
                    $"{kind} pass kept its incoming speed at the receiver");
            }
            finally { FreePhysicsScene(s); }
        }
    }
}
