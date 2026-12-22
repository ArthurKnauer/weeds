using Godot;

namespace Meadow.Tests;

// Tests of the sun shafts' sun projection and fades; marked [Test], run by TestRunner.
public partial class TestRunner
{
    [Test("Sun shafts fade with the sun's elevation")]
    private static void SunShaftsElevationFade()
    {
        static Vector3 At(float degrees) => new Vector3(0f, Mathf.Sin(Mathf.DegToRad(degrees)), -Mathf.Cos(Mathf.DegToRad(degrees)));
        Check(SunShafts.ElevationFade(At(10f), 20f, 45f) == 1f, "a low sun must cast full rays");
        Check(SunShafts.ElevationFade(At(60f), 20f, 45f) == 0f, "a high sun must cast none");
        Check(SunShafts.ElevationFade(At(-5f), 20f, 45f) == 0f, "a sun below the horizon must cast none");
        // A running day: no jump as the sun crosses the horizon (the rays popped off in one frame of a fast dusk).
        float above = SunShafts.ElevationFade(At(0.02f), 20f, 45f), below = SunShafts.ElevationFade(At(-0.02f), 20f, 45f);
        Check(Mathf.Abs(above - below) < 0.05f, $"continuous at the horizon, got {above} above and {below} below");
        float half = SunShafts.ElevationFade(At(32.5f), 20f, 45f);
        Check(Mathf.Abs(half - 0.5f) < 1e-3f, $"halfway up the fade must give half, got {half}");
        Check(SunShafts.ElevationFade(At(29.5f), 30f, 30f) == 1f && SunShafts.ElevationFade(At(30.5f), 30f, 30f) == 0f,
            "an empty fade range must be a hard cut");
    }

    [Test("Sun shafts glow width halves the emission at its angle")]
    private static void SunShaftsFocus()
    {
        foreach (float degrees in new[] { 2f, 8f, 30f })
        {
            float k = SunShafts.Focus(degrees);
            float weight = Mathf.Pow(Mathf.Cos(Mathf.DegToRad(degrees)), k);
            Check(Mathf.Abs(weight - 0.5f) < 1e-3f, $"{degrees}°: weight {weight}, expected 0.5");
        }
    }

    [Test("Sun shafts project the sun onto the screen")]
    private static void SunShaftsSunOnScreen()
    {
        var projection = Projection.CreatePerspective(70f, 16f / 9f, 0.05f, 500f, false);
        // View space: the camera looks along -Z.
        Check(SunShaftsEffect.SunOnScreen(projection, Vector3.Forward, 0.5f) is ((var uv, 1f))
            && uv.IsEqualApprox(new Vector2(0.5f, 0.5f)), "a sun straight ahead must sit in the middle");
        Check(SunShaftsEffect.SunOnScreen(projection, Vector3.Back, 0.5f) == null, "a sun behind the camera has no position");
        Check(SunShaftsEffect.SunOnScreen(projection, Vector3.Right, 0.5f) == null, "a sun square to the side has no position");
        // Vertical half angle 35°: a sun 35° up sits on the edge, fully on.
        float up = Mathf.DegToRad(35f);
        Check(SunShaftsEffect.SunOnScreen(projection, new Vector3(0f, Mathf.Sin(up), -Mathf.Cos(up)), 0.5f) is ((var edge, var full))
            && Mathf.Abs(Mathf.Max(edge.Y, 1f - edge.Y) - 1f) < 1e-4f && full == 1f, "a sun on the edge must be at uv 0 or 1, unfaded");
        // Further up, the fade falls; gone half a screen outside.
        float above = Mathf.Atan(Mathf.Tan(up) * 1.5f); // a quarter screen outside (ndc 1.5)
        Check(SunShaftsEffect.SunOnScreen(projection, new Vector3(0f, Mathf.Sin(above), -Mathf.Cos(above)), 0.5f) is ((_, var fade))
            && Mathf.Abs(fade - 0.5f) < 1e-3f, "a quarter screen outside must be half faded");
        float far = Mathf.Atan(Mathf.Tan(up) * 2.2f);
        Check(SunShaftsEffect.SunOnScreen(projection, new Vector3(0f, Mathf.Sin(far), -Mathf.Cos(far)), 0.5f) is ((_, 0f)),
            "beyond the fade the rays must be gone");
    }
}
