using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace Meadow.Tests;

/// <summary>
/// End-to-end check of the real main scene, driven like a player would:
/// input actions for walking, sprinting, jumping and flying, footsteps,
/// walking across a floating-origin shift, long teleports (also to negative
/// and very large coordinates) with bounded streaming, every lighting
/// preset, the settings menu through its widgets, the tuning panel,
/// motes, motion blur and the wind audio.
/// Needs a display:
///
///     godot --path . res://tests/smoke_test.tscn
///
/// Run only some steps (the startup checks always run) with
///
///     godot --path . res://tests/smoke_test.tscn -- --only=teleports,menu
///
/// See <see cref="Steps"/> for the names. Prints frame-time percentiles while
/// moving. Exits with 0 on success, 1 on the first failure or when the
/// watchdog fires.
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
    private GameTuningPanel _tuning = null!;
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

    public override async void _Ready()
    {
        PlayerSettings.Enabled = false; // never read or write the player's settings
        Node main = GD.Load<PackedScene>("res://scenes/main.tscn").Instantiate();
        AddChild(main);
        _player = main.GetNode<PlayerController>("Player");
        _terrain = main.GetNode<Terrain>("Terrain");
        _boulders = main.GetNode<Boulders>("Boulders");
        _grass = main.GetNode<GrassField>("Grass");
        _flowers = main.GetNode<GrassField>("Flowers");
        _origin = main.GetNode<FloatingOrigin>("FloatingOrigin");
        _footsteps = main.GetNode<FootstepAudio>("FootstepAudio");
        _settings = main.GetNode<SceneSettings>("SceneSettings");
        _menu = main.GetNode<SettingsMenu>("Hud/SettingsMenu");
        _tuning = main.GetNode<GameTuningPanel>("Hud/TuningPanel");
        _hud = main.GetNode<Hud>("Hud");
        _perf = main.GetNode<PerfPanel>("Hud/PerfPanel");
        _sun = main.GetNode<DirectionalLight3D>("Sun");
        _motes = main.GetNode<GpuParticles3D>("Player/Motes");
        _wind = main.GetNode<WindController>("Wind");
        _windAudio = main.GetNode<WindAudio>("WindAudio");
        _commands = main.GetNode<AppCommands>("Commands");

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

    /// <summary>Steps by name, in run order. Each restores what it changes, so any subset runs alone.</summary>
    private (string Name, Func<Task> Run)[] Steps() => new (string, Func<Task>)[]
    {
        ("glow", GlowThroughClouds),       // no disk or glow of the sun or moon through a dense cloud; first, while the clouds stand still
        ("motes", Motes),                  // drift with the wind, height, size uniform
        ("blur", MotionBlurWhileTurning),  // motion blur on turning, sharp when still
        ("movement", Movement),            // walk, sprint, jump, crouch, fly, footsteps
        ("origin", WalkAcrossOriginShift), // floating-origin shift while walking
        ("teleports", Teleports),          // far teleports, bounded chunk streaming, terrain follows
        ("boulders", BoulderCollisions),   // tall boulders block, low ones are stepped onto
        ("lighting", LightingPresets),     // the sun position turns the sun, presets keep it
        ("shading", ShadingViews),         // P steps through the shading views, Shift+P back, Ctrl+P to the scene
        ("menu", Menu),                    // pause menu widgets
        ("tuning", TuningCursor),          // tuning panel cursor, number fields and Esc order
        ("audio", AudioSurvivesHitch),     // wind audio keeps playing through a main-thread hitch
        ("time", StopTime),                // T lights the torch, Ctrl+T stops the sun, Shift+T freezes the world, the player still moves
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
            steps = steps.Where(s => names.Contains(s.Name)).ToArray();
        }

        // The clouds don't move until `glow` has run (first), so it finds the same clouds in front of the sun and moon every time.
        var clouds = _settings.GetParent().GetNode<Clouds>("Clouds").Volumetric3;
        var (drift, morph) = (clouds.DriftBase, clouds.MorphBase);
        (clouds.DriftBase, clouds.MorphBase) = (0f, 0f);
        await Seconds(2.5);
        Check(Grounded(), "player must start on the ground");
        Check(_grass.ActiveChunkCount > 0, "grass must stream at startup");
        Check(_flowers.ActiveChunkCount > 0, "flowers must stream at startup");
        Check(WorldOrigin.Offset == Vector2I.Zero, "origin must start at zero");
        Step("startup: grounded, grass and flowers streaming");

        foreach (var (name, run) in steps)
        {
            if (name != "glow")
                (clouds.DriftBase, clouds.MorphBase) = (drift, morph);
            await run();
        }
        ReportFrameTimes();
    }

    private async Task Motes()
    {
        // Motes are off by default (hidden in main.tscn); show them for this check.
        _motes.Visible = true;
        _motes.Restart();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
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

    /// <summary>A real key, so the modifiers count.</summary>
    private async Task Press(Key key, bool shift = false, bool ctrl = false)
    {
        Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = key, ShiftPressed = shift, CtrlPressed = ctrl, Pressed = true });
        await Frames(2);
        Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = key, ShiftPressed = shift, CtrlPressed = ctrl, Pressed = false });
        await Frames(1);
    }

    private Image Frame() => GetViewport().GetTexture().GetImage();

    /// <summary>An opaque cloud in front of the sun or the moon hides it, disk and glow: the picture there is no brighter
    /// than the same cloud 8 to 12 degrees beside it, and the same without the disk. Skies picked for an even cloud there.</summary>
    private async Task GlowThroughClouds()
    {
        var clouds = _settings.GetParent().GetNode<Clouds>("Clouds").Volumetric3;
        var sky = (ShaderMaterial)_settings.WorldEnvironment.Environment.Sky.SkyMaterial;
        var was = (_settings.SunHours, _settings.SunMonth, _settings.SunLatitude, _settings.MoonAge, _settings.DayLength,
            clouds.Seed, clouds.DriftBase, _player.Rotation, Head: _player.Head.Rotation);
        Variant coverage = clouds.Get(VolumetricClouds3.CoverageKey);
        _hud.Visible = false;
        clouds.DriftBase = 0f; // the cloud stays in front
        _settings.DayLength = 0f;
        var report = new List<string>();
        // The last: a low moon behind a dense cloud that lets under 1 % through, which still showed the disk
        // (docs/visual/2026-12-23-disks-through-clouds). The cloud beside it is uneven, so only the disk counts.
        foreach (var (name, hours, month, seed, cover, even, disk) in new[]
                 {
                     ("sun", 17f, 6f, 542, 0.65f, true, "sun_disk_brightness"), ("moon", 19.5f, 12f, 2, 0.65f, true, "moon_disk_max"),
                     ("low moon", 22.3f, 6f, 29, 0.45f, false, "moon_disk_max"),
                 })
        {
            (_settings.SunHours, _settings.SunMonth, _settings.SunLatitude, _settings.MoonAge) = (hours, month, 52f, SkyEphemeris.FullMoonAge);
            clouds.Set(VolumetricClouds3.CoverageKey, cover);
            clouds.Seed = seed;
            await Frames(3);
            Vector3 toward = (name == "sun" ? NightSky.SunDirection : AtmosphereLuts.CurrentMoon).Normalized();
            _player.Rotation = new Vector3(0f, Mathf.Atan2(-toward.X, -toward.Z), 0f);
            _player.Head.Rotation = new Vector3(Mathf.Asin(toward.Y), 0f, 0f);
            await Frames(150); // the clouds' history
            Image shown = Frame();
            Variant intensity = sky.GetShaderParameter(disk);
            sky.SetShaderParameter(disk, 1e-6f);
            await Frames(5);
            Image without = Frame();
            sky.SetShaderParameter(disk, intensity);
            float middle = Around(shown, toward, 0f, 2f), beside = Around(shown, toward, 8f, 12f), noDisk = Around(without, toward, 0f, 2f);
            report.Add($"{name} {middle:0.0} against {beside:0.0} beside it, {noDisk:0.0} without its disk");
            Check(!even || middle < beside * 1.1f, $"the {name} glows through an opaque cloud: brightness {middle:0.0}, {beside:0.0} beside it");
            Check(Mathf.Abs(middle - noDisk) < 0.5f, $"the {name}'s disk shows through an opaque cloud: {middle:0.0}, {noDisk:0.0} without it");
        }
        (_settings.SunHours, _settings.SunMonth, _settings.SunLatitude, _settings.MoonAge, _settings.DayLength,
            clouds.Seed, clouds.DriftBase, _player.Rotation, _player.Head.Rotation) = was;
        clouds.Set(VolumetricClouds3.CoverageKey, coverage);
        _hud.Visible = true;
        await Frames(100);
        Step($"no glow through opaque clouds: {string.Join("; ", report)}");
    }

    /// <summary>Mean brightness (0-255) of the picture between two angles (degrees) from a direction near its middle.</summary>
    private float Around(Image image, Vector3 toward, float from, float to)
    {
        Camera3D camera = GetViewport().GetCamera3D();
        Vector2 centre = camera.UnprojectPosition(camera.GlobalPosition + toward * 100f) * image.GetSize() / GetViewport().GetVisibleRect().Size;
        float perRadian = image.GetHeight() * 0.5f / Mathf.Tan(Mathf.DegToRad(camera.Fov) * 0.5f);
        float inner = perRadian * Mathf.Tan(Mathf.DegToRad(from)), outer = perRadian * Mathf.Tan(Mathf.DegToRad(to));
        double sum = 0;
        int count = 0;
        for (int y = Mathf.Max(0, (int)(centre.Y - outer)); y < Mathf.Min(image.GetHeight(), centre.Y + outer); y++)
            for (int x = Mathf.Max(0, (int)(centre.X - outer)); x < Mathf.Min(image.GetWidth(), centre.X + outer); x++)
                if (new Vector2(x + 0.5f, y + 0.5f).DistanceTo(centre) is var d && d >= inner && d < outer)
                {
                    sum += image.GetPixel(x, y).Luminance * 255f;
                    count++;
                }
        return (float)(sum / count);
    }

    // Timers stop with time (their default), so this step counts frames.
    private async Task StopTime()
    {
        // A running day (1 min per day: 0.4 h per second) moves the sun; Ctrl+T and Shift+T stop it below.
        // A weather or preset change (as the lighting step's) blends on in real time, frozen or not: let it end.
        while (_settings.AirBlending)
            await Frames(1);
        float dayLength = _settings.DayLength, startHours = _settings.SunHours;
        _settings.DayLength = 1f;
        Image moving = Frame();
        await Frames(30);
        float running = FrameDifference(moving, Frame());
        Check(running > 0.05f, $"the meadow must move while time runs (frame difference {running:0.000})");
        Check(_settings.SunHours != startHours, $"the day must run with a day length set (still {startHours:0.000} h)");

        // Ctrl+T, as the real key: the sun stands still, clouds and grass go on.
        await Press(Key.T, ctrl: true);
        Check(_settings.DayStopped && !GameTime.Frozen, "Ctrl+T must stop the day and nothing else");
        await Frames(64); // the light settles, so what still changes is wind and clouds
        float stoppedHours = _settings.SunHours;
        Vector3 toLight = AtmosphereLuts.CurrentSun;
        _hud.Visible = false;
        Vector3 pitch = _player.Head.Rotation;
        _player.Head.Rotation = new Vector3(0.9f, 0f, 0f); // nothing but sky: the clouds alone
        await Frames(64);
        Image sky = Frame();
        await Frames(60);
        float clouds = FrameDifference(sky, Frame());
        _player.Head.Rotation = pitch;
        await Frames(4);
        moving = Frame();
        await Frames(30);
        float meadow = FrameDifference(moving, Frame());
        _hud.Visible = true;
        Check(_settings.SunHours == stoppedHours && AtmosphereLuts.CurrentSun == toLight, $"Ctrl+T must stop the sun ({stoppedHours:0.000} h -> {_settings.SunHours:0.000} h)");
        Check(clouds > 0.05f && meadow > 0.05f, $"clouds and grass must go on after Ctrl+T (frame difference {clouds:0.000} and {meadow:0.000})");
        await Press(Key.T, ctrl: true);
        await Frames(10);
        Check(!_settings.DayStopped && _settings.SunHours != stoppedHours, "Ctrl+T again must let the day run on");
        // Nothing to stop at day length 0; and a day given a length runs, whatever Ctrl+T did before.
        _settings.DayLength = 0f;
        await Press(Key.T, ctrl: true);
        Check(!_settings.DayStopped, "Ctrl+T with the day length at stop must leave no stop behind");
        _settings.DayLength = 1f;
        await Press(Key.T, ctrl: true);
        _settings.DayLength = 0f;
        _settings.DayLength = 1f;
        Check(!_settings.DayStopped, "a day set going again by its length must run");

        // T alone: the torch, and nothing of the time.
        var torch = _player.GetNode<Torch>("Torch");
        bool lit = torch.Visible;
        await Press(Key.T);
        Check(torch.Visible != lit && !_settings.DayStopped && !GameTime.Frozen, "T must light the torch and stop nothing");
        await Press(Key.T);
        Check(torch.Visible == lit, "T again must put it out");

        await Press(Key.T, shift: true);
        Check(GameTime.Frozen && !_settings.DayStopped, "Shift+T must freeze everything, and not be taken for Ctrl+T");
        Check(torch.Visible == lit, "Shift+T is not taken for T");
        // The HUD runs on real time (the hint fades, toasts expire): compare the world only.
        _hud.Visible = false;
        // The sky's slow refreshes (the clouds' panorama every 32 frames, blended between its last two
        // renders) still catch up with the sun's last step: let them, then nothing may change.
        await Frames(64);
        Image still = Frame();
        float frozenHours = _settings.SunHours;
        await Frames(30);
        float frozen = FrameDifference(still, Frame());
        Check(_settings.SunHours == frozenHours, $"Shift+T must stop the day ({frozenHours:0.000} h -> {_settings.SunHours:0.000} h)");
        _hud.Visible = true;
        Check(frozen < 0.01f, $"nothing may move while time stands still (frame difference {frozen:0.000})");

        await LightChangesWhileStopped();

        var start = World;
        Input.ActionPress(InputActions.MoveForward);
        await Frames(60);
        Input.ActionRelease(InputActions.MoveForward);
        double walked = Distance(start, World);
        Check(walked > 1.0, $"the player must still walk while time stands still (walked {walked:0.0} m in 60 frames)");

        await Press(Key.T, shift: true);
        Check(!GameTime.Frozen, "Shift+T again must restart time");
        _settings.DayLength = dayLength;
        _settings.SunHours = startHours;
        Step($"stop time: frame difference {running:0.00} running, clouds {clouds:0.00} and meadow {meadow:0.00} with the sun stopped, {frozen:0.000} all frozen; walked {walked:0.0} m while frozen");
    }

    /// <summary>A light changed while time is stopped (F7) must reach the clouds, whose history is held then: the same
    /// image as after a look away and back, which starts their history anew.</summary>
    private async Task LightChangesWhileStopped()
    {
        float hours = _settings.SunHours, moon = _settings.MoonAge;
        _hud.Visible = false; // its hint and toasts run on
        (_settings.SunHours, _settings.MoonAge) = (23f, 0f);
        await Frames(100);
        Image changed = Frame();
        Vector3 facing = _player.Rotation;
        _player.Rotation = facing with { Y = facing.Y + Mathf.Pi };
        await Frames(3);
        _player.Rotation = facing;
        await Frames(100);
        float left = FrameDifference(changed, Frame());
        (_settings.SunHours, _settings.MoonAge) = (hours, moon);
        _hud.Visible = true;
        await Frames(100);
        Check(left < 0.5f, $"night set while time stands still must reach the clouds (frame difference {left:0.00} to a fresh history)");
        Step($"stop time: a light change still reaches the clouds (frame difference {left:0.00} to a fresh history)");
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
        await FlyAboveTheClouds();
        SettingsMenu.Trigger(InputActions.ToggleFly);
        await Seconds(2.5);
        Check(!_player.Flying && Grounded(), "must fall back to the ground after flying");
        Step($"fly: rose {altitude:0.0} m, landed");
        _recording = false;
    }

    /// <summary>The wheel's top speed: above the clouds in 3 s, then fast and level over many origin shifts, and back.</summary>
    private async Task FlyAboveTheClouds()
    {
        void Wheel(MouseButton button, int notches)
        {
            for (int i = 0; i < notches; i++)
                foreach (bool pressed in new[] { true, false })
                    Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = button, Pressed = pressed, Factor = 1f });
        }
        var clouds = _settings.GetParent().GetNode<Clouds>("Clouds").Volumetric3;
        float ceiling = clouds.Get("layer.cloud_ceiling").AsSingle(), speed = _player.WheelFlySpeed;
        Vector3 start = _player.GlobalPosition;
        (double X, double Z) from = World;
        Wheel(MouseButton.WheelUp, 8);
        await Frames(2);
        Check(_player.WheelFlySpeed > speed * 200f, $"8 notches gave {_player.WheelFlySpeed} m/s from {speed}");
        await Hold(3.0, InputActions.Jump);
        float height = _player.GlobalPosition.Y;
        Check(height > ceiling, $"after 3 s at {height:0} m, the clouds end at {ceiling:0} m");
        int shifts = _origin.ShiftCount;
        await Hold(2.0, InputActions.MoveForward, InputActions.Sprint);
        double far = Distance(from, World);
        Check(far > 10000.0 && _origin.ShiftCount > shifts, $"flew {far:0} m level with {_origin.ShiftCount - shifts} origin shifts");
        Check(new Vector2(_player.GlobalPosition.X, _player.GlobalPosition.Z).Length() < 2000f, $"the origin did not follow: {_player.GlobalPosition}");
        Wheel(MouseButton.WheelDown, 8);
        await Seconds(1.5);
        Check(Mathf.IsEqualApprox(_player.WheelFlySpeed, speed), $"8 notches back gave {_player.WheelFlySpeed} m/s");
        _player.GlobalPosition = _player.GlobalPosition with { Y = GroundHeight() + (start.Y - GroundHeight() is > 0f and < 50f ? start.Y - GroundHeight() : 10f) };
        await Seconds(1.0); // the chunks around the new place
        Step($"wheel: {height:0} m up in 3 s, then {far / 1000.0:0} km level, {_origin.ShiftCount - shifts} origin shifts");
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
        // process_frame is emitted before the nodes' _Process: each sample sees the
        // move made in the previous frame, so it is divided by that frame's delta
        // (the current one differs after a hitch and made false "jumps").
        double moveDelta = GetProcessDeltaTime();
        Input.ActionPress(InputActions.MoveForward);
        Input.ActionPress(InputActions.Sprint);
        for (int i = 0; i < 240; i++)
        {
            await Frames(1);
            var now = World;
            double moved = Distance(previous, now) / Math.Clamp(moveDelta, 1e-3, 0.1);
            moveDelta = GetProcessDeltaTime();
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
        await CloudsAcrossOriginShifts();
    }

    /// <summary>The clouds' temporal history must follow an origin shift, along either axis, running and with time
    /// stopped: seen from a standing player, the sky changes no more over the shift's frames than over any others. Under a sky
    /// whose haze shows the clouds' shadow map: rendered anew at the shift, not carried along, it stepped by up to 0.7.</summary>
    private async Task CloudsAcrossOriginShifts()
    {
        const int Shift = 1024, Watched = 6;
        float rebase = _origin.RebaseDistance;
        Vector3 pitch = _player.Head!.Rotation;
        _origin.RebaseDistance = 1e6f; // the shifts here are the test's own
        var clouds = _settings.GetParent().GetNode<Clouds>("Clouds").Volumetric3;
        (int seed, Variant coverage) = (clouds.Seed, clouds.Get(VolumetricClouds3.CoverageKey));
        clouds.Seed = 496;
        clouds.Set(VolumetricClouds3.CoverageKey, 0.67f);
        _player.Head.Rotation = new Vector3(0.6f, 0f, 0f); // the sky fills the view
        _hud.Visible = false;
        var report = new List<string>();
        async Task<float> Worst()
        {
            float worst = 0f;
            Image last = Frame();
            for (int i = 0; i < Watched; i++)
            {
                await Frames(1);
                Image now = Frame();
                worst = Mathf.Max(worst, FrameDifference(last, now));
                last = now;
            }
            return worst;
        }
        try
        {
            foreach (bool stopped in new[] { false, true })
            {
                if (stopped)
                    await Tap(InputActions.ToggleTimeFreeze);
                await Frames(64); // the history settles
                foreach (var shift in new Vector2I[] { new(Shift, 0), new(-Shift, 0), new(0, Shift), new(0, -Shift) })
                {
                    float usual = await Worst();
                    // process_frame comes before the nodes' _Process, as FloatingOrigin does before the clouds.
                    Image before = Frame();
                    WorldOrigin.Shift(shift);
                    await Frames(1);
                    float over = Mathf.Max(FrameDifference(before, Frame()), await Worst());
                    report.Add($"{over:0.00} ({usual:0.00})");
                    Check(over < usual + 0.5f, $"the clouds tear over an origin shift by {shift}{(stopped ? " with time stopped" : "")}: frame difference {over:0.00}, {usual:0.00} without one");
                    await Frames(32);
                }
            }
        }
        finally
        {
            if (GameTime.Frozen)
                await Tap(InputActions.ToggleTimeFreeze);
            _hud.Visible = true;
            _player.Head.Rotation = pitch;
            _origin.RebaseDistance = rebase;
            clouds.Seed = seed;
            clouds.Set(VolumetricClouds3.CoverageKey, coverage);
        }
        Step($"clouds over origin shifts (+x -x +z -z, then with time stopped): worst frame difference {string.Join(", ", report)}, in brackets without a shift");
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
            // The terrain moves in whole steps (its far ring's nodes stay put in the world): at most half a step off per axis.
            Vector3 off = _terrain.GlobalPosition - scene;
            float half = _terrain.FollowStep * 0.5f + 0.01f;
            Check(Mathf.Abs(off.X) <= half && Mathf.Abs(off.Z) <= half,
                $"({x}, {z}): terrain must follow the player, is ({off.X:0.0}, {off.Z:0.0}) m off (steps of {_terrain.FollowStep} m)");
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
            Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = key, Keycode = key, ShiftPressed = shift, CtrlPressed = ctrl, Pressed = pressed });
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

    private async Task Menu()
    {
        SettingsMenu.Trigger(InputActions.PauseMenu);
        await Frames(2);
        Check(_menu.Visible && !_player.InputEnabled && Input.MouseMode == Input.MouseModeEnum.Visible, "Esc must open the menu, free the cursor and stop the controls");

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
            ("Fly mode", () => _player.Flying),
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

        // The day's stop follows the day length: nothing to stop at "stop".
        var stop = Widget<CheckButton>("Stop sun, moon and stars");
        float dayLength = _settings.DayLength, hours = _settings.SunHours;
        Widget<HSlider>("Day length").Value = 0.0;
        await Frames(2);
        Check(_settings.DayLength == 0f && stop.Disabled, "the day length's low end must stop the day and leave T's switch dead");
        Widget<HSlider>("Day length").Value = 1.0;
        await Frames(2);
        Check(_settings.DayLength == DayClock.MaxDayMinutes && !stop.Disabled, "the day length's high end must be 24 h");
        stop.ButtonPressed = true;
        await Frames(2);
        Check(_settings.DayStopped, "the menu's switch must stop the sun");
        (_settings.DayLength, _settings.SunHours) = (0f, hours);
        _settings.DayLength = dayLength;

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
        Step("menu: opens, blocks movement, sets the wind, toggles tools, switches antialiasing, resumes");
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

    private void ReportFrameTimes()
    {
        if (_frameMs.Count == 0)
            return;
        var sorted = _frameMs.OrderBy(v => v).ToList();
        double P(double q) => sorted[Math.Min(sorted.Count - 1, (int)(q * sorted.Count))];
        GD.Print($"  frame time while moving: median {P(0.5):0.00} ms, p95 {P(0.95):0.00} ms, p99 {P(0.99):0.00} ms, worst {sorted[^1]:0.00} ms ({sorted.Count} frames)");
    }
}
