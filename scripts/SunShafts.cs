using System;
using Godot;

namespace Meadow;

/// <summary>
/// Sun shafts (screen-space light rays): looking toward a low sun, its light
/// streams through gaps in the clouds and over hill crests and grass tips.
/// A compositor effect on the camera (<see cref="SunShaftsEffect"/>) gathers
/// the bright sky along each pixel's line toward the sun and adds it to the
/// HDR image, before the motion blur, glow and tonemapping.
///
/// Only the sky emits (the depth decides), so sunlit grass and ground cast
/// no rays of their own. The rays fade with the sun's elevation (none from a
/// high sun) and as the sun leaves the screen; with the sun behind the camera
/// the effect is off. Hide the node to switch it off.
/// </summary>
public partial class SunShafts : Node3D
{
    [Export] public Camera3D Camera { get; set; } = null!;
    /// <summary>Ray brightness: the mean bright sky along the line toward the sun, times this.</summary>
    [Export(PropertyHint.Range, "0,4,0.01")] public float Strength { get; set; } = 0.35f;
    /// <summary>Sky luminance (linear HDR) that emits nothing; only the excess casts rays.</summary>
    [Export(PropertyHint.Range, "0,10,0.05")] public float Threshold { get; set; } = 0.3f;
    /// <summary>Most luminance one sky pixel adds, so the sun disc doesn't drown its glow and the clouds.</summary>
    [Export(PropertyHint.Range, "0.1,50,0.1")] public float MaxEmission { get; set; } = 6f;
    /// <summary>The sky emits by its angle to the sun: half as much this far from it (degrees).
    /// The open sky away from the sun would only add an even haze.</summary>
    [Export(PropertyHint.Range, "0.5,90,0.5")] public float GlowDegrees { get; set; } = 8f;
    [Export(PropertyHint.Range, "4,128,1")] public int Samples { get => _samples; set => _samples = Math.Clamp(value, 4, 128); }
    private int _samples = 48;
    /// <summary>Share of the way to the sun each pixel's samples cover: the rays' length.</summary>
    [Export(PropertyHint.Range, "0.05,1,0.01")] public float Reach { get; set; } = 0.9f;
    /// <summary>Weight kept per sample toward the sun: lower keeps the rays nearer the sun.</summary>
    [Export(PropertyHint.Range, "0.8,1,0.001")] public float Decay { get; set; } = 0.985f;
    /// <summary>Full rays from a sun at most this high (degrees)...</summary>
    [Export(PropertyHint.Range, "0,90,0.5")] public float FullBelowDegrees { get; set; } = 20f;
    /// <summary>...and none from a sun this high or higher.</summary>
    [Export(PropertyHint.Range, "0,90,0.5")] public float GoneAboveDegrees { get; set; } = 45f;
    /// <summary>Rays fade out as the sun leaves the screen, gone this far outside (screen widths).</summary>
    [Export(PropertyHint.Range, "0,2,0.05")] public float OffScreenFade { get; set; } = 0.5f;

    private SunShaftsEffect? _effect;

    public override void _Ready()
    {
        // After everything that moves the camera or turns the sun this frame (see ProcessOrder).
        ProcessPriority = ProcessOrder.Last;
        if (!NodeRefs.Validate(this))
            return;
        _effect = new SunShaftsEffect();
        Camera.Compositor ??= new Compositor();
        // First in the list: the motion blur then smears the rays with everything else.
        var effects = new Godot.Collections.Array<CompositorEffect>(Camera.Compositor.CompositorEffects);
        effects.Insert(0, _effect);
        Camera.Compositor.CompositorEffects = effects;
        // `-- --sun-shafts=on` / `=off` overrides the scene (a saved setting still applies after).
        if (CommandLine.Value("--sun-shafts") is string value)
            Visible = value != "off";
    }

    public override void _ExitTree()
    {
        if (_effect == null)
            return;
        var effects = Camera.Compositor.CompositorEffects;
        effects.Remove(_effect);
        Camera.Compositor.CompositorEffects = effects;
        _effect.Release();
        _effect = null;
    }

    /// <summary>How far below the horizon (degrees) the rays fade out.</summary>
    public const float SetDegrees = 1f;

    /// <summary>The share of the rays the sun's elevation allows: 1 low, 0 high, fading out just below the horizon.</summary>
    public static float ElevationFade(Vector3 sunDirection, float fullBelowDegrees, float goneAboveDegrees)
    {
        float elevation = Mathf.RadToDeg(Mathf.Asin(Mathf.Clamp(sunDirection.Y, -1f, 1f)));
        // Below the horizon the rays go out over the next degree (the disk and its glow go down), not at
        // once, which popped in a running day (docs/perf/2026-12-22-sky-cubemap-moving-sun).
        float set = Mathf.SmoothStep(-SetDegrees, 0f, elevation);
        float up = Mathf.Max(elevation, 0f);
        return set * (goneAboveDegrees > fullBelowDegrees
            ? 1f - Mathf.SmoothStep(fullBelowDegrees, goneAboveDegrees, up)
            : up <= fullBelowDegrees ? 1f : 0f);
    }

    /// <summary>The exponent k with cos(<paramref name="halfDegrees"/>)^k = 1/2.</summary>
    public static float Focus(float halfDegrees) =>
        Mathf.Log(0.5f) / Mathf.Log(Mathf.Cos(Mathf.DegToRad(Mathf.Clamp(halfDegrees, 0.1f, 89f))));

    public override void _Process(double delta)
    {
        if (_effect == null)
            return;
        // The sun's own direction, not the light's: once the moon is the light (dusk) the rays went off at once.
        Vector3 sun = NightSky.SunDirection.Normalized();
        float strength = Strength * ElevationFade(sun, FullBelowDegrees, GoneAboveDegrees);
        // Off with the sun behind the camera: then Godot does not even call the effect
        // (each call wraps its render data in new objects for the GC).
        bool ahead = sun.Dot(-Camera.GlobalBasis.Z) > 0f;
        bool enabled = strength > 0f && ahead && IsVisibleInTree();
        if (_effect.Enabled != enabled)
            _effect.Enabled = enabled;
        _effect.SetFrame(new SunShaftsEffect.Frame(sun, strength, Threshold, MaxEmission, Focus(GlowDegrees), Samples, Reach, Decay, OffScreenFade));
    }
}
