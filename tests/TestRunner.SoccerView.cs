using System;
using System.Threading.Tasks;
using Godot;

namespace Meadow.Tests;

public partial class TestRunner
{
    [Test("Soccer view: off-screen pass arrows preserve left and right, handle targets behind the camera, and stay inside the edges")]
    private void SoccerViewEdgeArrows()
    {
        var camera = new Camera3D { Fov = 72f };
        AddChild(camera);
        try
        {
            Rect2 rect = GetViewport().GetVisibleRect();
            foreach (float z in new[] { -2f, 0f, 2f })
            foreach (float x in new[] { -20f, 20f })
            {
                Check(SoccerAimOverlay.EdgeIndicator(camera, new Vector3(x, 0f, z), rect, out Vector2 p, out Vector2 direction), "off-screen mate had no arrow");
                Check(rect.Grow(-20f).HasPoint(p) && MathF.Sign(direction.X) == MathF.Sign(x), "arrow was outside the frame or pointed to the wrong side");
            }
            Check(!SoccerAimOverlay.EdgeIndicator(camera, new Vector3(0f, 0f, -10f), rect, out _, out _), "visible mate got an edge arrow");
            Check(SoccerAimOverlay.EdgeIndicator(camera, new Vector3(0f, 0f, 10f), rect, out _, out Vector2 behind)
                && behind.Y > 0f, "directly-behind target did not get a stable arrow");
        }
        finally { RemoveChild(camera); camera.Free(); }
    }

    [Test("Soccer view: goal context requires a ball in the attacking half and the player between ball and goal, for either team")]
    private static void SoccerViewContext()
    {
        var field = new PlayingField(new Vector2(1200f, -600f), 0.8f, 105f, 68f);
        foreach (int attacks in new[] { 0, 1 })
        {
            (Vector2 goal, Vector2 inward) = MobGoalie.GoalOf(field, attacks);
            Check(SoccerView.GoalContext(field, attacks, goal + inward * 15f, goal + inward * 30f), "eligible goal context was missed");
            Check(!SoccerView.GoalContext(field, attacks, goal + inward * 35f, goal + inward * 30f), "player behind the ball got goal context");
            Check(!SoccerView.GoalContext(field, attacks, goal + inward * 15f, goal + inward * 70f), "own-half ball got goal context");
        }
    }

    [Test("Soccer view: focus hysteresis rejects noisy boundaries and momentary changes before smoothing")]
    private static void SoccerViewFocusStability()
    {
        var field = new PlayingField(new Vector2(1200f, -600f), 0.8f, 105f, 68f);
        foreach (int attacks in new[] { 0, 1 })
        {
            (Vector2 goal, Vector2 inward) = MobGoalie.GoalOf(field, attacks);
            Vector2 ball = goal + inward * 30f;
            var focus = new SoccerViewFocus();
            Check(!focus.Update(field, attacks, goal + inward * 15f, ball, 0.1f), "one observation switched focus");
            Check(focus.Update(field, attacks, goal + inward * 15f, ball, 0.2f), "stable context never selected the goal");
            for (int n = 0; n < 120; n++)
                Check(focus.Update(field, attacks, ball + inward * (n % 2 == 0 ? -0.2f : 0.2f), ball, 1f / 60f),
                    "crossing the player/ball boundary chattered between subjects");
            Check(focus.Update(field, attacks, ball + inward * 5f, ball, 0.1f), "brief loss of context switched focus");
            Check(focus.Update(field, attacks, goal + inward * 15f, ball, 0.1f), "recovered context was lost");
            Check(!focus.Update(field, attacks, ball + inward * 5f, ball, 0.5f), "persistently invalid context was retained");
            focus.Reset();
            Check(!focus.Goal, "possession/restart reset retained stale goal focus");
        }
    }

    [Test("Soccer view: transition pullback fits the ball throughout the selected goal-facing orbit")]
    private static void SoccerViewTransition()
    {
        Vector3 eye = new(4f, 1.6f, -15f), ball = new(0f, 0.6f, -30f), goal = new(0f, 0.5f, 0f);
        foreach (float aspect in new[] { 16f / 9f, 9f / 16f })
        {
            Check(SoccerView.Frame(eye, ball, goal, Vector3.Right, 0.35f, 72f, aspect, out SoccerViewFrame frame), "no destination frame");
            float yaw = MobBrain.HeadingTo(new Vector2(ball.X - eye.X, ball.Z - eye.Z), 0f) + Mathf.Pi;
            float pitch = Mathf.DegToRad(-5f);
            float distance = SoccerView.TransitionDistance(eye, ball, yaw, pitch, frame, 0.35f, 72f, aspect, 1.5f);
            for (int n = 0; n <= 100; n++)
            {
                float t = n / 100f;
                Check(SoccerView.Fits(ball, eye, yaw + Mathf.AngleDifference(yaw, frame.Yaw) * t,
                    Mathf.Lerp(pitch, frame.Pitch, t), distance, 0.35f, 72f, aspect, 0.8f, 1.5f),
                    $"transition lost ball at {t:0.00}");
            }
        }
    }

    [Test("Soccer view: framing fits the ball and the entire goal across wide and narrow screens")]
    private static void SoccerViewFraming()
    {
        Vector3 eye = new(4f, 1.6f, -15f), ball = new(0f, 0.6f, -30f), goal = new(0f, 0.5f, 0f);
        foreach (float aspect in new[] { 16f / 9f, 4f / 3f, 9f / 16f })
        {
            Check(SoccerView.Frame(eye, ball, goal, Vector3.Right, 0.35f, 72f, aspect, out SoccerViewFrame frame), "could not frame both subjects");
            Check(frame.Distance > 7f && SoccerView.Fits(ball, eye, frame.Yaw, frame.Pitch, frame.Distance, 0.35f, 72f, aspect), "framing lost the ball");
            Check(SoccerView.Fits(goal + Vector3.Up * GoalLayout.Height, eye, frame.Yaw, frame.Pitch, frame.Distance, 0.35f, 72f, aspect), "framing cut off the crossbar");
        }
    }

    [Test("Soccer view: the timed target stays available with no nearby ball and never consumes RNG")]
    private static void SoccerViewShotRelease()
    {
        (MobStore store, int human, KickablePumpkin ball) = SoccerTapStore(SoccerField.Along);
        store.Soccer.HumanInput = new(Vector2.Zero, store.Heading[human], 3f, true, false, Assisted: true);
        uint rng = store.Rng[human];
        SoccerHuman.Step(store, human, SoccerSenses(ball with { Position = ball.Position + Vector2.One * 200f }), 0.2f, null);
        Vector3? preview = store.Soccer.HumanShotAim;
        SoccerAssist.Preview(store, human, SoccerSenses(ball), null);
        Check(preview != null && preview == store.Soccer.HumanShotAim && store.Rng[human] == rng,
            "pass preview removed the shot marker or changed its aim");
    }

    [Test("Soccer view: late player-follow updates cannot bypass camera smoothing or shake its world position")]
    private async Task SoccerCameraLateFollowSmooth()
    {
        Node main = GD.Load<PackedScene>("res://scenes/main.tscn").Instantiate();
        AddChild(main);
        try
        {
            var player = main.GetNode<PlayerController>("Player");
            var mobs = main.GetNode<Mobs>("Mobs");
            for (int n = 0; n < 12 && mobs.Store?.Count == 0; n++) await NextFrame();
            main.ProcessMode = ProcessModeEnum.Disabled;
            MobStore store = mobs.Store!;
            int h = SoccerDribble.IndexOf(store, store.Soccer.HumanId);
            for (int n = 0; n < 360; n++) player.SoccerKeyboardProcess(store, 1f / 60f, false);
            Vector3 cameraBefore = player.Camera!.GlobalPosition;
            store.Position[h] += Vector2.Right * 0.06f;
            player.FollowSoccer(store); // Mobs does this after the camera was already updated
            Check(player.Camera.GlobalPosition.DistanceTo(cameraBefore) < 1e-4f,
                "late player-follow moved the camera a second time");
            player.SoccerKeyboardProcess(store, 1f / 60f, false);
            float step = player.Camera.GlobalPosition.DistanceTo(cameraBefore);
            Check(step > 0f && step < 0.02f, $"camera snapped {step:0.0000} m instead of easing a 0.06 m move");
            for (int n = 0; n < 120; n++) player.SoccerKeyboardProcess(store, 1f / 60f, false);
            Check(MathF.Abs(player.Camera.GlobalPosition.X - cameraBefore.X - 0.06f) < 0.001f,
                "camera smoothing did not settle at the moving player's position");
        }
        finally { RemoveChild(main); main.Free(); Input.MouseMode = Input.MouseModeEnum.Visible; }
    }

    [Test("Soccer view: main-menu toggle controls the saved preset and the live camera keeps ball and goal visible")]
    private async Task SoccerViewLive()
    {
        Node main = GD.Load<PackedScene>("res://scenes/main.tscn").Instantiate();
        AddChild(main);
        try
        {
            var player = main.GetNode<PlayerController>("Player");
            var mobs = main.GetNode<Mobs>("Mobs");
            var menu = main.GetNode<SettingsMenu>("Hud/SettingsMenu");
            async Task Capture(string path)
            {
                // The scene is frozen for these stills; update camera history so the last simulated turn is not blurred forever.
                var blur = main.GetNode<MotionBlur>("Player/Head/Camera3D/MotionBlur");
                blur._Process(1f / 60f);
                blur._Process(1f / 60f);
                for (int n = 0; n < 4; n++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                using Image shot = GetViewport().GetTexture().GetImage();
                shot.SavePng(path);
            }
            for (int n = 0; n < 12 && mobs.Store?.Count == 0; n++) await NextFrame();
            Check(player.KeyboardSoccerControls, "new scheme was not enabled by default");
            menu.Open();
            var toggle = (CheckButton)menu.FindChild("KeyboardControls", true, false);
            Check(toggle.IsVisibleInTree() && toggle.ButtonPressed, "toggle was not available in the main menu");
            toggle.ButtonPressed = false;
            Check(!player.KeyboardSoccerControls, "main-menu toggle did not restore mouse controls");
            toggle.ButtonPressed = true;
            Check(player.KeyboardSoccerControls, "main-menu toggle did not restore keyboard controls");
            if (CommandLine.Value("--view-capture") is string menuPrefix)
            {
                Banner.HideForCapture();
                await Capture(menuPrefix + "-menu.png");
            }
            menu.Close();
            main.ProcessMode = ProcessModeEnum.Disabled;
            MobStore store = mobs.Store!;
            PlayingField field = main.GetNode<Goals>("Goals").Field!;
            var ball = main.GetNode<RigidBody3D>("Mobs/Pumpkins/Pumpkin0");
            ball.Freeze = true;
            foreach (int team in new[] { 0, 1 })
            {
                mobs.SelectHumanTeam(team);
                int human = SoccerDribble.IndexOf(store, store.Soccer.HumanId);
                (Vector2 goal, Vector2 inward) = MobGoalie.GoalOf(field, SoccerTeams.Attacks(team));
                Vector2 person = goal + inward * 15f + field.Across * 4f;
                Vector2 ballAt = goal + inward * 30f;
                store.Position[human] = person - (Vector2)WorldOrigin.Offset;
                store.Soccer.Phase = SoccerPhase.Play;
                store.Soccer.HumanStart = false;
                store.Soccer.Dribbler = PumpkinKicks.NoHitter;
                store.Soccer.Restart.Clear();
                ball.GlobalPosition = WorldOrigin.ToScene(ballAt.X, store.GroundHeight[human] + PumpkinKicks.Radius, ballAt.Y);
                player.FollowSoccer(store);
                player.Rotation = player.Rotation with { Y = MobBrain.HeadingTo(ballAt - person, 0f) + Mathf.Pi };
                Rect2 screen = GetViewport().GetVisibleRect().Grow(-12f);
                float goalYaw = MobBrain.HeadingTo(goal - person, 0f) + Mathf.Pi;
                float previousYawError = MathF.Abs(Mathf.AngleDifference(player.Rotation.Y, goalYaw));
                for (int n = 0; n < 1200; n++)
                {
                    player.SoccerKeyboardProcess(store, 1f / 60f, true);
                    float yawError = MathF.Abs(Mathf.AngleDifference(player.Rotation.Y, goalYaw));
                    Check(yawError <= previousYawError + 0.001f,
                        $"team {team}: camera reversed toward the ball at step {n}");
                    previousYawError = yawError;
                    Check(!player.Camera!.IsPositionBehind(ball.GlobalPosition) && screen.HasPoint(player.Camera.UnprojectPosition(ball.GlobalPosition)),
                        $"team {team}: camera lost the ball while framing goal at step {n}");
                }
                Vector3 goalAt = WorldOrigin.ToScene(goal.X, store.GroundHeight[human] + GoalLayout.Height, goal.Y);
                Check(!player.Camera!.IsPositionBehind(goalAt) && screen.HasPoint(player.Camera.UnprojectPosition(goalAt)), "goal was still outside the live camera");
                Check(MobBrain.Forward(player.Heading).Dot((goal - person).Normalized()) > 0.98f, "context view did not face the attacking goal");
                if (CommandLine.Value("--view-capture") is string prefix && team == 1)
                {
                    mobs._Process(0f);
                    var hud = main.GetNode<Hud>("Hud");
                    hud.ProcessMode = ProcessModeEnum.Always;
                    await Capture(prefix + "-framing.png");
                    int mate = -1;
                    for (int j = 0; j < store.Count; j++)
                        if (j != human && store.Goal[j] < 0 && SoccerTeams.TeamOf(store.Kind[j]) == team) { mate = j; break; }
                    store.Position[mate] = store.Position[human] - MobBrain.Forward(player.Heading) * 65f + field.Across * 35f;
                    store.Soccer.HumanPassReceiver = store.Id[mate];
                    mobs._Process(0f);
                    await Capture(prefix + "-arrow.png");
                }
            }
        }
        finally { RemoveChild(main); main.Free(); Input.MouseMode = Input.MouseModeEnum.Visible; }
    }
}
