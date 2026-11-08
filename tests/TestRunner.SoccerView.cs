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

    [Test("Soccer view: shot scatter is small, never exceeds the correction cap, and does not react to the goalkeeper")]
    private static void SoccerViewShotNudge()
    {
        var settings = ExactSoccer();
        var field = new PlayingField(Vector2.Zero, 0.8f, 105f, 68f);
        (Vector2 line, Vector2 inward) = MobGoalie.GoalOf(field, 0);
        foreach (float degrees in new[] { -60f, -35f, 0f, 35f, 60f })
        {
            var situation = new SoccerSituation { Field = field, Attacks = 0, Ball = line + inward * 20f,
                Facing = (-inward).Rotated(Mathf.DegToRad(degrees)) };
            bool lowHelped = SoccerAssist.Shot(situation, settings, -3f, out Vector2 low);
            bool highHelped = SoccerAssist.Shot(situation, settings, 3f, out Vector2 high);
            Check(lowHelped && highHelped, "eligible nudge was missing");
            foreach (Vector2 aim in new[] { low, high })
                Check(MathF.Abs(situation.Facing.AngleTo(aim - situation.Ball)) <= Mathf.DegToRad(30f) + 1e-4f, "scatter exceeded the total correction cap");
            Check(low.DistanceTo(high) > 0.1f, "shot scatter did not affect the direction");
            Check(SoccerAssist.Shot(situation with { HasKeeper = true, Keeper = new SoccerPlayer(line, Vector2.Zero, 7f, 1.5f) }, settings, -3f, out Vector2 keeper)
                && keeper.DistanceTo(low) < 1e-4f, "goalkeeper position still selected a perfect corner");
        }
    }

    [Test("Soccer view: shot preview is stable and only releasing a shot draws its random offset")]
    private static void SoccerViewShotRelease()
    {
        (MobStore store, int human, KickablePumpkin original) = SoccerTapStore(SoccerField.Along);
        (Vector2 goal, Vector2 inward) = MobGoalie.GoalOf(SoccerField, SoccerTeams.Attacks(SoccerTeams.TeamOf(store.Kind[human])));
        Vector2 facing = (-inward).Rotated(Mathf.DegToRad(35f));
        store.Position[human] = goal + inward * 20f - SoccerOffset;
        store.Soccer.Dribbler = store.Id[human];
        store.Soccer.HumanInput = new(Vector2.Zero, MobBrain.HeadingTo(facing, 0f), 3f, true, false, Assisted: true);
        var ball = original with { Position = store.Position[human] + facing * 1.2f };
        uint rng = store.Rng[human];
        SoccerAssist.Preview(store, human, SoccerSenses(ball), ball);
        Vector2? preview = store.Soccer.HumanShotAim;
        SoccerAssist.Preview(store, human, SoccerSenses(ball), ball);
        Check(preview != null && preview == store.Soccer.HumanShotAim && store.Rng[human] == rng, "preview jittered or consumed randomness");
        Check(SoccerAssist.ReleaseShot(store, human, SoccerSenses(ball), ball.Position, out Vector2 released)
            && store.Rng[human] != rng && released.DistanceTo(preview!.Value) > 0.001f, "release did not apply the random shot offset");
        Check(MathF.Abs(facing.AngleTo(released - ball.Position - SoccerOffset)) <= Mathf.DegToRad(30f), "actual release exceeded the correction cap");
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
                for (int n = 0; n < 1200; n++)
                {
                    player.SoccerKeyboardProcess(store, 1f / 60f, true);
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
