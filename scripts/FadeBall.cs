using Godot;

namespace Meadow;

/// <summary>
/// Debug aid (5, settings menu → Debug): a solid ball straight ahead of the
/// camera, in the middle of the near density fade band
/// (<see cref="GrassField.NearDensityFadeStart"/> to
/// <see cref="GrassField.NearDensityFadeEnd"/>), so the fading blades are seen
/// against a plain backdrop. It follows the view every frame. Each press of 5
/// steps through <see cref="Colours"/>, then off.
/// Lit like any object in the scene (sun, sky, fog, shadows), and shown in
/// the shading debug views too (shaders/fade_ball.gdshader, <see cref="ShadingView"/>).
/// </summary>
public partial class FadeBall : MeshInstance3D
{
    public const float Diameter = 0.5f;

    private static readonly (string Name, Color Color)[] Colours =
    {
        ("white", new Color(1f, 1f, 1f)),
        ("pink", new Color(1f, 0f, 1f)),
        ("green", new Color(0f, 1f, 0f)),
        ("black", new Color(0f, 0f, 0f)),
    };

    private static readonly StringName AlbedoParam = "albedo";

    /// <summary>Its material; the shading debug views swap its shader.</summary>
    public ShaderMaterial Material { get; } = new() { Shader = GD.Load<Shader>("res://shaders/fade_ball.gdshader") };
    private int _colour = -1; // index into Colours; -1 is off

    /// <summary>Its fade band.</summary>
    public GrassField Grass { get; init; } = null!;

    public FadeBall()
    {
        Name = "FadeBall";
        Visible = false;
        TopLevel = true;
        Mesh = new SphereMesh { Radius = Diameter * 0.5f, Height = Diameter };
        MaterialOverride = Material;
    }

    /// <summary>Shown in its first colour, or hidden.</summary>
    public bool Shown
    {
        get => _colour >= 0;
        set => SetColour(value ? 0 : -1);
    }

    /// <summary>The next colour, off after the last, the first after off; the new state's name.</summary>
    public string Cycle()
    {
        SetColour(_colour + 1 < Colours.Length ? _colour + 1 : -1);
        return Shown ? Colours[_colour].Name : "off";
    }

    private void SetColour(int index)
    {
        _colour = index;
        Visible = index >= 0;
        if (Visible)
            Material.SetShaderParameter(AlbedoParam, Colours[index].Color);
    }

    public override void _Process(double delta)
    {
        if (!Visible)
            return;
        Camera3D? camera = GetViewport().GetCamera3D();
        if (camera == null)
            return;
        float distance = 0.5f * (Grass.NearDensityFadeStart + Grass.NearDensityFadeEnd);
        GlobalPosition = camera.GlobalPosition - camera.GlobalBasis.Z * distance;
    }
}
