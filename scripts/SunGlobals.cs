using Godot;

namespace Meadow;

/// <summary>
/// Publishes the sun's direction as the <c>sun_direction</c> global shader
/// parameter, for shaders that light from the sky analytically (sky shaders
/// get it built in, spatial fragment shaders don't).
/// </summary>
public partial class SunGlobals : DirectionalLight3D
{
    private static readonly StringName SunDirection = "sun_direction";

    public override void _Process(double delta)
    {
        // A directional light shines along -Z, so the sun lies along +Z.
        RenderingServer.GlobalShaderParameterSet(SunDirection, GlobalBasis.Z.Normalized());
    }
}
