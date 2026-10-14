using Godot;

namespace Meadow;

/// <summary>
/// Godot's screen-space roughness limiter (Forward+), for live tuning: it
/// raises roughness where the normal changes fast across a pixel, so thin
/// blades' highlights stop sparkling (specular aliasing, which MSAA does not
/// touch). It applies to every material. Godot cannot read the active values
/// back, so they are kept here; the defaults come from project.godot.
/// </summary>
public static class RoughnessLimiter
{
    public const string Setting = "rendering/anti_aliasing/screen_space_roughness_limiter/";

    public static bool ProjectEnabled => ProjectSettings.GetSetting(Setting + "enabled").AsBool();
    public static float ProjectAmount => (float)ProjectSettings.GetSetting(Setting + "amount").AsDouble();
    public static float ProjectLimit => (float)ProjectSettings.GetSetting(Setting + "limit").AsDouble();

    private static bool? _enabled;
    private static float? _amount, _limit;

    public static bool Enabled { get => _enabled ?? ProjectEnabled; set { _enabled = value; Apply(); } }
    /// <summary>How strongly normal variation raises roughness.</summary>
    public static float Amount { get => _amount ?? ProjectAmount; set { _amount = value; Apply(); } }
    /// <summary>Most roughness the limiter may add.</summary>
    public static float Limit { get => _limit ?? ProjectLimit; set { _limit = value; Apply(); } }

    /// <summary>Back to the project.godot values.</summary>
    public static void Reset()
    {
        _enabled = null;
        _amount = _limit = null;
        Apply();
    }

    private static void Apply() => RenderingServer.ScreenSpaceRoughnessLimiterSetActive(Enabled, Amount, Limit);
}
