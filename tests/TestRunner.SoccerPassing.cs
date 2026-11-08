using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

namespace Meadow.Tests;

public partial class TestRunner
{
    [Test("Passing assist: prefers a safe receiver nearer goal, including outside the facing cone, and skips a marked forward")]
    private static void PassingAssistForward()
    {
        var settings = ExactSoccer();
        var field = new PlayingField(Vector2.Zero, 0.5f, 105f, 68f);
        Vector2 forward = -MobGoalie.GoalOf(field, 0).Inward, side = new(-forward.Y, forward.X);
        var situation = new SoccerSituation { Field = field, Attacks = 0, Facing = -forward, Ball = Vector2.Zero,
            Mates = new[] { new SoccerPlayer(forward * 12f + side * 8f, Vector2.Zero, 7f, 1f),
                new SoccerPlayer(forward * 22f, Vector2.Zero, 7f, 1f) }, RollDeceleration = 1.2f, Gravity = 9.8f };
        int[] ids = [11, 22];
        Check(SoccerAssist.Pass(situation, settings, ids, 11, out _, out int receiver) && receiver == 22, "did not prefer the forward player");
        var marked = situation with { Opponents = new[] { new SoccerPlayer(forward * 22f, Vector2.Zero, 0.1f, 1.2f) } };
        Check(SoccerAssist.Pass(marked, settings, ids, 22, out _, out receiver) && receiver == 11, "passed to a marked forward instead of the safe mate");
    }

    [Test("Passing assist: a lob clears a stationary midfield blocker, but rejects a low take-off obstacle and a blocked landing")]
    private static void PassingAssistArc()
    {
        var settings = ExactSoccer();
        var field = new PlayingField(Vector2.Zero, 0f, 105f, 68f);
        Vector2 forward = field.Along;
        var situation = new SoccerSituation { Field = field, Attacks = 0, Ball = Vector2.Zero, Facing = forward,
            Mates = new[] { new SoccerPlayer(forward * 30f, Vector2.Zero, 7f, 1f) },
            Opponents = new[] { new SoccerPlayer(forward * 15f, Vector2.Zero, 0.1f, 1.2f) },
            RollDeceleration = 1.2f, Gravity = 9.8f };
        Check(SoccerPassing.TryReceiver(situation, settings, 0, out SoccerKickPlan pass) && pass.Kind == SoccerKickKind.Lob,
            "a defender below the arc blocked the lob");
        Check(!SoccerPassing.TryReceiver(situation with { Opponents = new[] { new SoccerPlayer(forward * 2f, Vector2.Zero, 0.1f, 1.2f) } },
            settings, 0, out _), "a lob passed through an opponent during take-off");
        Check(!SoccerPassing.TryReceiver(situation with { Opponents = new[] { new SoccerPlayer(forward * 29f, Vector2.Zero, 0.1f, 1.2f) } },
            settings, 0, out _), "a lob was allowed to land on an opponent");
        Check(!SoccerPassing.ArcClear(Vector2.Zero, forward * 30f, 2.3f, 9.8f,
            new[] { new SoccerPlayer(forward * 27f + field.Across * 5f, Vector2.Zero, 7f, 1.2f) }), "ignored an opponent running to the descent");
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

    [Test("Passing assist: running does not overpower J, and a newly blocked pass is cancelled at contact")]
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
        SoccerHuman.Step(store, human, SoccerSenses(ball), 1f / 60f, null);
        Check(store.KickAimMob[human] == receiver && MathF.Abs(store.KickSpeed[human] - speed) < 1e-4f,
            "the human's running speed overpowered the pass");
        int recipient = SoccerDribble.IndexOf(store, receiver);
        for (int j = 0; j < store.Count; j++)
            if (SoccerTeams.TeamOf(store.Kind[j]) != SoccerTeams.TeamOf(store.Kind[human]) && store.Role[j] >= 0 && store.Goal[j] < 0)
            { store.Position[j] = store.Position[recipient]; store.Action[j] = MobAction.Stunned; break; }
        SoccerPassing.Refresh(store, human, SoccerSenses(ball), ball);
        Check(store.KickKind[human] == SoccerKickKind.None, "a newly blocked pass was kicked through a stunned opponent's body");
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
