using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

namespace Meadow.Tests;

public partial class TestRunner
{
    [Test("Keyboard assist: J passes immediately to the highlighted mate outside the legacy cone, without consuming preview RNG")]
    private static void KeyboardAssistPass()
    {
        Vector2 facing = SoccerField.Across;
        (MobStore store, int i, KickablePumpkin ball) = SoccerTapStore(facing);
        store.Soccer.Dribbler = store.Id[i];
        store.Soccer.DribbleBall = ball.Id;
        int receiver = SoccerPlaceMate(store, i, SoccerField.Centre + facing.Rotated(Mathf.DegToRad(50f)) * 15f);
        Check(receiver != PumpkinKicks.NoHitter, "no mate placed");
        store.Soccer.HumanInput = new(Vector2.Zero, MobBrain.HeadingTo(facing, 0f), 3f, false, false, Assisted: true);
        uint rng = store.Rng[i];
        SoccerAssist.Preview(store, i, SoccerSenses(ball), ball);
        Check(store.Rng[i] == rng && store.Soccer.HumanPassReceiver == receiver, "preview changed RNG or missed the wide-cone mate");
        var events = new List<MobEvent>();
        store.Soccer.HumanInput = store.Soccer.HumanInput with { PassPressed = true };
        SoccerHuman.Step(store, i, SoccerSenses(ball), 1f / 60f, events);
        Check(store.KickAimMob[i] == receiver && store.KickKind[i] != SoccerKickKind.None, "J did not prepare its selected pass");
        store.Soccer.HumanInput = store.Soccer.HumanInput with { PassPressed = false };
        for (int n = 0; n < 60 && events.Count == 0; n++) SoccerHuman.Step(store, i, SoccerSenses(ball), 1f / 60f, events);
        MobEvent kick = events.Find(e => e.What == MobEventKind.Kicked);
        Check(kick.What == MobEventKind.Kicked && kick.Target == receiver && kick.LoftDegrees < 0f,
            "J did not execute the highlighted, automatically lofted pass");
    }

    [Test("Keyboard assist: a quick K press shoots instead of passing; holding still increases power")]
    private static void KeyboardAssistShoot()
    {
        float Kick(float held)
        {
            Vector2 facing = SoccerField.Across;
            (MobStore store, int i, KickablePumpkin ball) = SoccerTapStore(facing);
            SoccerPlaceMate(store, i, SoccerField.Centre + facing * 16f);
            store.Soccer.HumanInput = new(Vector2.Zero, MobBrain.HeadingTo(facing, 0f), 3f, true, false, Assisted: true);
            var events = new List<MobEvent>();
            for (float t = 0f; t < held - 1e-4f; t += 1f / 60f) SoccerHuman.Step(store, i, SoccerSenses(ball), 1f / 60f, events);
            store.Soccer.HumanInput = store.Soccer.HumanInput with { KickHeld = false };
            for (int n = 0; n < 60 && events.Count == 0; n++) SoccerHuman.Step(store, i, SoccerSenses(ball), 1f / 60f, events);
            MobEvent kick = events.Find(e => e.What == MobEventKind.Kicked);
            Check(kick.What == MobEventKind.Kicked && kick.Target == PumpkinKicks.NoHitter && kick.LoftDegrees == 3f,
                "K passed to the mate or lost its automatic height");
            return kick.Speed;
        }
        Check(Kick(0.6f) > Kick(1f / 60f) + 1f, "holding K did not add power");
    }

    [Test("Keyboard assist: shots receive a bounded nudge, can miss the goal, and reject facing away, distant and behind-goal shots")]
    private static void KeyboardAssistShotLimits()
    {
        var settings = ExactSoccer();
        var field = new PlayingField(new Vector2(100f, -50f), 0.7f, 105f, 68f);
        (Vector2 line, Vector2 inward) = MobGoalie.GoalOf(field, 0);
        Vector2 side = new(-inward.Y, inward.X);
        var situation = new SoccerSituation { Field = field, Attacks = 0, Ball = line + inward * 20f,
            Facing = (-inward).Rotated(Mathf.DegToRad(60f)), RollDeceleration = 1.2f, Gravity = 9.8f };
        Check(SoccerAssist.Shot(situation, settings, 0f, out Vector2 aim), "roughly forward shot did not get assistance");
        Vector2 direction = (aim - situation.Ball).Normalized();
        Check(MathF.Abs(situation.Facing.AngleTo(direction)) <= Mathf.DegToRad(30f) + 1e-4f, "shot correction exceeded 30 degrees");
        Check(MathF.Abs((aim - line).Dot(side)) > GoalLayout.Width * 0.5f, "an inaccurate shot was still locked inside the goal");
        Check(!SoccerAssist.Shot(situation with { Facing = inward }, settings, 0f, out _), "backward shot turned into a goal shot");
        Check(!SoccerAssist.Shot(situation with { Ball = line + inward * 100f }, settings, 0f, out _), "assisted beyond shooting range");
        Check(!SoccerAssist.Shot(situation with { Ball = line - inward * 2f, Facing = inward }, settings, 0f, out _), "assisted from behind the goal");
    }

    [Test("Keyboard assist: an eligible pass target survives a small facing change and is available even when facing away")]
    private static void KeyboardAssistStableTarget()
    {
        var settings = ExactSoccer();
        var field = new PlayingField(Vector2.Zero, 0f, 105f, 68f);
        Vector2 forward = -MobGoalie.GoalOf(field, 0).Inward;
        Vector2 side = new(-forward.Y, forward.X);
        var situation = new SoccerSituation { Field = field, Attacks = 0, Ball = Vector2.Zero, Facing = forward,
            Mates = new[] { new SoccerPlayer(forward * 15f + side * 2f, Vector2.Zero, 7f, 1f),
                new SoccerPlayer(forward * 15f - side * 2f, Vector2.Zero, 7f, 1f) },
            RollDeceleration = 1.2f, Gravity = 9.8f };
        int[] ids = [10, 20];
        Check(SoccerAssist.Pass(situation, settings, ids, 20, out _, out int receiver) && receiver == 20, "target retention failed");
        Check(SoccerAssist.Pass(situation with { Facing = forward.Rotated(0.02f) }, settings, ids, receiver, out _, out int next)
            && next == receiver, "small movement changed the highlighted target");
        Check(SoccerAssist.Pass(situation with { Facing = -forward }, settings, ids, receiver, out _, out int back) && back == receiver,
            "facing away prevented a safe forward pass");
    }

    [Test("Keyboard assist: saved control choice round-trips and missing settings retain the default")]
    private static void KeyboardAssistSettings()
    {
        using var config = new ConfigFile();
        Check(PlayerSettings.ReadFrom(config).KeyboardSoccerControls == null, "missing choice did not retain the default");
        new PlayerSettings(KeyboardSoccerControls: false).WriteTo(config);
        Check(PlayerSettings.ReadFrom(config).KeyboardSoccerControls == false, "mouse preset was not saved");
        new PlayerSettings(KeyboardSoccerControls: true).WriteTo(config);
        Check(PlayerSettings.ReadFrom(config).KeyboardSoccerControls == true, "keyboard preset was not saved");
    }

    [Test("Keyboard assist: camera follows the ball without possession, the correct goal with it, and W follows the view")]
    private async Task KeyboardAssistCamera()
    {
        Node main = GD.Load<PackedScene>("res://scenes/main.tscn").Instantiate();
        AddChild(main);
        try
        {
            var player = main.GetNode<PlayerController>("Player");
            var mobs = main.GetNode<Mobs>("Mobs");
            for (int n = 0; n < 12 && mobs.Store?.Count == 0; n++) await NextFrame();
            Check(player.SoccerActive && mobs.Store != null, "human slot did not initialize");
            main.ProcessMode = ProcessModeEnum.Disabled;
            MobStore store = mobs.Store!;
            int human = SoccerDribble.IndexOf(store, store.Soccer.HumanId);
            var ball = main.GetNode<RigidBody3D>("Mobs/Pumpkins/Pumpkin0");
            ball.Freeze = true;
            store.Soccer.Phase = SoccerPhase.Play;
            store.Soccer.HumanStart = false;
            store.Soccer.Dribbler = PumpkinKicks.NoHitter;
            store.Soccer.Restart.Clear();
            ball.GlobalPosition = player.GlobalPosition + player.GlobalBasis.X * 20f + Vector3.Up * 2f;
            void Settle()
            {
                for (int n = 0; n < 360; n++) player.SoccerKeyboardProcess(store, 1f / 60f, true);
            }
            void LookingAt(Vector3 target, string reason)
            {
                Vector3 delta = target - player.GlobalPosition;
                Vector2 direction = new Vector2(delta.X, delta.Z).Normalized();
                Check(MobBrain.Forward(player.Heading).Dot(direction) > 0.999f, reason);
            }
            Settle();
            LookingAt(ball.GlobalPosition, "stationary player did not look at the ball beside it");
            Input.ActionPress(InputActions.SoccerForward);
            player.SoccerKeyboardProcess(store, 1f / 60f, true);
            Vector2 first = store.Soccer.HumanInput.Move;
            ball.GlobalPosition = player.GlobalPosition + player.GlobalBasis.Z * 20f + Vector3.Up * 8f;
            float previousYaw = player.Rotation.Y;
            for (int n = 0; n < 60; n++) player.SoccerKeyboardProcess(store, 1f / 60f, true);
            Check(MathF.Abs(Mathf.AngleDifference(previousYaw, player.Rotation.Y)) < Mathf.DegToRad(90f),
                "camera turned more than a quarter turn in a second");
            Settle();
            LookingAt(ball.GlobalPosition, "camera did not turn to a ball behind the player");
            Check(store.Soccer.HumanInput.Move.Dot(MobBrain.Forward(player.Heading)) > 0.999f
                && store.Soccer.HumanInput.Move.DistanceTo(first) > 1f, "held W did not follow the view toward the ball");
            Check(player.Head!.Rotation.X > 0f, "camera did not pitch up to follow an airborne ball");
            Input.ActionRelease(InputActions.SoccerForward);
            PlayingField field = main.GetNode<Goals>("Goals").Field!;
            foreach (int team in new[] { 0, 1 })
            {
                mobs.SelectHumanTeam(team);
                human = SoccerDribble.IndexOf(store, store.Soccer.HumanId);
                store.Soccer.Dribbler = store.Soccer.HumanId;
                ball.GlobalPosition = player.GlobalPosition + player.GlobalBasis.X * 20f;
                Settle();
                Vector2 goal = MobGoalie.GoalOf(field, SoccerTeams.Attacks(team)).Line;
                LookingAt(WorldOrigin.ToScene(goal.X, 0f, goal.Y), $"team {team} did not look at its attacking goal with possession");
                store.Soccer.Dribbler = PumpkinKicks.NoHitter;
                Settle();
                LookingAt(ball.GlobalPosition, $"team {team} did not return to watching the ball after losing possession");
            }
            player.InputEnabled = true;
            store.Charge[human] = 0.4f;
            store.KickKind[human] = SoccerKickKind.Low;
            store.Soccer.HumanHeld = 0.4f;
            player.KeyboardSoccerControls = false;
            Check(store.KickKind[human] == SoccerKickKind.None && store.Soccer.HumanHeld == 0f, "changing preset left a charged kick armed");
            player.KeyboardSoccerControls = true;
            var menu = main.GetNode<SettingsMenu>("Hud/SettingsMenu");
            store.KickKind[human] = SoccerKickKind.Low;
            store.Charge[human] = store.Soccer.HumanHeld = 0.4f;
            menu.Open();
            player._Process(1f / 60f);
            Check(store.KickKind[human] == SoccerKickKind.None && store.Soccer.HumanHeld == 0f,
                "opening the menu left a shot armed for release");
            menu.Close();

            if (CommandLine.Value("--assist-capture") is string prefix)
            {
                // Optional visual QA of the real HUD and menu; not part of ordinary test runs.
                var hud = main.GetNode<Hud>("Hud");
                int mate = -1;
                for (int j = 0; j < store.Count; j++)
                    if (j != human && store.Role[j] >= 0 && SoccerTeams.TeamOf(store.Kind[j]) == mobs.HumanTeam) { mate = j; break; }
                player.FollowSoccer(store, true);
                player.SoccerKeyboardProcess(store, 0.1f, true);
                store.Position[mate] = store.Position[human] + MobBrain.Forward(player.Heading) * 12f;
                store.Soccer.HumanPassReceiver = store.Id[mate];
                mobs._Process(0f); // update the actual rig to match the selected player's position
                hud._Process(0f);
                hud.ProcessMode = ProcessModeEnum.Always;
                Banner.HideForCapture();
                for (int n = 0; n < 5; n++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                GetViewport().GetTexture().GetImage().SavePng(prefix + "-play.png");
                store.Soccer.HumanInput = store.Soccer.HumanInput with { KickHeld = true };
                store.Soccer.HumanShotAim = MobGoalie.GoalOf(main.GetNode<Goals>("Goals").Field!, SoccerTeams.Attacks(mobs.HumanTeam)).Line;
                store.Soccer.HumanHeld = 0.25f;
                for (int n = 0; n < 3; n++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                GetViewport().GetTexture().GetImage().SavePng(prefix + "-shot.png");
                menu.Open();
                ((Button)menu.FindChild("Cogwheel", true, false)).EmitSignal(BaseButton.SignalName.Pressed);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                GetViewport().GetTexture().GetImage().SavePng(prefix + "-menu.png");
            }
        }
        finally
        {
            Input.ActionRelease(InputActions.SoccerForward);
            RemoveChild(main);
            main.Free();
            Input.MouseMode = Input.MouseModeEnum.Visible;
        }
    }
}
