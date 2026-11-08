using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace Meadow.Tests;

/// <summary>
/// End-to-end check of the real main scene, driven like a player would. By default it plays the soccer game
/// (the human's figure in its team): its run, jump, slide, tap pass, charged kick and the team switch in the
/// menu, and the steps that don't depend on the player's body (motes, motion blur, lighting presets, shading
/// views, the settings menu through its widgets, the tuning panel, the wind audio). With `--spectator` (the
/// legacy free camera: Death in the meadow) it checks the free player instead: walking, sprinting, jumping,
/// crouching and flying, footsteps, walking across a floating-origin shift, long teleports (also to negative
/// and very large coordinates) with bounded streaming, boulders, and stopping time.
/// Needs a display; the full check is two runs:
///
///     godot --path . res://tests/smoke_test.tscn -- --windowed
///     godot --path . res://tests/smoke_test.tscn -- --windowed --spectator
///
/// Run only some steps (the startup checks always run) with
///
///     godot --path . res://tests/smoke_test.tscn -- --windowed --only=pass,menu
///
/// See <see cref="Steps"/> for the names and which need `--spectator`; an unknown name, or one of the other
/// mode, is reported before anything runs. Prints frame-time percentiles while moving. Exits with 0 on
/// success, 1 on the first failure or when the watchdog fires.
/// </summary>
public partial class SmokeTest : Node
{
    private const double TimeoutSeconds = 180.0;

    private readonly List<double> _frameMs = new();
    private bool _recording;
    private bool _finished;

    private PlayerController _player = null!;
    private Terrain _terrain = null!;
    private Boulders _boulders = null!;
    private GrassField _grass = null!;
    private GrassField _flowers = null!;
    private TuningPanel _tuning = null!;
    private FloatingOrigin _origin = null!;
    private FootstepAudio _footsteps = null!;
    private SceneSettings _settings = null!;
    private SettingsMenu _menu = null!;
    private Hud _hud = null!;
    private PerfPanel _perf = null!;
    private DirectionalLight3D _sun = null!;
    private GpuParticles3D _motes = null!;
    private WindController _wind = null!;
    private WindAudio _windAudio = null!;
    private AppCommands _commands = null!;
    private Mobs _mobs = null!;
    private Pumpkins _pumpkins = null!;
    private Goals _goals = null!;
    /// <summary>`--spectator`: the free player (Death) instead of the soccer figure.</summary>
    private bool _spectator;

    public override async void _Ready()
    {
        PlayerSettings.Enabled = false; // never read or write the player's settings
        Node main = GD.Load<PackedScene>("res://scenes/main.tscn").Instantiate();
        AddChild(main);
        _player = main.GetNode<PlayerController>("Player");
        _player.KeyboardSoccerControls = false; // these existing soccer steps exercise the legacy mouse preset
        _terrain = main.GetNode<Terrain>("Terrain");
        _boulders = main.GetNode<Boulders>("Boulders");
        _grass = main.GetNode<GrassField>("Grass");
        _flowers = main.GetNode<GrassField>("Flowers");
        _origin = main.GetNode<FloatingOrigin>("FloatingOrigin");
        _footsteps = main.GetNode<FootstepAudio>("FootstepAudio");
        _settings = main.GetNode<SceneSettings>("SceneSettings");
        _menu = main.GetNode<SettingsMenu>("Hud/SettingsMenu");
        _tuning = main.GetNode<TuningPanel>("Hud/TuningPanel");
        _hud = main.GetNode<Hud>("Hud");
        _perf = main.GetNode<PerfPanel>("Hud/PerfPanel");
        _sun = main.GetNode<DirectionalLight3D>("Sun");
        _motes = main.GetNode<GpuParticles3D>("Player/Motes");
        _wind = main.GetNode<WindController>("Wind");
        _windAudio = main.GetNode<WindAudio>("WindAudio");
        _commands = main.GetNode<AppCommands>("Commands");
        _mobs = main.GetNode<Mobs>("Mobs");
        _pumpkins = main.GetNode<Pumpkins>("Mobs/Pumpkins");
        _goals = main.GetNode<Goals>("Goals");
        _spectator = CommandLine.Has("--spectator");

        // The test window may lose focus; don't let the menu pop up, and leave the cursor alone.
        _menu.PauseOnFocusLoss = false;
        Input.MouseMode = Input.MouseModeEnum.Visible;

        GetTree().CreateTimer(TimeoutSeconds).Timeout += () => Fail($"timed out after {TimeoutSeconds} s");

        try
        {
            await Run();
            _finished = true;
            GD.Print("SMOKE TEST PASSED");
            GetTree().Quit(0);
        }
        catch (Exception e)
        {
            Fail(e.Message);
        }
    }

    public override void _Process(double delta)
    {
        if (_recording)
            _frameMs.Add(delta * 1000.0);
    }

    private void Fail(string message)
    {
        if (_finished)
            return;
        _finished = true;
        GD.PrintErr("SMOKE TEST FAILED: " + message);
        GetTree().Quit(1);
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new Exception(message);
    }

    private async Task Seconds(double seconds) => await ToSignal(GetTree().CreateTimer(seconds), Timer.SignalName.Timeout);

    private async Task Frames(int count)
    {
        for (int i = 0; i < count; i++)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    private static void Step(string message) => GD.Print("  ok   " + message);

    private (double X, double Z) World => WorldOrigin.ToWorldPrecise(_player.GlobalPosition);

    // What the player stands on (the terrain or a boulder), asked as the player asks it.
    private float GroundHeight()
    {
        ((IGround)_player.Ground).TryGetHeight(_player.GlobalPosition + Vector3.Up * _player.StepHeight, out float height);
        return height;
    }

    private bool Grounded() => Mathf.Abs(_player.GlobalPosition.Y - GroundHeight()) < 0.02f;

    private static double Distance((double X, double Z) a, (double X, double Z) b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));

    private async Task Hold(double seconds, params StringName[] actions)
    {
        foreach (StringName action in actions)
            Input.ActionPress(action);
        await Seconds(seconds);
        foreach (StringName action in actions)
            Input.ActionRelease(action);
    }

    /// <summary>
    /// Steps by name, in run order, and whether they need `--spectator` (true: the free player, Death, which the
    /// meadow steps were written for) or play the soccer game (false, the default). Each restores what it changes,
    /// so any subset of one mode runs alone.
    /// </summary>
    private (string Name, bool Spectator, Func<Task> Run)[] Steps() => new (string, bool, Func<Task>)[]
    {
        ("motes", false, Motes),                  // drift with the wind, height, size uniform
        ("blur", false, MotionBlurWhileTurning),  // motion blur on turning, sharp when still
        ("movement", true, Movement),             // walk, sprint, jump, crouch, fly, footsteps
        ("origin", true, WalkAcrossOriginShift),  // floating-origin shift while walking
        ("teleports", true, Teleports),           // far teleports, bounded chunk streaming, terrain follows
        ("boulders", true, BoulderCollisions),    // tall boulders block, low ones are stepped onto
        ("lighting", false, LightingPresets),     // the sun position turns the sun, presets keep it
        ("shading", false, ShadingViews),         // P steps through the shading views, Shift+P back, Ctrl+P to the scene
        ("menu", false, Menu),                    // pause menu widgets
        ("tuning", false, TuningCursor),          // tuning panel cursor, number fields and Esc order
        ("audio", false, AudioSurvivesHitch),     // wind audio keeps playing through a main-thread hitch
        ("time", true, StopTime),                 // T freezes the world, the player still moves
        ("run", false, () => Playing(HumanRuns)),         // WASD runs the figure at 1.5 times an NPC's pace
        ("jump", false, () => Playing(HumanJumps)),       // Space jumps the figure and lands it
        ("slide", false, () => Playing(HumanSlides)),     // RMB slides it and it gets up
        ("pass", false, () => Playing(HumanTapPasses)),   // a tap of LMB passes to the team-mate in front
        ("kick", false, () => Playing(HumanChargedKicks)),// hold and release LMB: the kick's speed follows the charge
        ("team", false, TeamSwitch),                      // Esc → cogwheel → Match switches the team and back
        ("kidmenu", false, KidMenuStep),                  // the kids' menu: a team head restarts the match and closes the menu, arrow and Esc resume
    };

    private async Task Run()
    {
        var steps = Steps();
        string? only = CommandLine.Value("--only");
        if (only != null)
        {
            string[] names = only.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            string[] unknown = names.Where(n => !steps.Any(s => s.Name == n)).ToArray();
            Check(unknown.Length == 0, $"unknown step(s) {string.Join(", ", unknown)}; have {string.Join(", ", steps.Select(s => s.Name))}");
            string[] other = names.Where(n => steps.First(s => s.Name == n).Spectator != _spectator).ToArray();
            Check(other.Length == 0, _spectator
                ? $"step(s) {string.Join(", ", other)} play the soccer game: run them without --spectator"
                : $"step(s) {string.Join(", ", other)} need the free player: run them with --spectator");
            steps = steps.Where(s => names.Contains(s.Name)).ToArray();
        }
        else
        {
            GD.Print($"  skip {string.Join(", ", steps.Where(s => s.Spectator != _spectator).Select(s => s.Name))}: "
                + (_spectator ? "they play the soccer game, run without --spectator" : "they need the free player, run with --spectator"));
            steps = steps.Where(s => s.Spectator == _spectator).ToArray();
        }

        await Seconds(2.5);
        Check(Grounded(), "player must start on the ground");
        Check(_grass.ActiveChunkCount > 0, "grass must stream at startup");
        Check(_flowers.ActiveChunkCount > 0, "flowers must stream at startup");
        Check(WorldOrigin.Offset == Vector2I.Zero, "origin must start at zero");
        Check(_player.SoccerActive != _spectator, _spectator
            ? "with --spectator the player must be free (Death), not in the match"
            : "the player must play the soccer game: the human's figure in its team");
        Step($"startup: grounded, grass and flowers streaming, {(_spectator ? "the free player" : $"playing for team {_mobs.HumanTeam}")}");

        if (_spectator && steps.Length > 0)
            await LeaveThePitch();
        foreach (var (_, _, run) in steps)
            await run();
        ReportFrameTimes();
    }

    /// <summary>
    /// The free player starts on the centre spot, in the ball and among the players lining up: the meadow steps
    /// check the player and the world, not the match, so they start 80 m beyond a touchline, nobody in the way.
    /// </summary>
    private async Task LeaveThePitch()
    {
        PlayingField field = _goals.Field!;
        Vector2 at = field.Centre + field.Across * (0.5f * field.Width + 80f);
        _player.GlobalPosition = WorldOrigin.ToScene(at.X, WorldNoise.Height(at.X, at.Y), at.Y);
        await Seconds(2.0);
        Check(Grounded(), "the free player must stand on the ground off the pitch");
        Step("off the pitch: 80 m beyond the touchline, grounded");
    }

    private async Task Motes()
    {
        // Motes are born half a lifetime's drift upwind; only if they really ride
        // the wind does the cloud end up centred on the player instead.
        var bounds = _motes.CaptureAabb();
        Vector3 centre = _motes.GlobalTransform * (bounds.Position + bounds.Size * 0.5f) - _motes.GlobalPosition;
        float downwind = new Vector2(centre.X, centre.Z).Dot(_wind.Direction);
        var moteMaterial = (ShaderMaterial)_motes.ProcessMaterial;
        Variant drift = moteMaterial.GetShaderParameter("drift_speed");
        if (drift.VariantType == Variant.Type.Nil) // left at the shader default
            drift = RenderingServer.ShaderGetParameterDefault(moteMaterial.Shader.GetRid(), "drift_speed");
        float spawnOffset = (float)drift.AsDouble() * _wind.CurrentStrength * (float)_motes.Lifetime * 0.5f;
        Check(downwind > -spawnOffset * 0.5f, $"motes are not drifting with the wind (cloud centre {downwind:0.0} m downwind, born {spawnOffset:0.0} m upwind)");
        Step($"motes ride the wind: cloud centre {downwind:0.0} m downwind of the player (born {spawnOffset:0.0} m upwind)");
        float top = (_motes.GlobalTransform * bounds.End).Y - _player.GlobalPosition.Y;
        Check(top > 3.5f, $"motes must fill the air well above eye height (top {top:0.0} m above the player)");
        Step($"motes reach {top:0.0} m above the player");
        await MoteSizeShows(moteMaterial);
    }

    /// <summary>Mean absolute difference (0-255) between two frames' luminance.</summary>
    private static float FrameDifference(Image a, Image b)
    {
        a.Convert(Image.Format.L8);
        b.Convert(Image.Format.L8);
        byte[] pa = a.GetData(), pb = b.GetData();
        long sum = 0;
        for (int i = 0; i < pa.Length; i++)
            sum += Math.Abs(pa[i] - pb[i]);
        return sum / (float)pa.Length;
    }

    // As an input event, like a key press and release.
    private async Task Tap(StringName action)
    {
        Input.ParseInputEvent(new InputEventAction { Action = action, Pressed = true });
        await Frames(2);
        Input.ParseInputEvent(new InputEventAction { Action = action, Pressed = false });
        await Frames(1);
    }

    private Image Frame() => GetViewport().GetTexture().GetImage();

    // Timers stop with time (their default), so this step counts frames.
    private async Task StopTime()
    {
        Image moving = Frame();
        await Frames(30);
        float running = FrameDifference(moving, Frame());
        Check(running > 0.05f, $"the meadow must move while time runs (frame difference {running:0.000})");

        await Tap(InputActions.ToggleTimeFreeze);
        Check(GameTime.Frozen, "T must stop time");
        // The HUD runs on real time (the hint fades, toasts expire): compare the world only.
        _hud.Visible = false;
        await Frames(1);
        Image still = Frame();
        await Frames(30);
        float frozen = FrameDifference(still, Frame());
        _hud.Visible = true;
        Check(frozen < 0.01f, $"nothing may move while time stands still (frame difference {frozen:0.000})");

        var start = World;
        Input.ActionPress(InputActions.MoveForward);
        await Frames(60);
        Input.ActionRelease(InputActions.MoveForward);
        double walked = Distance(start, World);
        Check(walked > 1.0, $"the player must still walk while time stands still (walked {walked:0.0} m in 60 frames)");

        await Tap(InputActions.ToggleTimeFreeze);
        Check(!GameTime.Frozen, "T again must restart time");
        Step($"stop time: frame difference {running:0.00} running, {frozen:0.000} stopped; walked {walked:0.0} m while stopped");
    }

    /// <summary>Mean horizontal pixel difference in the lower half of the screen: fine detail.</summary>
    private float ScreenDetail()
    {
        Image image = GetViewport().GetTexture().GetImage();
        image.Convert(Image.Format.L8);
        byte[] pixels = image.GetData();
        int width = image.GetWidth(), height = image.GetHeight();
        double sum = 0;
        int count = 0;
        for (int y = height * 2 / 3; y < height - 60; y += 2)
        {
            for (int x = 1; x < width; x++)
            {
                sum += Math.Abs(pixels[y * width + x] - pixels[y * width + x - 1]);
                count++;
            }
        }
        return (float)(sum / Math.Max(count, 1));
    }

    /// <summary>Detail on screen after half a second of turning quickly (about 500 degrees/s).</summary>
    private async Task<float> DetailWhileTurning()
    {
        for (int i = 0; i < 30; i++)
        {
            _player.RotateY(8.6f * (float)GetProcessDeltaTime());
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        }
        return ScreenDetail();
    }

    /// <summary>Mean brightness of the upper half of the screen (sky and motes).</summary>
    private float SkyBrightness()
    {
        Image image = GetViewport().GetTexture().GetImage();
        image.Convert(Image.Format.L8);
        byte[] pixels = image.GetData();
        double sum = 0;
        for (int i = 0; i < pixels.Length / 2; i++)
            sum += pixels[i];
        return (float)(sum / (pixels.Length / 2));
    }

    /// <summary>Sky brightness averaged over a few frames (motes and clouds move).</summary>
    private async Task<float> MeanSkyBrightness()
    {
        await Frames(3);
        float sum = 0f;
        for (int i = 0; i < 5; i++)
        {
            await Frames(1);
            sum += SkyBrightness();
        }
        return sum / 5f;
    }

    /// <summary>The size uniform must reach the screen (particle billboards drop the
    /// particle's scale unless the draw material keeps it).</summary>
    private async Task MoteSizeShows(ShaderMaterial moteMaterial)
    {
        // Full opacity, so the motes stand out whatever the tuned alpha range;
        // it applies to new motes, so give the cloud a moment to renew.
        var saved = new[] { "size", "alpha_min", "alpha_max" }.ToDictionary(n => n, n => moteMaterial.GetShaderParameter(n));
        moteMaterial.SetShaderParameter("alpha_min", 1f);
        moteMaterial.SetShaderParameter("alpha_max", 1f);
        _motes.Restart();
        await Frames(30);
        moteMaterial.SetShaderParameter("size", 0.05f);
        float tiny = await MeanSkyBrightness();
        moteMaterial.SetShaderParameter("size", 5f);
        float large = await MeanSkyBrightness();
        foreach (var (name, value) in saved)
            moteMaterial.SetShaderParameter(name, value);
        _motes.Restart();
        Check(large > tiny + 1f, $"mote size must change the motes on screen (sky brightness {tiny:0.0} at size 0.05, {large:0.0} at size 5)");
        Step($"mote size shows: sky brightness {tiny:0.0} at size 0.05, {large:0.0} at size 5");
    }

    private async Task MotionBlurWhileTurning()
    {
        var blur = FindChild("MotionBlur", true, false) as Node3D;
        Check(blur != null && blur.Visible, "motion blur must be on by default");
        float still = ScreenDetail();
        float blurred = await DetailWhileTurning();
        blur!.Visible = false;
        float sharp = await DetailWhileTurning();
        blur.Visible = true;
        await Frames(2);
        Check(ScreenDetail() > still * 0.8f, "motion blur must leave a still view sharp");
        Check(blurred < sharp * 0.7f, $"turning with motion blur must blur the view (detail {blurred:0.0} vs {sharp:0.0} without)");
        Step($"motion blur: detail while turning {blurred / sharp:P0} of the unblurred view");
    }

    private async Task Movement()
    {
        _recording = true;
        int steps = _footsteps.StepsPlayed;
        var start = World;
        await Hold(2.0, InputActions.MoveForward);
        double walked = Distance(start, World);
        Check(walked > 0.6 * _player.WalkSpeed * 2.0 && walked < 1.1 * _player.WalkSpeed * 2.0, $"walked {walked:0.0} m in 2 s");
        Check(_footsteps.StepsPlayed - steps >= 3, $"only {_footsteps.StepsPlayed - steps} footsteps while walking");
        Step($"walk: {walked:0.0} m, {_footsteps.StepsPlayed - steps} footsteps");

        start = World;
        await Hold(2.0, InputActions.MoveForward, InputActions.Sprint);
        double sprinted = Distance(start, World);
        Check(sprinted > walked * 1.5, $"sprinted {sprinted:0.0} m vs walked {walked:0.0} m");
        Step($"sprint: {sprinted:0.0} m");
        await Seconds(0.6);

        steps = _footsteps.StepsPlayed;
        float ground = GroundHeight();
        // As an input event, like a key: "just pressed" then holds for the frame that handles it.
        Input.ParseInputEvent(new InputEventAction { Action = InputActions.Jump, Pressed = true });
        await Frames(3);
        Input.ParseInputEvent(new InputEventAction { Action = InputActions.Jump, Pressed = false });
        await Seconds(0.15);
        float lift = _player.GlobalPosition.Y - GroundHeight();
        Check(lift > 0.4f, $"jump rose only {lift:0.00} m (ground {ground:0.0})");
        await Seconds(1.0);
        Check(Grounded(), "must land after jumping");
        Check(_footsteps.StepsPlayed > steps, "landing must make a footstep");
        Step($"jump: {lift:0.00} m, landed");

        start = World;
        Input.ActionPress(InputActions.Crouch);
        await Seconds(0.6);
        float crouchedEye = _player.CurrentEyeHeight;
        await Hold(2.0, InputActions.MoveForward, InputActions.Sprint);
        double crouched = Distance(start, World);
        Input.ActionRelease(InputActions.Crouch);
        await Seconds(0.6);
        float crouchTarget = _player.EyeHeight * _player.CrouchEyeFraction;
        Check(Mathf.Abs(crouchedEye - crouchTarget) < 0.05f, $"crouched eyes at {crouchedEye:0.00} m, want {crouchTarget:0.00} m");
        Check(crouched < walked * 0.7, $"crouched {crouched:0.0} m (sprint held) vs walked {walked:0.0} m");
        Check(Mathf.Abs(_player.CurrentEyeHeight - _player.EyeHeight) < 0.05f, $"stood up only to {_player.CurrentEyeHeight:0.00} m");
        Step($"crouch: eyes at {crouchedEye:0.00} m, {crouched:0.0} m in 2 s, stood up");

        SettingsMenu.Trigger(InputActions.ToggleFly);
        await Frames(2);
        Check(_player.Flying, "F must toggle fly mode");
        await Hold(1.0, InputActions.Jump);
        float altitude = _player.GlobalPosition.Y - GroundHeight();
        Check(altitude > 3f, $"flew up only {altitude:0.0} m");
        SettingsMenu.Trigger(InputActions.ToggleFly);
        await Seconds(2.5);
        Check(!_player.Flying && Grounded(), "must fall back to the ground after flying");
        Step($"fly: rose {altitude:0.0} m, landed");
        _recording = false;
    }

    private async Task WalkAcrossOriginShift()
    {
        // Face -Z and start just short of the rebase distance.
        _player.Rotation = Vector3.Zero;
        Vector3 p = _player.GlobalPosition;
        _player.GlobalPosition = new Vector3(0f, p.Y, -(_origin.RebaseDistance - 8f));
        _player.GlobalPosition = _player.GlobalPosition with { Y = GroundHeight() };
        await Frames(3);

        int shifts = _origin.ShiftCount;
        var previous = World;
        double worst = 0;
        Input.ActionPress(InputActions.MoveForward);
        Input.ActionPress(InputActions.Sprint);
        for (int i = 0; i < 240; i++)
        {
            await Frames(1);
            var now = World;
            double moved = Distance(previous, now) / Math.Max(GetProcessDeltaTime(), 1e-3);
            worst = Math.Max(worst, moved);
            previous = now;
            Check(Grounded(), $"left the ground at frame {i} while crossing the shift");
        }
        Input.ActionRelease(InputActions.MoveForward);
        Input.ActionRelease(InputActions.Sprint);

        Check(_origin.ShiftCount > shifts, "walking past the rebase distance must shift the origin");
        Check(worst < _player.SprintSpeed * 1.5, $"the player jumped in the world: {worst:0.0} m/s at worst");
        Check(Mathf.Abs(_player.GlobalPosition.Z) < _origin.RebaseDistance, "player must be near the scene origin after the shift");
        Step($"origin shift while walking: offset {WorldOrigin.Offset}, top speed {worst:0.0} m/s, grounded throughout");
        await Seconds(1.0); // come to rest before teleporting
    }

    private async Task Teleports()
    {
        var destinations = new (double X, double Z)[] { (5000.5, -3000.25), (-12345.0, 8000.0), (100000.0, -100000.0), (-250000.0, 250000.0) };
        foreach (var (x, z) in destinations)
        {
            _player.GlobalPosition = WorldOrigin.ToScene(x, WorldNoise.Height((float)x, (float)z), z);
            await Seconds(1.0);

            Vector3 scene = _player.GlobalPosition;
            Check(Mathf.Abs(scene.X) <= _origin.RebaseDistance && Mathf.Abs(scene.Z) <= _origin.RebaseDistance,
                $"({x}, {z}): player still far from the scene origin at {scene}");
            Check(Distance(World, (x, z)) < 0.05, $"({x}, {z}): player drifted to {World}");
            Check(Grounded(), $"({x}, {z}): not on the ground");

            foreach (GrassField field in new[] { _grass, _flowers })
            {
                Check(field.ActiveChunkCount > 0 && field.ActiveChunkCount <= field.MaxChunkCount,
                    $"({x}, {z}): {field.Name} streams {field.ActiveChunkCount} chunks (bound {field.MaxChunkCount})");
                float reach = field.MaxDistance + field.ChunkSize * 1.5f;
                foreach (Vector2I cell in field.ActiveCells)
                {
                    Vector3 chunk = field.ChunkPosition(cell)!.Value;
                    Check(new Vector2(chunk.X - scene.X, chunk.Z - scene.Z).Length() <= reach,
                        $"({x}, {z}): {field.Name} chunk {cell} placed at {chunk}, far from the player");
                }
            }
            Check(new Vector2(_terrain.GlobalPosition.X - scene.X, _terrain.GlobalPosition.Z - scene.Z).Length() < 5f, "terrain must follow the player");
            Step($"teleport to ({x}, {z}): origin {WorldOrigin.Offset}, {_grass.ActiveChunkCount} grass chunks");
        }
    }

    private async Task BoulderCollisions()
    {
        // The default world has no boulders: place the former default density for this step.
        float perHectare = _boulders.PerHectare;
        _boulders.PerHectare = 30f;
        try
        {
            await Frames(2); // the rebuild runs in the next _Process
            await WalkIntoBoulders();
        }
        finally
        {
            _boulders.PerHectare = perHectare;
            await Frames(2);
        }
    }

    private async Task WalkIntoBoulders()
    {
        Check(_boulders.Count > 0, "no boulders around the player");
        Vector3 start = _player.GlobalPosition;
        float Rise(BoulderCollision.Placed b)
        {
            _terrain.TryGetHeight(b.Origin, out float ground);
            return _boulders.TopAt(b.Origin.X, b.Origin.Z) - ground;
        }
        // Nearest first, so the boulders are well inside the streamed range.
        var near = _boulders.Placed.OrderBy(b => b.Origin.DistanceSquaredTo(start)).ToList();
        BoulderCollision.Placed tall = near.FirstOrDefault(b => Rise(b) > 1.0f);
        BoulderCollision.Placed low = near.FirstOrDefault(b => Rise(b) is > 0.15f and < 0.35f && b.Size > 0.8f);
        Check(tall.Size > 0f && low.Size > 0f, "no tall and low boulder to test against");

        // Walk at the tall one along +x from 4 m away (yaw -90°: forward is +x).
        async Task<Vector3> WalkAt(BoulderCollision.Placed b, double seconds)
        {
            _player.Rotation = new Vector3(0f, -Mathf.Pi / 2f, 0f);
            Vector3 begin = b.Origin + new Vector3(-(b.Size + 1.5f), 0f, 0f);
            _terrain.TryGetHeight(begin, out float y);
            _player.GlobalPosition = begin with { Y = y };
            await Frames(3);
            float highest = float.NegativeInfinity;
            Input.ActionPress(InputActions.MoveForward);
            for (double t = 0; t < seconds; t += GetProcessDeltaTime())
            {
                await Frames(1);
                if (_player.GlobalPosition.X >= b.Origin.X - 0.1f && _player.GlobalPosition.X <= b.Origin.X + 0.1f)
                    highest = Mathf.Max(highest, _player.GlobalPosition.Y);
            }
            Input.ActionRelease(InputActions.MoveForward);
            await Seconds(0.3);
            return new Vector3(_player.GlobalPosition.X, highest, _player.GlobalPosition.Z);
        }

        Vector3 stopped = await WalkAt(tall, 2.0);
        Check(float.IsNegativeInfinity(_boulders.TopAt(stopped.X, stopped.Z)), $"walked into a boulder {Rise(tall):0.0} m high, to {stopped}");
        Check(stopped.X > tall.Origin.X - tall.Size - 1.2f, $"stopped at {stopped.X - tall.Origin.X:0.0} m, far short of the boulder");
        Check(Grounded(), "not on the ground next to the tall boulder");

        Vector3 crossed = await WalkAt(low, 2.5);
        float top = _boulders.TopAt(low.Origin.X, low.Origin.Z);
        Check(crossed.Y > top - 0.1f, $"walked through a boulder {Rise(low):0.00} m high instead of over it (at {crossed.Y:0.00}, its top {top:0.00})");
        Check(crossed.X > low.Origin.X + low.Size * 0.5f, $"stuck on the low boulder at {crossed.X - low.Origin.X:0.0} m");
        Step($"boulders: stopped {tall.Origin.X - stopped.X:0.0} m from a {Rise(tall):0.0} m one, walked over a {Rise(low):0.00} m one");

        _player.Rotation = Vector3.Zero;
        _player.GlobalPosition = start;
        await Seconds(4.0); // come to rest: the next step compares frames, and the grass near a teleport settles for a few seconds
    }

    private async Task LightingPresets()
    {
        float hours = _settings.SunHours;
        _settings.SunHours = 10f;
        await Frames(2);
        Vector3 expected = SolarPosition.Direction(10f, _settings.SunMonth, _settings.SunLatitude);
        Check(_sun.GlobalBasis.Z.DistanceTo(expected) < 1e-3f, "the sun position must turn the sun");
        _settings.ApplyLighting(1);
        await Frames(2);
        Check(_sun.GlobalBasis.Z.DistanceTo(expected) < 1e-3f, "a lighting preset must keep the sun where the position puts it");
        _settings.ApplyLighting(0);
        _settings.SunHours = hours;
        await Frames(2);
        Step("sun position turns the sun, presets keep it");
    }

    private static void PressKey(Key key, bool ctrl = false, bool shift = false)
    {
        foreach (bool pressed in new[] { true, false })
            Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = key, Keycode = key, CtrlPressed = ctrl, ShiftPressed = shift, Pressed = pressed });
    }

    private async Task ShadingViews()
    {
        ShadingView view = _commands.ShadingView;
        Camera3D camera = _player.Camera!;
        Shader grassShader = _grass.GrassMaterial!.Shader, terrainShader = _terrain.TerrainMaterial.Shader;
        Check(view.Current == 0 && camera.Environment == null, "starts in the scene view");
        PressKey(Key.P);
        PressKey(Key.P);
        await Frames(2);
        Check(view.Current == 2, $"two presses of P must reach the second view, got {view.Current}");
        string define = ShadingView.Views[2].Define!;
        Check(ShaderVariants.Has(_grass.GrassMaterial!.Shader, define) && ShaderVariants.Has(_terrain.TerrainMaterial.Shader, define), "grass and terrain must use the view's variant");
        Check(camera.Environment != null && (camera.CullMask & ShadingView.SceneryLayer) == 0, "a view has its own environment and hides the motes");
        PressKey(Key.P, shift: true);
        await Frames(2);
        Check(view.Current == 1, $"Shift+P must step back, got view {view.Current}");
        PressKey(Key.P, ctrl: true);
        await Frames(2);
        Check(view.Current == 0, $"Ctrl+P must go back to the scene, not step on (view {view.Current})");
        Check(_grass.GrassMaterial!.Shader == grassShader && _terrain.TerrainMaterial.Shader == terrainShader, "the scene view must restore the shaders");
        Check(camera.Environment == null && (camera.CullMask & ShadingView.SceneryLayer) != 0, "the scene view must restore the environment and the motes");
        Step("shading views: P steps, Shift+P back, Ctrl+P to the scene");
    }

    private T Widget<T>(string text) where T : Control
    {
        foreach (Node node in _menu.FindChildren("*", typeof(T).Name, true, false))
            if (node is T button && button is Button { Text: string label } && label.StartsWith(text, StringComparison.Ordinal))
                return button;
        foreach (Node node in _menu.FindChildren("*", "HBoxContainer", true, false))
            if (node.GetChild(0) is Label label && label.Text.StartsWith(text, StringComparison.Ordinal) && node.GetChild(1) is T widget)
                return widget;
        throw new Exception($"menu has no {typeof(T).Name} '{text}'");
    }

    private async Task TuningCursor()
    {
        SettingsMenu.Trigger(InputActions.ToggleTuning);
        await Frames(2);
        Check(_tuning.Visible && Input.MouseMode == Input.MouseModeEnum.Visible, "F7 must open the tuning panel with a free cursor");
        Check(_tuning.FindChildren("Flowers", "ScrollContainer", true, false).Count == 1, "the tuning panel needs a Flowers tab");

        // A click in the world (left of the panel) must not take the cursor away.
        var click = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = new Vector2(100f, 400f) };
        Input.ParseInputEvent(click);
        Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = click.Position });
        await Frames(2);
        Check(Input.MouseMode == Input.MouseModeEnum.Visible, "a click outside the tuning panel must keep the cursor");

        await TuningNumberEdit(click);
        await TuningPopups();
        await TuningWheel();

        // Esc closes the panel first (back to mouse look), then opens the menu.
        SettingsMenu.Trigger(InputActions.PauseMenu);
        await Frames(2);
        Check(!_tuning.Visible && !_menu.Visible, "Esc must close the tuning panel, not open the menu over it");
        Check(Input.MouseMode == Input.MouseModeEnum.Captured, "closing the tuning panel must give back mouse look");
        SettingsMenu.Trigger(InputActions.PauseMenu);
        await Frames(2);
        Check(_menu.Visible, "a second Esc must open the menu");
        Widget<Button>("Resume").EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(1);
        Input.MouseMode = Input.MouseModeEnum.Visible;
        Step("tuning panel: Flowers tab, keeps the cursor on outside clicks, typed numbers (Enter, Esc, click away), popups do not pause, the wheel scrolls past sliders, Esc closes it before the menu");
    }

    /// <summary>The wheel over a slider scrolls the page and leaves the value alone.</summary>
    private async Task TuningWheel()
    {
        HSlider slider = _tuning.FindChildren("*", "HSlider", true, false).OfType<HSlider>().First(s => s.IsVisibleInTree());
        ScrollContainer? scroll = null;
        for (Node? n = slider; n != null && scroll == null; n = n.GetParent())
            scroll = n as ScrollContainer;
        double value = slider.Value;
        int scrolled = scroll!.ScrollVertical;
        Vector2 at = slider.GetGlobalRect().GetCenter();
        Input.WarpMouse(at);
        for (int i = 0; i < 3; i++)
        {
            Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.WheelDown, Pressed = true, Position = at, GlobalPosition = at, Factor = 1f });
            Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.WheelDown, Pressed = false, Position = at, GlobalPosition = at, Factor = 1f });
        }
        await Frames(2);
        Check(slider.Value == value, $"the wheel over a slider must not change it ({value} -> {slider.Value})");
        Check(scroll.ScrollVertical > scrolled, "the wheel over a slider must scroll the page");
        scroll.ScrollVertical = scrolled;
    }

    /// <summary>The panel's popups (preset list, colour picker) must not count as the game losing focus.</summary>
    private async Task TuningPopups()
    {
        // The menu opens when a popup takes the focus while the OS window has none,
        // so these checks need the game focused. A `-- --windowed` run launched
        // from a terminal may not get the focus (Wayland won't let it take it).
        Window window = GetWindow();
        if (!DisplayServer.WindowIsFocused(window.GetWindowId()))
        {
            window.GrabFocus();
            await Frames(3);
        }
        if (!DisplayServer.WindowIsFocused(window.GetWindowId()))
        {
            GD.Print("  skip popups vs focus loss: the game window has no OS focus");
            return;
        }

        _menu.PauseOnFocusLoss = true;
        try
        {
            var presets = _tuning.FindChildren("*", "OptionButton", true, false).OfType<OptionButton>().First();
            presets.ShowPopup();
            await Frames(3);
            Check(!_menu.Visible, "opening the preset list must not open the menu");
            presets.GetPopup().Hide();
            await Frames(2);
            Check(!_menu.Visible, "closing the preset list must not open the menu");

            var picker = _tuning.FindChildren("*", "ColorPickerButton", true, false).OfType<ColorPickerButton>().First();
            picker.EmitSignal(BaseButton.SignalName.Pressed);
            await Frames(3);
            Check(!_menu.Visible, "opening a colour picker must not open the menu");
            picker.GetPopup().Hide();
            await Frames(2);
            Check(!_menu.Visible, "closing a colour picker must not open the menu");
        }
        finally
        {
            _menu.PauseOnFocusLoss = false;
            if (_menu.Visible)
                _menu.Close();
        }
    }

    /// <summary>A slider's number opens a field: Enter and a click elsewhere apply it, Esc discards it.</summary>
    private async Task TuningNumberEdit(InputEventMouseButton outsideClick)
    {
        Button readout = _tuning.FindChildren("*", "Button", true, false).OfType<Button>()
            .First(b => b.TooltipText == "Click to type a value" && b.IsVisibleInTree());
        Button reset = readout.GetParent().GetChildren().OfType<Button>().First(b => b.Text == "↺");

        async Task<LineEdit> Open()
        {
            readout.EmitSignal(BaseButton.SignalName.Pressed);
            await Frames(1);
            var edit = readout.GetParent().GetChildren().OfType<LineEdit>().FirstOrDefault();
            Check(edit != null && edit.HasFocus() && !readout.Visible, "clicking a slider's number must open a focused text field");
            return edit!;
        }

        LineEdit edit = await Open();
        edit.Text = "0,5";
        edit.EmitSignal(LineEdit.SignalName.TextSubmitted, edit.Text);
        await Frames(1);
        // The slider snaps to its step; the setting and the readout get the exact number.
        Check(readout.Visible && readout.Text == "0.5", $"Enter must apply the typed number (readout {readout.Text})");

        edit = await Open();
        edit.Text = "0.25";
        Input.ParseInputEvent(new InputEventKey { Keycode = Key.Escape, PhysicalKeycode = Key.Escape, Pressed = true });
        Input.ParseInputEvent(new InputEventKey { Keycode = Key.Escape, PhysicalKeycode = Key.Escape, Pressed = false });
        await Frames(2);
        Check(readout.Visible && readout.Text == "0.5", $"Esc must discard the typed number (readout {readout.Text})");
        Check(_tuning.Visible && !_menu.Visible, "Esc in the number field must leave the panel open and the menu shut");

        edit = await Open();
        edit.Text = "0.25";
        Input.ParseInputEvent(outsideClick);
        Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = outsideClick.Position });
        await Frames(2);
        Check(readout.Visible && readout.Text == "0.25", $"a click elsewhere must apply the typed number (readout {readout.Text})");

        reset.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(1);
    }

    /// <summary>A pressable control of the kids' menu by its node name ("Cogwheel", "Resume", "Exit", "TeamSkeletons", "TeamZombies").</summary>
    private Button KidButton(string name) => (Button)_menu.FindChild(name, true, false);

    /// <summary>Esc opens the kids' menu; its cogwheel opens the full one.</summary>
    private async Task OpenFullMenu()
    {
        SettingsMenu.Trigger(InputActions.PauseMenu);
        await Frames(2);
        Check(_menu.Visible, "Esc must open the menu");
        KidButton("Cogwheel").EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(1);
    }

    private async Task Menu()
    {
        await OpenFullMenu();
        Check(_menu.Visible && !_player.InputEnabled && Input.MouseMode == Input.MouseModeEnum.Visible, "Esc and the cogwheel must open the full menu, free the cursor and stop the controls");

        var start = World;
        await Hold(0.5, InputActions.MoveForward);
        Check(Distance(start, World) < 0.05, "the player must not walk while the menu is open");
        float windBefore = _wind.Strength;
        Widget<HSlider>("Wind").Value = windBefore + 0.5;
        Check(Mathf.IsEqualApprox(_wind.Strength, windBefore + 0.5f), "the menu's Wind slider must set the wind strength");
        _wind.Strength = windBefore;

        var toggles = new (string Label, Func<bool> State)[]
        {
            ("Stats overlay", () => _hud.Stats.Visible),
            ("Performance panel", () => _perf.Visible),
        };
        foreach (var (label, state) in toggles)
        {
            var check = Widget<CheckButton>(label);
            check.ButtonPressed = true;
            await Frames(2);
            Check(state(), $"menu '{label}' did not switch it on");
            check.ButtonPressed = false;
            await Frames(2);
            Check(!state(), $"menu '{label}' did not switch it off");
        }
        // The soccer figure never flies (PlayerController.SetFlying); the free player's flying is the movement step's.
        var fly = Widget<CheckButton>("Fly mode");
        fly.ButtonPressed = true;
        await Frames(2);
        Check(!_player.Flying, "menu 'Fly mode' must not lift the soccer figure off its feet");
        fly.ButtonPressed = false;
        await Frames(2);

        var grass = Widget<CheckButton>("Grass and flowers");
        grass.ButtonPressed = false;
        await Frames(2);
        Check(!_grass.Visible && !_flowers.Visible, "menu 'Grass and flowers' did not hide grass and flowers");
        grass.ButtonPressed = true;
        await Frames(2);
        Check(_grass.Visible && _flowers.Visible, "menu 'Grass and flowers' did not show them again");

        Viewport view = GetViewport();
        var antialiasing = new (string Label, int Index, Func<bool> State)[]
        {
            ("MSAA", 2, () => view.Msaa3D == Viewport.Msaa.Msaa4X),
            ("Screen-space AA", 2, () => view.ScreenSpaceAA == Viewport.ScreenSpaceAAEnum.Smaa),
            ("Render scale", 2, () => view.Scaling3DScale == 1.5f),
        };
        foreach (var (label, index, state) in antialiasing)
        {
            var option = Widget<OptionButton>(label);
            int before = option.Selected;
            option.Select(index);
            option.EmitSignal(OptionButton.SignalName.ItemSelected, index);
            await Frames(2);
            Check(state(), $"menu '{label}' item {index} did not apply");
            option.Select(before);
            option.EmitSignal(OptionButton.SignalName.ItemSelected, before);
        }
        Check(Antialiasing.IsProjectDefault(view), "the antialiasing options must restore the project's settings");

        Widget<Button>("Resume").EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(1);
        Check(!_menu.Visible && _player.InputEnabled, "Resume must close the menu and give back the controls");
        Input.MouseMode = Input.MouseModeEnum.Visible;
        Step("menu: opens through the cogwheel, blocks movement, sets the wind, toggles tools, no flying in the match, switches antialiasing, resumes");
    }

    private async Task AudioSurvivesHitch()
    {
        await Seconds(0.5);
        long before = _windAudio.Skips;
        System.Threading.Thread.Sleep(300); // a main-thread hitch, e.g. shader compilation
        await Seconds(0.5);
        long skipped = _windAudio.Skips - before;
        Check(skipped == 0, $"wind audio ran dry {skipped} times after a 300 ms main-thread hitch");
        Step("audio: no dropouts through a 300 ms main-thread hitch");
    }

    // --- The soccer game ------------------------------------------------------------------------------------------

    /// <summary>A soccer step with the mouse captured: the game reads the human's input only then
    /// (<see cref="PlayerController"/>'s SoccerProcess). Lets go of every key and the mouse afterwards.</summary>
    private async Task Playing(Func<Task> step)
    {
        Input.MouseMode = Input.MouseModeEnum.Captured;
        try
        {
            await step();
        }
        finally
        {
            foreach (StringName action in new[] { InputActions.MoveForward, InputActions.MoveBack, InputActions.MoveLeft,
                         InputActions.MoveRight, InputActions.Attack, InputActions.Dash, InputActions.Jump })
                Input.ActionRelease(action);
            Input.MouseMode = Input.MouseModeEnum.Visible;
        }
    }

    private MobStore Store => _mobs.Store!;

    /// <summary>The human's index in the store; it must be in the match, the view following it.</summary>
    private int Human()
    {
        int i = _mobs.Store is MobStore store ? SoccerDribble.IndexOf(store, store.Soccer.HumanId) : -1;
        Check(i >= 0 && _player.SoccerActive, "the human is not in the match");
        return i;
    }

    /// <summary>Mob <paramref name="i"/>'s feet (world XZ).</summary>
    private Vector2 WorldOf(int i) => WorldOrigin.ToWorld(Store.Position[i]);

    /// <summary>Where the view stands (world XZ): on the figure while it plays.</summary>
    private Vector2 ViewAt => WorldOrigin.ToWorld(_player.GlobalPosition);

    /// <summary>Turns the view to face <paramref name="heading"/> (<see cref="MobStore.Heading"/>'s angle); the figure turns after it.</summary>
    private void Face(float heading) => _player.Rotation = new Vector3(0f, heading + Mathf.Pi, 0f);

    private static float HeadingOf(Vector2 direction) => MobBrain.HeadingTo(direction, 0f);

    private int TeamOfHuman => SoccerTeams.TeamOf(Store.Kind[Human()]);

    // Waits (frame by frame) until the condition holds; fails with the message after `seconds`.
    private async Task Until(Func<bool> condition, double seconds, Func<string> message)
    {
        for (double t = 0; !condition(); t += GetProcessDeltaTime())
        {
            Check(t < seconds, message());
            await Frames(1);
        }
    }

    /// <summary>Waits for open play: no kick-off, restart or goalie holding the ball, so the human's kicks count.</summary>
    private Task OpenPlay() => Until(() => Store.Soccer is { Phase: SoccerPhase.Play, Restart.Active: false } match && match.Keeper == PumpkinKicks.NoHitter,
        40.0, () => $"no open play within 40 s (phase {Store.Soccer.Phase}, restart {Store.Soccer.Restart.Kind})");

    /// <summary>
    /// Moves the human (by hand, as the meadow steps teleport the player) to the spot of the field farthest from
    /// every opponent (a grid 15 % inside the lines), standing; the brain doesn't drive it, so it stays there.
    /// </summary>
    private Vector2 MoveHumanClear()
    {
        MobStore store = Store;
        int i = Human(), opponents = 1 - TeamOfHuman;
        PlayingField field = _goals.Field!;
        Vector2 best = WorldOf(i);
        float farthest = -1f;
        for (float u = 0.15f; u < 0.86f; u += 0.1f)
            for (float v = 0.15f; v < 0.86f; v += 0.1f)
            {
                Vector2 at = field.At(u, v);
                float nearest = float.PositiveInfinity;
                for (int j = 0; j < store.Count; j++)
                    if (SoccerTeams.TeamOf(store.Kind[j]) == opponents)
                        nearest = MathF.Min(nearest, WorldOf(j).DistanceTo(at));
                if (nearest > farthest)
                    (farthest, best) = (nearest, at);
            }
        store.Position[i] = best - (Vector2)WorldOrigin.Offset;
        store.Velocity[i] = Vector2.Zero;
        return best;
    }

    /// <summary>Puts the ball (still) on the pitch at <paramref name="at"/> (world XZ).</summary>
    private void PlaceBall(Vector2 at)
    {
        RigidBody3D body = _pumpkins.GetChildren().OfType<RigidBody3D>().First();
        float ground = PitchSurface.Current?.Level ?? GroundHeight();
        body.GlobalPosition = WorldOrigin.ToScene(at.X, ground + PumpkinKicks.Radius, at.Y);
        body.LinearVelocity = body.AngularVelocity = Vector3.Zero;
        body.Sleeping = false;
    }

    /// <summary>The first accepted kick of the human (<see cref="Pumpkins.SoccerKicked"/>) within 1.5 s of <paramref name="act"/>.</summary>
    private async Task<MobEvent> HumanKick(Func<Task> act)
    {
        MobEvent? kick = null;
        int human = Store.Soccer.HumanId;
        void OnKick(MobEvent e)
        {
            if (e.Mob == human)
                kick ??= e;
        }
        _pumpkins.SoccerKicked += OnKick;
        try
        {
            await act();
            await Until(() => kick != null, 1.5, () => "the human's kick never met the ball");
        }
        finally
        {
            _pumpkins.SoccerKicked -= OnKick;
        }
        return kick!.Value;
    }

    private async Task HumanRuns()
    {
        MobStore store = Store;
        SoccerSettings s = store.Soccer.Settings;
        int i = Human();
        // Toward its own goal: a kick-off holds it only out of the other half and the centre circle.
        Face(HeadingOf(MobGoalie.GoalOf(_goals.Field!, SoccerTeams.Defends(TeamOfHuman)).Line - WorldOf(i)));
        await Frames(2);
        Vector2 start = WorldOf(i);
        await Hold(2.0, InputActions.MoveForward);
        await Seconds(0.3); // stand, so the view has caught up with the figure
        float ran = WorldOf(i).DistanceTo(start);
        float npc = s.RunSpeed * store.Stats[i].PaceFactor(s) * 2f, expected = npc * s.PlayerSpeedFactor;
        Check(ran > 0.75f * expected && ran < 1.1f * expected,
            $"the figure ran {ran:0.0} m in 2 s, want about {expected:0.0} m ({s.PlayerSpeedFactor} times an NPC of its pace, {npc:0.0} m)");
        Check(ViewAt.DistanceTo(WorldOf(i)) < 0.1f, $"the view stands {ViewAt.DistanceTo(WorldOf(i)):0.00} m off the figure");
        Step($"run: {ran:0.0} m in 2 s ({expected:0.0} m expected, an NPC of its pace {npc:0.0} m), the view on the figure");
    }

    private async Task HumanJumps()
    {
        MobStore store = Store;
        int i = Human();
        float highest = 0f, viewHighest = 0f;
        await Tap(InputActions.Jump);
        for (double t = 0; t < 1.3; t += GetProcessDeltaTime())
        {
            highest = MathF.Max(highest, SoccerHeader.Lift(store, i));
            viewHighest = MathF.Max(viewHighest, _player.GlobalPosition.Y - store.GroundHeight[i]);
            await Frames(1);
        }
        float want = 0.5f * SoccerHeader.Height(store, i);
        Check(highest > want, $"Space lifted the figure only {highest:0.00} m (want over {want:0.00} m)");
        Check(viewHighest > want, $"the view rose only {viewHighest:0.00} m with the jump");
        Check(!SoccerHeader.Jumping(store, i) && SoccerHeader.Lift(store, i) == 0f, "the figure must land after its jump");
        Step($"jump: {highest:0.00} m, landed");
    }

    private async Task HumanSlides()
    {
        MobStore store = Store;
        int i = Human(), slides = store.Soccer.Slides;
        Vector2 from = WorldOf(i);
        await Tap(InputActions.Dash);
        await Until(() => store.Action[i] == MobAction.Slide, 0.5, () => $"RMB did not start a slide (action {store.Action[i]})");
        float far = 0f;
        await Until(() =>
        {
            far = MathF.Max(far, WorldOf(i).DistanceTo(from));
            return store.Action[i] != MobAction.Slide;
        }, 3.0, () => "the figure never got up from its slide");
        Check(store.Soccer.Slides == slides + 1, $"one slide, counted {store.Soccer.Slides - slides}");
        Check(far > 3f, $"the slide went only {far:0.0} m");
        Check(store.Action[i] is MobAction.Play or MobAction.Dribble, $"after the slide the figure must play on (action {store.Action[i]})");
        Step($"slide: {far:0.0} m, got up");
    }

    private async Task HumanTapPasses()
    {
        await OpenPlay();
        MobStore store = Store;
        SoccerSettings s = store.Soccer.Settings;
        int i = Human(), team = TeamOfHuman;
        PlayingField field = _goals.Field!;
        Vector2 at = MoveHumanClear();

        // A way with room 15 m on for a team-mate (no opponent within 6 m) and no other team-mate within 40° of it in
        // passing range, so the one put there is the only one the tap's ±35° cone can pick.
        int mate = -1;
        float heading = 0f, widest = 0f;
        Vector2 target = at;
        for (int k = 0; k < 36; k++)
        {
            float h = k * Mathf.Tau / 36f;
            Vector2 way = MobBrain.Forward(h), spot = at + way * 15f;
            if (!field.Contains(spot, 5f))
                continue;
            int nearest = -1;
            float gap = 180f, crowd = float.PositiveInfinity;
            for (int j = 0; j < store.Count; j++)
            {
                int other = SoccerTeams.TeamOf(store.Kind[j]);
                if (other == 1 - team)
                    crowd = MathF.Min(crowd, WorldOf(j).DistanceTo(spot));
                else if (other == team && j != i && store.Goal[j] < 0 && (nearest < 0 || WorldOf(j).DistanceTo(spot) < WorldOf(nearest).DistanceTo(spot)))
                    nearest = j;
            }
            if (nearest < 0 || crowd < 6f)
                continue;
            for (int j = 0; j < store.Count; j++)
            {
                Vector2 to = WorldOf(j) - at;
                if (SoccerTeams.TeamOf(store.Kind[j]) == team && j != i && j != nearest && to.Length() is > 4f and < 45f)
                    gap = MathF.Min(gap, Mathf.RadToDeg(MathF.Abs(way.AngleTo(to))));
            }
            if (gap > widest)
                (widest, heading, mate, target) = (gap, h, nearest, spot);
        }
        Check(mate >= 0 && widest > 40f, $"no way with room for a pass from the clear spot (widest gap {widest:0}°)");

        Face(heading);
        PlaceBall(at + MobBrain.Forward(heading) * s.DribbleAhead * store.Scale[i]);
        await Seconds(0.6); // the figure turns to the view and takes the ball
        int mateId = store.Id[mate];
        MobEvent kick = await HumanKick(async () =>
        {
            store.Position[mate] = target - (Vector2)WorldOrigin.Offset; // again: it ran back toward its spot meanwhile
            await Tap(InputActions.Attack);
        });
        Check(kick.Target == mateId, kick.Target < 0
            ? $"the tap kicked without a receiver (the weakest kick, {kick.Speed:0.0} m/s), not a pass to the team-mate 15 m in front"
            : $"the tap passed to mob {kick.Target}, not the team-mate in front ({mateId})");
        Step($"tap pass: a {kick.Kick} pass at {kick.Speed:0.0} m/s to the team-mate 15 m in front (no other within {widest:0}°)");
    }

    private async Task HumanChargedKicks()
    {
        SoccerSettings s = Store.Soccer.Settings;
        var (half, halfWant) = await ChargedKick(0.5 * s.ChargeSeconds);
        var (full, fullWant) = await ChargedKick(s.ChargeSeconds + 0.3);
        Check(full.Speed > half.Speed + 0.25f * (s.MaxKickSpeed - s.QuickKickSpeed),
            $"a full charge must kick much harder than half a charge ({full.Speed:0.0} vs {half.Speed:0.0} m/s)");
        Step($"charged kicks: half a charge {half.Speed:0.0} m/s ({halfWant}), full {full.Speed:0.0} m/s ({fullWant})");
    }

    /// <summary>
    /// Holds LMB for <paramref name="seconds"/> with the ball at the human's feet in open play, then lets go: the kick
    /// must leave at the charge's speed (<see cref="SoccerPlay.KickSpeed"/>) plus the human's run along it, give or take
    /// the frame the release lands in. Kicks across the pitch, away from the goals.
    /// </summary>
    private async Task<(MobEvent Kick, string Want)> ChargedKick(double seconds)
    {
        await OpenPlay();
        MobStore store = Store;
        SoccerSettings s = store.Soccer.Settings;
        int i = Human();
        PlayingField field = _goals.Field!;
        Vector2 at = MoveHumanClear();
        Vector2 way = (at - field.Centre).Dot(field.Across) > 0f ? -field.Across : field.Across;
        Face(HeadingOf(way));
        PlaceBall(at + way * s.DribbleAhead * store.Scale[i]);
        await Seconds(0.6);

        float charge = 0f, run = 0f;
        MobEvent kick = await HumanKick(async () =>
        {
            Input.ParseInputEvent(new InputEventAction { Action = InputActions.Attack, Pressed = true });
            await Seconds(seconds);
            charge = store.Charge[i];
            run = MathF.Max(0f, store.Velocity[i].Dot(way));
            Input.ParseInputEvent(new InputEventAction { Action = InputActions.Attack, Pressed = false });
        });
        // The release may land a frame or two after the charge was read.
        float low = SoccerPlay.ChargedSpeed(charge, s) + run;
        float high = SoccerPlay.ChargedSpeed(charge + 0.1f, s) + run;
        Check(kick.Target < 0, $"a {seconds:0.00} s hold must kick by its charge, not pass (receiver {kick.Target})");
        Check(kick.Speed > low - 0.5f && kick.Speed < high + 0.5f,
            $"a kick charged {charge:0.00} s left at {kick.Speed:0.0} m/s, want {low:0.0}–{high:0.0} m/s");
        return (kick, $"charged {charge:0.00} s: {low:0.0}–{high:0.0} m/s");
    }

    private async Task TeamSwitch()
    {
        int before = _mobs.HumanTeam, other = 1 - before;
        await PlayFor(other);
        // The new figure takes the input (backward: a kick-off never holds that way).
        Input.MouseMode = Input.MouseModeEnum.Captured;
        Vector2 from = WorldOf(Human());
        await Hold(0.5, InputActions.MoveBack);
        float moved = WorldOf(Human()).DistanceTo(from);
        Input.MouseMode = Input.MouseModeEnum.Visible;
        Check(moved > 2f, $"the new figure moved only {moved:0.0} m in 0.5 s under the input");
        await PlayFor(before);
        Step($"team switch: Esc → Match → team {other} and back to {before}, the new figure runs ({moved:0.0} m in 0.5 s)");
    }

    // Esc → cogwheel → Match → "Play for" the team, then Resume.
    private async Task PlayFor(int team)
    {
        await OpenFullMenu();
        var option = Widget<OptionButton>("Play for");
        Check(option.Selected == _mobs.HumanTeam, $"the menu shows team {option.Selected}, the human plays for {_mobs.HumanTeam}");
        option.Select(team);
        option.EmitSignal(OptionButton.SignalName.ItemSelected, team);
        await Frames(2);
        MobStore store = Store;
        int i = Human();
        Check(_mobs.HumanTeam == team && SoccerTeams.TeamOf(store.Kind[i]) == team && store.Role[i] == (int)SoccerRole.LeftCentreMid,
            $"'Play for' team {team} must put the human in that team's left central midfield (team {_mobs.HumanTeam}, kind {store.Kind[i]})");
        Check(ViewAt.DistanceTo(WorldOf(i)) < 0.5f, "the view must move to the new figure");
        Widget<Button>("Resume").EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(1);
        Check(!_menu.Visible && _player.InputEnabled, "Resume must close the menu and give back the controls");
        Input.MouseMode = Input.MouseModeEnum.Visible;
    }

    /// <summary>The kids' menu: Esc opens it, pressing a team's head starts a new match (score 0 : 0, kick-off, the human on that team) and closes the menu, the arrow resumes, Esc resumes, Esc in the cogwheel's menu goes back.</summary>
    private async Task KidMenuStep()
    {
        SettingsMenu.Trigger(InputActions.PauseMenu);
        await Frames(2);
        Check(_menu.Visible && !_player.InputEnabled && Input.MouseMode == Input.MouseModeEnum.Visible, "Esc must open the kids' menu, free the cursor and stop the controls");
        Check(KidButton("Resume").IsVisibleInTree(), "the kids' menu must show its buttons");

        int other = 1 - _mobs.HumanTeam;
        Store.Soccer.Score[0] = 2;
        Store.Soccer.Score[1] = 1;
        KidButton(other == 0 ? "TeamSkeletons" : "TeamZombies").EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(4);
        Check(_mobs.HumanTeam == other, $"picking team {other} must put the human on it (plays for {_mobs.HumanTeam})");
        Check(Store.Soccer.Score[0] == 0 && Store.Soccer.Score[1] == 0, "picking a team must reset the score to 0 : 0");
        Check(Store.Soccer.Phase == SoccerPhase.KickOff, "picking a team must start a kick-off");
        Check(!_menu.Visible && _player.InputEnabled, "picking a team must close the menu and give back the controls");

        SettingsMenu.Trigger(InputActions.PauseMenu);
        await Frames(2);
        Check(_menu.Visible, "Esc must open the kids' menu again");
        KidButton("Resume").EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(1);
        Check(!_menu.Visible && _player.InputEnabled, "the back arrow must close the menu and give back the controls");

        SettingsMenu.Trigger(InputActions.PauseMenu);
        await Frames(2);
        KidButton("Cogwheel").EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(1);
        SettingsMenu.Trigger(InputActions.PauseMenu);
        await Frames(2);
        Check(_menu.Visible && KidButton("Resume").IsVisibleInTree(), "Esc in the full menu must go back to the kids' menu");
        SettingsMenu.Trigger(InputActions.PauseMenu);
        await Frames(2);
        Check(!_menu.Visible && _player.InputEnabled, "Esc in the kids' menu must resume");
        Input.MouseMode = Input.MouseModeEnum.Visible;
        Step($"kids' menu: Esc opens it, pressing team {other}'s head restarts the match (score 0 : 0, kick-off) and closes the menu, the arrow and Esc resume, Esc leaves the cogwheel's menu for it");
    }

    private void ReportFrameTimes()
    {
        if (_frameMs.Count == 0)
            return;
        var sorted = _frameMs.OrderBy(v => v).ToList();
        double P(double q) => sorted[Math.Min(sorted.Count - 1, (int)(q * sorted.Count))];
        GD.Print($"  frame time while moving: median {P(0.5):0.00} ms, p95 {P(0.95):0.00} ms, p99 {P(0.99):0.00} ms, worst {sorted[^1]:0.00} ms ({sorted.Count} frames)");
    }
}
