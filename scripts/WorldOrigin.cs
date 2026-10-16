using System;
using Godot;

namespace Meadow;

/// <summary>
/// The scene is laid out around a floating origin: a scene position is the
/// world position minus <see cref="Offset"/> (horizontally; heights are not
/// offset). Keeping scene coordinates small keeps float precision, and with
/// it the camera and vertices, steady however far the player travels.
///
/// Anything sampled in world space (terrain height, meadow noise, wind, cloud
/// placement) converts with <see cref="ToWorld(Vector3)"/>; shaders add the
/// <c>world_origin</c> global. <see cref="FloatingOrigin"/> decides when to
/// shift; nodes that keep scene positions move themselves on <see cref="Shifted"/>.
///
/// The offset is a whole number of metres, so it is exact as a shader float
/// up to 2^24 m (about 16,700 km) from the start.
/// </summary>
public static class WorldOrigin
{
    public const string ShaderGlobal = "world_origin";

    public static Vector2I Offset { get; private set; }

    /// <summary>Raised after the offset grew by the given amount (y is 0): subtract it
    /// from every scene position that should stay put in the world.</summary>
    public static event Action<Vector3>? Shifted;

    /// <summary>World XZ of a scene position (float: exact enough for sampling noise).</summary>
    public static Vector2 ToWorld(Vector3 scene) => new(scene.X + Offset.X, scene.Z + Offset.Y);

    public static Vector2 ToWorld(Vector2 sceneXz) => new(sceneXz.X + Offset.X, sceneXz.Y + Offset.Y);

    /// <summary>World XZ in double precision, for comparing positions across shifts.</summary>
    public static (double X, double Z) ToWorldPrecise(Vector3 scene) => (Offset.X + (double)scene.X, Offset.Y + (double)scene.Z);

    /// <summary>Scene position of a world XZ position at height y.</summary>
    public static Vector3 ToScene(double worldX, float y, double worldZ) => new((float)(worldX - Offset.X), y, (float)(worldZ - Offset.Y));

    public static void Shift(Vector2I delta)
    {
        if (delta == Vector2I.Zero)
            return;
        Offset += delta;
        Publish();
        Shifted?.Invoke(new Vector3(delta.X, 0f, delta.Y));
    }

    /// <summary>Back to the world origin, without notifying (for a fresh scene).</summary>
    public static void Reset()
    {
        Offset = Vector2I.Zero;
        Publish();
    }

    private static readonly StringName ShaderGlobalName = ShaderGlobal;

    private static void Publish() => ShaderGlobals.Publish(ShaderGlobalName, new Vector2(Offset.X, Offset.Y));
}
