using System;
using Godot;

namespace Meadow;

/// <summary>
/// Variable-rate shading of the 3D view (<see cref="Viewport.VrsMode"/> = Texture):
/// the GPU runs the pixel shader once per block of pixels and copies the result,
/// while coverage and depth stay per sample, so outlines stay sharp and only
/// shading inside triangles gets coarser. Godot applies one rate image to
/// everything in the view (grass, terrain, sky, motion blur), not per material.
///
/// <see cref="Mode.WhileTurning"/> (the default) shades coarsely only while the
/// camera turns fast, when the motion blur smears the image anyway; a still
/// camera renders exactly as without VRS. Pick a mode in the Esc
/// menu (Debug) or with <c>-- --vrs=off|2x1|1x2|2x2|turning</c>. GPUs without
/// VRS ignore it; 2×2 is the coarsest rate RDNA2 (RX 6800) supports.
/// </summary>
public partial class ShadingRate : Node
{
    public enum Mode { Off, Rate2x1, Rate1x2, Rate2x2, WhileTurning }

    /// <summary>Menu names, by <see cref="Mode"/>.</summary>
    public static readonly string[] Names = { "Off", "2×1 everywhere", "1×2 everywhere", "2×2 everywhere", "2×2 while turning" };
    private static readonly string[] ArgNames = { "off", "2x1", "1x2", "2x2", "turning" };

    /// <summary>Its turning speed drives <see cref="Mode.WhileTurning"/>.</summary>
    [Export] public Camera3D? Camera { get; set; }
    /// <summary>The mode at startup, unless <c>--vrs=</c> picks one.</summary>
    [Export] public Mode StartMode { get; set; } = Mode.WhileTurning;
    /// <summary>Turning faster than this (degrees per second) shades coarsely in <see cref="Mode.WhileTurning"/>.</summary>
    [Export(PropertyHint.Range, "10,720")] public float TurnDegreesPerSecond { get; set; } = 90f;

    // Rate colours, R the x rate and G the y rate. Measured on Godot 4.7.2 (RADV,
    // RX 6800): 85, the documented 2x, still shades every pixel; 128 and up is 2x.
    private static readonly Color Full = Color.Color8(0, 0, 0);
    private static readonly Color Wide = Color.Color8(170, 0, 0);
    private static readonly Color Tall = Color.Color8(0, 170, 0);
    private static readonly Color Coarse = Color.Color8(170, 170, 0);

    public Mode Current { get; private set; } = Mode.Off;

    private Color? _shown;
    private Vector3 _lastForward;
    private bool _hasForward;

    public override void _Ready()
    {
        Apply(StartMode);
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            if (!arg.StartsWith("--vrs=", StringComparison.Ordinal))
                continue;
            int index = Array.IndexOf(ArgNames, arg["--vrs=".Length..].ToLowerInvariant());
            if (index >= 0)
                Apply((Mode)index);
            else
                GD.PushWarning($"ShadingRate: unknown {arg} (have: {string.Join(", ", ArgNames)}).");
        }
    }

    public override void _ExitTree() => Show(null);

    public void Apply(Mode mode)
    {
        Current = mode;
        _hasForward = false;
        Show(mode switch
        {
            Mode.Rate2x1 => Wide,
            Mode.Rate1x2 => Tall,
            Mode.Rate2x2 => Coarse,
            Mode.WhileTurning => Full,
            _ => null,
        });
    }

    public override void _Process(double delta)
    {
        if (Current != Mode.WhileTurning || Camera == null || delta <= 0.0)
            return;
        Vector3 forward = -Camera.GlobalBasis.Z;
        float degreesPerSecond = _hasForward ? Mathf.RadToDeg(_lastForward.AngleTo(forward)) / (float)delta : 0f;
        _lastForward = forward;
        _hasForward = true;
        Show(degreesPerSecond > TurnDegreesPerSecond ? Coarse : Full);
    }

    /// <summary>Hands the viewport a one-colour rate image (null: VRS off); only on change.</summary>
    private void Show(Color? rate)
    {
        if (rate == _shown)
            return;
        _shown = rate;
        Viewport viewport = GetViewport();
        if (rate is not Color color)
        {
            viewport.VrsMode = Viewport.VrsModeEnum.Disabled;
            return;
        }
        // Lossless and small: Godot scales it to the GPU's tile grid.
        Image image = Image.CreateEmpty(16, 16, false, Image.Format.Rgb8);
        image.Fill(color);
        viewport.VrsTexture = ImageTexture.CreateFromImage(image);
        viewport.VrsUpdateMode = Viewport.VrsUpdateModeEnum.Once;
        viewport.VrsMode = Viewport.VrsModeEnum.Texture;
    }
}
