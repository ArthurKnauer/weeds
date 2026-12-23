using Godot;
using Godot.Collections;

namespace Meadow;

/// <summary>
/// Cloud shadows on the meadow: hands SunshineClouds3's own sun-space shadow map (Meadow patch
/// "meadow shadows", <c>get_meadow_shadow()</c>) to the terrain, grass and flower shaders, which
/// dim only their sun term with it (<c>shaders/cloud_shadow.gdshaderinc</c>, global
/// <c>cloud_shadow_*</c>). The map is marched through the clouds' own noise with their drift, so
/// the shadows match the visible clouds. While shown, the addon's screen-space shadows (which
/// darken the whole pixel, sky light included) are off. Strength and softness are shader
/// globals (F7). docs/volumetric-clouds.md → "Cloud shadows on the meadow".
/// </summary>
internal static class CloudShadows
{
    private static readonly StringName Map = "cloud_shadow_map", RowX = "cloud_shadow_x", RowY = "cloud_shadow_y",
        On = "cloud_shadow_on", GetShadow = "get_meadow_shadow";

    private static Texture2D? _boundMap;

    internal static readonly StringName StrengthGlobal = "cloud_shadow_strength", SoftnessGlobal = "cloud_shadow_softness";
    /// <summary>The map's RD texture while <see cref="Active"/> (the aerial perspective samples it, plan step 8).</summary>
    internal static Rid MapRd { get; private set; }
    /// <summary>The map holds the clouds' shadows this frame.</summary>
    internal static bool Active { get; private set; }
    /// <summary>This frame's <see cref="UvRows"/>.</summary>
    internal static Vector4 RowXValue { get; private set; }
    internal static Vector4 RowYValue { get; private set; }
    private static float _on = -1f;

    /// <summary>The rows mapping a world point p to its shadow-map UV, u = x·(p, 1), v = y·(p, 1):
    /// the addon's lookup (<c>SunshineClouds3Resolve.glsl</c>, <c>surface_sunlight</c>:
    /// light xy / extent + 0.5, y flipped) without its fract (the sampler repeats).</summary>
    internal static (Vector4 X, Vector4 Y) UvRows(Transform3D worldToLight, float extent)
    {
        Basis b = worldToLight.Basis;
        Vector3 o = worldToLight.Origin;
        float k = 1f / extent;
        // Light-space x and y of p: row 0 and row 1 of the basis, plus the origin's x and y.
        // (Basis columns X, Y, Z: row i is their i-th components.)
        var x = new Vector4(b.X.X * k, b.Y.X * k, b.Z.X * k, o.X * k + 0.5f);
        var y = new Vector4(-b.X.Y * k, -b.Y.Y * k, -b.Z.Y * k, 0.5f - o.Y * k);
        return (x, y);
    }

    /// <summary>Whether a map with these <see cref="UvRows"/> holds the moon's shadows and not the sun's: which of the two lies
    /// nearer the map's own light. Read from the map, which can be a frame behind the light.</summary>
    internal static bool OfMoon(Vector4 rowX, Vector4 rowY, Vector3 sun, Vector3 moon)
    {
        // The rows are light space's x and -y over the extent; its z looks back at the light.
        Vector3 toLight = new Vector3(rowY.X, rowY.Y, rowY.Z).Cross(new Vector3(rowX.X, rowX.Y, rowX.Z)).Normalized();
        return toLight.Dot(moon.Normalized()) > toLight.Dot(sun.Normalized());
    }

    /// <summary>The addon's UV for p, as its resolve computes it (for the parity test).</summary>
    internal static Vector2 AddonUv(Transform3D worldToLight, float extent, Vector3 p)
    {
        Vector3 l = worldToLight * p;
        float u = l.X / extent + 0.5f, v = l.Y / extent + 0.5f;
        return new Vector2(u - Mathf.Floor(u), 1f - (v - Mathf.Floor(v)));
    }

    /// <summary>Each frame: the map and its light space from the effect, on when it holds shadows
    /// and <paramref name="enabled"/>.</summary>
    public static void Update(GodotObject effect, bool enabled)
    {
        Array shadow = effect.Call(GetShadow).AsGodotArray();
        var texture = shadow[0].As<Texture2D>();
        bool active = enabled && texture != null && shadow[3].AsBool();
        if (active)
        {
            if (texture != _boundMap)
            {
                RenderingServer.GlobalShaderParameterSet(Map, texture!);
                _boundMap = texture;
            }
            (Vector4 x, Vector4 y) = UvRows(shadow[1].AsTransform3D(), Mathf.Max(shadow[2].AsSingle(), 1f));
            RenderingServer.GlobalShaderParameterSet(RowX, x);
            RenderingServer.GlobalShaderParameterSet(RowY, y);
            (RowXValue, RowYValue) = (x, y);
        }
        MapRd = active && texture is Texture2Drd rdTexture ? rdTexture.TextureRdRid : default;
        Active = active;
        SetOn(active);
    }

    /// <summary>Before the first frame: a lit 1x1 map, so the global names a valid texture before the
    /// clouds render theirs (an empty sampler global fails the materials' uniform sets).</summary>
    public static void Init()
    {
        (Active, MapRd) = (false, default);
        Image white = Image.CreateEmpty(1, 1, false, Image.Format.Rgbaf);
        white.Fill(Colors.White);
        _boundMap = ImageTexture.CreateFromImage(white);
        RenderingServer.GlobalShaderParameterSet(Map, _boundMap);
        SetOn(false);
    }

    /// <summary>Off (clouds hidden or freed): the shaders skip the map.</summary>
    public static void Off()
    {
        SetOn(false);
        (Active, MapRd) = (false, default);
    }

    /// <summary>The clouds are freed: back to the lit placeholder before their map goes.</summary>
    public static void Release() => Init();

    private static void SetOn(bool on)
    {
        float value = on ? 1f : 0f;
        if (value == _on)
            return;
        RenderingServer.GlobalShaderParameterSet(On, value);
        _on = value;
    }
}
