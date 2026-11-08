using System;
using Godot;

namespace Meadow;

/// <summary>
/// Minimal overlay: a fading controls hint, an optional stats readout (F3),
/// the <see cref="Toasts"/> and the <see cref="Banner"/> (`--banner`).
/// Display only; the app commands (grass toggle, wind view, fullscreen,
/// screenshots) live in <see cref="AppCommands"/>.
/// </summary>
public partial class Hud : CanvasLayer
{
    [Export] public Label Hint { get; set; } = null!;
    [Export] public Label Stats { get; set; } = null!;
    [Export] public GrassField Grass { get; set; } = null!;
    [Export] public WindController Wind { get; set; } = null!;
    [Export] public float HintDuration { get; set; } = 8f;

    private double _time;
    private bool _soccerHint;
    private bool _keyboardHint;
    private Label? _matchStatus;
    private SoccerAimOverlay? _aimOverlay;

    public override void _Ready()
    {
        if (!NodeRefs.Validate(this))
            return;
        Stats.Visible = false;
        var toasts = new Toasts { Name = "Toasts" };
        AddChild(toasts);
        if (Banner.FromCommandLine() is Banner banner)
        {
            AddChild(banner);
            // Below the banner, which sits where the toasts start.
            toasts.OffsetTop += 80f;
        }
    }

    public override void _Process(double delta)
    {
        using var _ = FrameProfiler.Measure("HUD");

        _time += GameTime.Unscaled(delta);
        if (Grass.Target is PlayerController player && player.SoccerActive && player.SoccerMobs?.Store is MobStore store)
        {
            if (!_soccerHint || _keyboardHint != player.KeyboardSoccerControls)
            {
                _soccerHint = true;
                _keyboardHint = player.KeyboardSoccerControls;
                _time = 0f;
                Hint.Text = _keyboardHint
                    ? "WASD move · J pass / call for the ball · K shoot (hold for power) · L slide · Space jump/header\nCamera follows the ball; when you have it, the goal · Esc team & settings"
                    : "WASD move · tap LMB to pass, hold to charge and release to kick · RMB slide · mouse aim · Esc team & settings\nSpace jump/header · B ball debug view · F7 tuning · T stop time · F3 stats · F12 screenshot";
            }
            if (_aimOverlay == null)
            {
                _aimOverlay = new SoccerAimOverlay { Player = player, MouseFilter = Control.MouseFilterEnum.Ignore };
                AddChild(_aimOverlay);
            }
            _matchStatus ??= new Label { Position = new Vector2(20f, 20f), Theme = UiTheme.Menu };
            if (_matchStatus.GetParent() == null) AddChild(_matchStatus);
            string team = player.SoccerMobs.HumanTeam == 0 ? "Skeletons" : "Zombies";
            SoccerRestartState restart = store.Soccer.Restart;
            string instruction = restart.Active ? $" · {restart.Kind}: {(restart.Delivered ? "ready to kick" : restart.Kind == SoccerRestartKind.Centre ? "ghost returning the ball" : "the ball returns shortly")}" : "";
            if (restart.Active && restart.Taker == store.Soccer.HumanId) instruction += " · your restart";
            _matchStatus.Text = $"Your team: {team}{instruction}";
            if (player.KeyboardSoccerControls) _matchStatus.Text += "\nJ pass / call   K shoot   L slide   Space jump";
            if (store.Soccer.HumanCallLeft > 0f) _matchStatus.Text += "\nCalling for the ball";
        }

        float alpha = 1f - Mathf.Clamp(((float)_time - HintDuration) / 2f, 0f, 1f);
        Hint.Modulate = new Color(1f, 1f, 1f, alpha);
        Hint.Visible = alpha > 0f;

        if (Stats.Visible)
        {
            Stats.Text =
                $"{Engine.GetFramesPerSecond()} fps\n" +
                $"grass chunks: {Grass.ActiveChunkCount}\n" +
                $"grass instances: {Grass.ActiveBladeCount / 1000}k\n" +
                (Grass.GpuField?.DrawnBlades is int drawn and >= 0 ? $"grass drawn: {drawn / 1000}k (GPU culled)\n" : "") +
                $"wind: {Wind.CurrentStrength:0.00}  (F7 → Wind)" +
                PoseLine();
        }
    }

    // The camera's pose as start flags (PlayerController), to reproduce a view.
    private string PoseLine()
    {
        if (GetViewport().GetCamera3D() is not Camera3D camera)
            return "";
        var (x, z) = WorldOrigin.ToWorldPrecise(camera.GlobalPosition);
        Vector3 rotation = camera.GlobalRotation;
        return string.Format(System.Globalization.CultureInfo.InvariantCulture,
            "\npose: --pos={0:0.0},{1:0.0} --yaw={2:0} --pitch={3:0}",
            x, z, Mathf.RadToDeg(rotation.Y), Mathf.RadToDeg(rotation.X));
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event.IsActionPressed(InputActions.ToggleStats))
            Stats.Visible = !Stats.Visible;
    }
}

/// <summary>Screen-space rings stay legible above the grass. Both markers display the actual assisted plans.</summary>
public partial class SoccerAimOverlay : Control
{
    public PlayerController Player { get; set; } = null!;
    public override void _Process(double delta) => QueueRedraw();

    public override void _Draw()
    {
        if (!Player.KeyboardSoccerControls || !Player.InputEnabled || MouseCapture.CursorWanted
            || !Player.SoccerActive || Player.SoccerMobs?.Store is not MobStore store
            || GetViewport().GetCamera3D() is not Camera3D camera)
            return;
        SoccerMatch match = store.Soccer;
        int human = SoccerDribble.IndexOf(store, match.HumanId);
        if (human < 0) return;
        bool swinging = MobBrain.Swinging(store, human);
        int receiver = swinging ? store.KickAimMob[human] : match.HumanPassReceiver;
        int mate = SoccerDribble.IndexOf(store, receiver);
        if (mate >= 0 && !match.HumanInput.KickHeld)
        {
            Vector3 at = new(store.Position[mate].X, store.GroundHeight[mate] + 2.3f, store.Position[mate].Y);
            Marker(camera, at, UiTheme.Accent, "J  PASS", false);
        }
        Vector2? shot = match.HumanShotAim;
        if (swinging && receiver == PumpkinKicks.NoHitter)
            shot = WorldOrigin.ToWorld(store.KickAim[human]);
        if ((match.HumanInput.KickHeld || swinging) && shot is Vector2 aim)
        {
            Vector3 at = WorldOrigin.ToScene(aim.X, store.GroundHeight[human] + 0.5f, aim.Y);
            Marker(camera, at, new Color(0.5f, 1f, 0.65f), "K  SHOOT", true);
        }
        if (match.HumanInput.KickHeld)
        {
            Vector3 at = new(store.Position[human].X, store.GroundHeight[human] + 2.6f, store.Position[human].Y);
            if (!camera.IsPositionBehind(at))
            {
                Vector2 p = camera.UnprojectPosition(at);
                float power = SoccerPlay.StrengthOf(match.HumanHeld, match.Settings);
                DrawRect(new Rect2(p - new Vector2(34f, 4f), new Vector2(68f, 8f)), new Color(0f, 0f, 0f, 0.8f));
                DrawRect(new Rect2(p - new Vector2(32f, 2f), new Vector2(64f * power, 4f)), UiTheme.Accent);
            }
        }
    }

    private void Marker(Camera3D camera, Vector3 at, Color colour, string text, bool cross)
    {
        if (EdgeIndicator(camera, at, GetViewportRect(), out Vector2 edge, out Vector2 direction))
        {
            if (!cross) DrawEdgeArrow(edge, direction, colour, text);
            return;
        }
        Vector2 p = camera.UnprojectPosition(at);
        DrawCircle(p, 18f, new Color(0f, 0f, 0f, 0.55f));
        DrawArc(p, 16f, 0f, Mathf.Tau, 40, colour, 3f, true);
        if (cross)
        {
            DrawLine(p - Vector2.Right * 7f, p + Vector2.Right * 7f, colour, 2f, true);
            DrawLine(p - Vector2.Down * 7f, p + Vector2.Down * 7f, colour, 2f, true);
        }
        Font font = ThemeDB.FallbackFont;
        Vector2 label = p + new Vector2(-34f, -26f);
        DrawStringOutline(font, label, text, fontSize: 16, size: 5, modulate: Colors.Black);
        DrawString(font, label, text, fontSize: 16, modulate: colour);
    }

    internal static bool EdgeIndicator(Camera3D camera, Vector3 at, Rect2 viewport, out Vector2 position, out Vector2 direction)
    {
        Vector3 local = camera.GlobalTransform.AffineInverse() * at;
        Vector2 centre = viewport.GetCenter();
        Vector2 projected = local.Z < -0.01f ? camera.UnprojectPosition(at) : centre;
        if (local.Z < -0.01f && viewport.Grow(-36f).HasPoint(projected))
        {
            position = projected;
            direction = Vector2.Zero;
            return false;
        }
        // Behind-camera targets must keep their real left/right sign, rather than the mirrored perspective projection.
        direction = local.Z < -0.01f ? projected - centre : new Vector2(local.X, -local.Y);
        if (local.Z >= 0f && MathF.Abs(local.X) < 0.01f) direction = Vector2.Down;
        if (direction.LengthSquared() < 1e-6f) direction = Vector2.Down;
        direction = direction.Normalized();
        Vector2 half = new(MathF.Max(1f, viewport.Size.X * 0.5f - 44f), MathF.Max(1f, viewport.Size.Y * 0.5f - 112f));
        float scaleX = MathF.Abs(direction.X) > 1e-6f ? half.X / MathF.Abs(direction.X) : float.PositiveInfinity;
        float scaleY = MathF.Abs(direction.Y) > 1e-6f ? half.Y / MathF.Abs(direction.Y) : float.PositiveInfinity;
        position = centre + direction * MathF.Min(scaleX, scaleY);
        return true;
    }

    private void DrawEdgeArrow(Vector2 p, Vector2 direction, Color colour, string text)
    {
        Vector2 side = new(-direction.Y, direction.X);
        DrawCircle(p, 23f, new Color(0f, 0f, 0f, 0.65f));
        DrawColoredPolygon(new[] { p + direction * 18f, p - direction * 12f + side * 11f, p - direction * 12f - side * 11f }, colour);
        Font font = ThemeDB.FallbackFont;
        Vector2 label = p - direction * 48f + new Vector2(-30f, 5f);
        DrawStringOutline(font, label, text, fontSize: 16, size: 5, modulate: Colors.Black);
        DrawString(font, label, text, fontSize: 16, modulate: colour);
    }
}
