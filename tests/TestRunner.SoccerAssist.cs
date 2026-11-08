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
        Check(events.Count == 1 && events[0].AssistedPass && !MobBrain.Swinging(store, i), "J waited for a physical swing instead of launching immediately");
        store.Soccer.HumanInput = store.Soccer.HumanInput with { PassPressed = false };
        for (int n = 0; n < 60 && events.Count == 0; n++) SoccerHuman.Step(store, i, SoccerSenses(ball), 1f / 60f, events);
        MobEvent kick = events.Find(e => e.What == MobEventKind.Kicked);
        Check(kick.What == MobEventKind.Kicked && kick.Target == receiver && kick.LoftDegrees == 0f
            && kick.Kick == SoccerKickKind.Low && kick.Speed >= SoccerPassing.ArriveSpeed,
            "J did not execute the highlighted fast ground pass");
    }

    [Test("Keyboard assist: K always offers a moving target at any range, facing and possession, then locks its aim on release")]
    private static void KeyboardAssistShoot()
    {
        foreach (float distance in new[] { 5f, 25f, 100f })
        foreach (bool owns in new[] { false, true })
        {
            (MobStore store, int i, KickablePumpkin ball) = SoccerTapStore(SoccerField.Along);
            store.Soccer.Settings.HumanShotErrorDegrees = 0f; // trajectory locking without scatter
            (Vector2 goal, Vector2 inward) = MobGoalie.GoalOf(SoccerField, SoccerTeams.Attacks(SoccerTeams.TeamOf(store.Kind[i])));
            store.Position[i] = goal + inward * distance - SoccerOffset;
            store.Heading[i] = MobBrain.HeadingTo(inward, 0f); // looking away does not hide the target
            store.Soccer.Dribbler = owns ? store.Id[i] : PumpkinKicks.NoHitter;
            ball = ball with { Position = store.Position[i] - inward * 1.2f };
            store.Soccer.HumanInput = new(Vector2.Zero, store.Heading[i], 3f, true, false, Assisted: true);
            uint rng = store.Rng[i];
            var events = new List<MobEvent>();
            SoccerHuman.Step(store, i, SoccerSenses(ball), 1f / 60f, events);
            Vector3 first = store.Soccer.HumanShotAim ?? throw new Exception("no target on K press");
            for (int n = 0; n < 35; n++) SoccerHuman.Step(store, i, SoccerSenses(ball), 1f / 60f, events);
            Vector3 locked = store.Soccer.HumanShotAim!.Value;
            Check(first.DistanceTo(locked) > 1f, "target did not move while holding K");
            store.Soccer.HumanInput = store.Soccer.HumanInput with { KickHeld = false };
            for (int n = 0; n < 60 && events.Count == 0; n++) SoccerHuman.Step(store, i, SoccerSenses(ball), 1f / 60f, events);
            MobEvent kick = events.Find(e => e.What == MobEventKind.Kicked);
            Check(kick.What == MobEventKind.Kicked && kick.Target == PumpkinKicks.NoHitter && kick.LoftDegrees < 0f,
                "K did not shoot at the timed target");
            Check((kick.Aim + SoccerOffset).DistanceTo(new Vector2(locked.X, locked.Z)) < 1e-4f
                && kick.TargetHeight == locked.Y, "shot changed the target after release");
            Check(store.Rng[i] == rng, "zero-error shot consumed RNG");
            for (int n = 0; n < 90; n++) SoccerHuman.Step(store, i, SoccerSenses(ball), 1f / 60f, events);
            Check(store.Soccer.HumanShotAim == null, "target stayed visible after the swing");
        }
    }

    [Test("Keyboard assist: tripled shot scatter is bounded to about ±3 m from halfway and scales with range")]
    private static void KeyboardAssistShotScatter()
    {
        var field = new PlayingField(new Vector2(100f, -50f), 0.7f, 105f, 68f);
        var settings = new SoccerSettings();
        Check(MathF.Abs(settings.HumanShotErrorDegrees - 3f * 1.0912162f) < 1e-5f,
            "default angle is not three times the original");
        float radius = SoccerAssist.ShotUncertainty(field, 0, field.Centre, settings.HumanShotErrorDegrees);
        Check(MathF.Abs(radius - 3f) < 0.01f, "tripled angle no longer gives about ±3 m from halfway");
        foreach (int attacks in new[] { 0, 1 })
        {
            Vector2 goal = MobGoalie.GoalOf(field, attacks).Line;
            Vector3 target = new(goal.X, 3f, goal.Y);
            uint rng = 1234;
            float minX = 0f, maxX = 0f, minY = 0f, maxY = 0f;
            for (int n = 0; n < 256; n++)
            {
                uint nearRng = rng;
                Vector3 at = SoccerAssist.ScatterShot(field, attacks, field.Centre, target,
                    settings.HumanShotErrorDegrees, ref rng);
                Vector3 error = at - target;
                float side = new Vector2(error.X, error.Z).Dot(field.Across);
                minX = MathF.Min(minX, side); maxX = MathF.Max(maxX, side);
                minY = MathF.Min(minY, error.Y); maxY = MathF.Max(maxY, error.Y);
                Check(MathF.Abs(side) <= radius + 0.0001f && MathF.Abs(error.Y) <= radius + 0.0001f,
                    "shot scatter exceeded configured angular bounds");
                Check(MathF.Abs(new Vector2(error.X, error.Z).Dot(field.Along)) < 1e-4f,
                    "scatter left the target plane");
                Vector3 near = SoccerAssist.ScatterShot(field, attacks, field.Centre.Lerp(goal, 0.5f), target,
                    settings.HumanShotErrorDegrees, ref nearRng);
                Check((near - target).DistanceTo(error * 0.5f) < 1e-4f, "near shot had the same miss as a long shot");
            }
            Check(minX < -0.9f * radius && maxX > 0.9f * radius && minY < -0.9f * radius && maxY > 0.9f * radius,
                "scatter was biased or did not span the configured range");
            uint before = rng;
            Check(SoccerAssist.ScatterShot(field, attacks, field.Centre, target, 0f, ref rng) == target && rng == before,
                "disabled scatter moved the target or consumed randomness");
        }
    }

    [Test("Keyboard assist: shot error is sampled once on release and retained through contact")]
    private static void KeyboardAssistShotScatterRelease()
    {
        (MobStore store, int i, KickablePumpkin ball) = SoccerTapStore(SoccerField.Along);
        store.Soccer.HumanInput = new(Vector2.Zero, store.Heading[i], 3f, true, false, Assisted: true);
        var events = new List<MobEvent>();
        for (int n = 0; n < 30; n++) SoccerHuman.Step(store, i, SoccerSenses(ball), 1f / 60f, events);
        Vector3 marker = store.Soccer.HumanShotAim!.Value;
        float radius = store.Soccer.HumanShotRadius;
        float expectedRadius = SoccerAssist.ShotUncertainty(SoccerField, SoccerTeams.Attacks(SoccerTeams.TeamOf(store.Kind[i])),
            ball.Position + SoccerOffset, store.Soccer.Settings.HumanShotErrorDegrees);
        Check(MathF.Abs(radius - expectedRadius) < 1e-5f, "preview area does not match the ball's actual shot range");
        uint before = store.Rng[i];
        store.Soccer.HumanInput = store.Soccer.HumanInput with { KickHeld = false };
        SoccerHuman.Step(store, i, SoccerSenses(ball), 1f / 60f, events);
        uint released = store.Rng[i];
        Vector2 aim = store.KickAim[i];
        float? height = store.KickTargetHeight[i];
        Vector3 error = new(aim.X + SoccerOffset.X - marker.X, height!.Value - marker.Y, aim.Y + SoccerOffset.Y - marker.Z);
        Check(MathF.Abs(new Vector2(error.X, error.Z).Dot(SoccerField.Across)) <= radius + 1e-4f
            && MathF.Abs(error.Y) <= radius + 1e-4f, "released shot lies outside the displayed uncertainty area");
        Check(released != before && (aim + SoccerOffset).DistanceTo(new Vector2(marker.X, marker.Z)) > 1e-5f,
            "release did not add inaccuracy");
        for (int n = 0; n < 60 && events.Count == 0; n++) SoccerHuman.Step(store, i, SoccerSenses(ball), 1f / 60f, events);
        MobEvent kick = events.Find(e => e.What == MobEventKind.Kicked);
        Check(kick.What == MobEventKind.Kicked && kick.Aim == aim && kick.TargetHeight == height && store.Rng[i] == released,
            "shot re-sampled error after release");
        Check(MathF.Abs(store.Soccer.HumanShotRadius - radius) < 1e-5f, "uncertainty area changed during the swing");
    }

    [Test("Keyboard assist: the figure eight loops through the goal centre and beyond both posts and the bar for both teams")]
    private static void KeyboardAssistShotLoop()
    {
        var field = new PlayingField(new Vector2(100f, -50f), 0.7f, 105f, 68f);
        foreach (int attacks in new[] { 0, 1 })
        {
            Vector2 goal = MobGoalie.GoalOf(field, attacks).Line;
            float min = float.PositiveInfinity, max = float.NegativeInfinity, top = 0f;
            bool inside = false;
            for (int n = 0; n <= 240; n++)
            {
                float seconds = SoccerAssist.ShotLoopSeconds * n / 240f;
                Vector3 target = SoccerAssist.ShotTarget(field, attacks, 12f, seconds);
                Vector2 horizontal = new(target.X, target.Z);
                float side = (horizontal - goal).Dot(field.Across);
                min = MathF.Min(min, side); max = MathF.Max(max, side); top = MathF.Max(top, target.Y - 12f);
                Check(MathF.Abs((horizontal - goal).Dot(field.Along)) < 1e-4f, "target left the goal plane");
                Check(target.DistanceTo(SoccerAssist.ShotTarget(field, attacks, 12f, seconds + SoccerAssist.ShotLoopSeconds)) < 1e-3f,
                    "target jumped between loops");
                inside |= MathF.Abs(side) < GoalLayout.Width * 0.5f - PumpkinKicks.Radius
                    && target.Y - 12f < GoalLayout.Height - PumpkinKicks.Radius;
            }
            Check(min < -GoalLayout.Width * 0.5f && max > GoalLayout.Width * 0.5f && top > GoalLayout.Height,
                "loop cannot miss the goal");
            Check(inside, "loop never offers a scoring target");
            Vector3 crossing = SoccerAssist.ShotTarget(field, attacks, 12f, SoccerAssist.ShotLoopSeconds * 0.25f);
            Check(new Vector2(crossing.X, crossing.Z).DistanceTo(goal) < 1e-4f, "figure eight did not cross at the centre");
        }
    }

    [Test("Keyboard assist: a real rigid ball reaches the locked target height at short and full-pitch distances")]
    private async Task KeyboardAssistShotFlight()
    {
        var body = new RigidBody3D
        {
            CollisionLayer = 0, CollisionMask = 0, CanSleep = false,
            LinearDampMode = RigidBody3D.DampMode.Replace, LinearDamp = 0.05f,
        };
        body.AddChild(new CollisionShape3D { Shape = new SphereShape3D { Radius = PumpkinKicks.Radius } });
        AddChild(body);
        try
        {
            float gravity = (float)ProjectSettings.GetSetting("physics/3d/default_gravity");
            foreach (float distance in new[] { 5f, 25f, 100f })
            {
                Vector3 from = new(0f, 100f, 0f), target = new(distance, 103f, 0f);
                body.GlobalPosition = from;
                body.LinearVelocity = SoccerAssist.ShotVelocity(from, target, gravity, 30f, body.LinearDamp,
                    1f / Engine.PhysicsTicksPerSecond);
                Vector3 previous = from;
                bool crossed = false;
                for (int n = 0; n < 300; n++)
                {
                    await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
                    Vector3 at = body.GlobalPosition;
                    if (at.X >= target.X)
                    {
                        Vector3 crossing = previous.Lerp(at, (target.X - previous.X) / (at.X - previous.X));
                        Check(crossing.DistanceTo(target) < 0.15f,
                            $"{distance} m shot missed its marker by {crossing.DistanceTo(target):0.000} m");
                        crossed = true;
                        break;
                    }
                    previous = at;
                }
                Check(crossed, $"{distance} m shot never reached the target plane");
            }
        }
        finally { RemoveChild(body); body.Free(); }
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
            var light = player.GetNode<OmniLight3D>("HumanLight");
            Check(light.LightColor == Colors.White && light.OmniRange > 0f && light.LightSize > 0f
                && light.LightCullMask == Terrain.GroundLightLayer,
                "human player has no soft white omni light");
            Check((main.GetNode<Terrain>("Terrain").Layers & light.LightCullMask) != 0,
                "ground does not receive the player's light");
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
                for (int n = 0; n < 360; n++)
                {
                    player.SoccerKeyboardProcess(store, 1f / 60f, true);
                    Check(player.Camera!.GlobalPosition.Y >= player.GlobalPosition.Y + player.MinimumCameraHeight - 1e-4f,
                        "camera dipped below 1.5 times the player's height");
                }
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
                Input.ActionPress(InputActions.SoccerShoot);
                Settle();
                LookingAt(WorldOrigin.ToScene(goal.X, 0f, goal.Y), $"team {team}: K did not bring the goal into view without possession");
                Input.ActionRelease(InputActions.SoccerShoot);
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
                var blur = main.GetNode<MotionBlur>("Player/Head/Camera3D/MotionBlur");
                blur._Process(1f / 60f);
                blur._Process(1f / 60f);
                store.Position[mate] = store.Position[human] + MobBrain.Forward(player.Heading) * 12f;
                store.Soccer.HumanPassReceiver = store.Id[mate];
                mobs._Process(0f); // update the actual rig to match the selected player's position
                hud._Process(0f);
                hud.ProcessMode = ProcessModeEnum.Always;
                Banner.HideForCapture();
                for (int n = 0; n < 5; n++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                GetViewport().GetTexture().GetImage().SavePng(prefix + "-play.png");
                store.Soccer.HumanInput = store.Soccer.HumanInput with { KickHeld = true };
                store.Soccer.HumanShotAim = SoccerAssist.ShotTarget(main.GetNode<Goals>("Goals").Field!,
                    SoccerTeams.Attacks(mobs.HumanTeam), store.GroundHeight[human], 0.25f);
                PlayingField shotField = main.GetNode<Goals>("Goals").Field!;
                int attacks = SoccerTeams.Attacks(mobs.HumanTeam);
                Vector2 goal = MobGoalie.GoalOf(shotField, attacks).Line;
                Vector2 forward = -MobGoalie.GoalOf(shotField, attacks).Inward;
                Vector3 centre = WorldOrigin.ToScene(goal.X, store.GroundHeight[human] + 1.5f, goal.Y);
                store.Soccer.HumanShotAim = new Vector3(goal.X, centre.Y, goal.Y);
                store.Soccer.HumanShotRadius = SoccerAssist.ShotUncertainty(shotField, attacks, shotField.Centre,
                    store.Soccer.Settings.HumanShotErrorDegrees);
                Vector3 direction = new(forward.X, 0f, forward.Y);
                player.Camera!.GlobalPosition = centre - direction * 16f + Vector3.Up * 3f;
                player.Camera.LookAt(centre);
                blur._Process(1f / 60f);
                blur._Process(1f / 60f);
                store.Soccer.HumanHeld = 0.25f;
                for (int n = 0; n < 3; n++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                GetViewport().GetTexture().GetImage().SavePng(prefix + "-shot.png");
                store.Soccer.HumanInput = store.Soccer.HumanInput with { KickHeld = false };
                store.Soccer.HumanShotAim = null;
                Vector2 spot = store.Position[human] + (Vector2)WorldOrigin.Offset + forward * SoccerRestart.WaitingBehind;
                store.Soccer.Restart = new SoccerRestartState { Kind = SoccerRestartKind.KickIn, Team = mobs.HumanTeam,
                    Taker = store.Id[human], Spot = spot, Delivered = true, AimLoftDegrees = 30f };
                store.Heading[human] = MobBrain.HeadingTo(forward, 0f);
                Vector3 placed = WorldOrigin.ToScene(spot.X, store.GroundHeight[human] + PumpkinKicks.Radius, spot.Y);
                ball.GlobalPosition = placed;
                player.Camera.GlobalPosition = placed - direction * 9f + Vector3.Up * 5f;
                player.Camera.LookAt(placed + direction * 3f);
                blur._Process(1f / 60f);
                blur._Process(1f / 60f);
                hud._Process(0f);
                for (int n = 0; n < 3; n++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                GetViewport().GetTexture().GetImage().SavePng(prefix + "-restart.png");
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
            Input.ActionRelease(InputActions.SoccerShoot);
            RemoveChild(main);
            main.Free();
            Input.MouseMode = Input.MouseModeEnum.Visible;
        }
    }
}
