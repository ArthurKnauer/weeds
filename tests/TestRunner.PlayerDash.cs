using Godot;

namespace Meadow.Tests;

// Tests of the dash (scripts/PlayerDash.cs): a press flies for its seconds, presses meanwhile and
// during the cooldown after it do nothing, and one after the cooldown dashes again. Marked [Test], run by TestRunner.
public partial class TestRunner
{
    [Test("Dash: a press dashes 1 s, then 0.5 s pass before the next; presses in between do nothing")]
    private static void DashTiming()
    {
        const float dt = 1f / 60f, seconds = 1f, cooldown = 0.5f;
        var dash = new PlayerDash();
        dash.Step(dt, false, seconds, cooldown);
        Check(!dash.Active, "dashed without a press");
        dash.Step(dt, true, seconds, cooldown);
        Check(dash.Active, "a press did not dash");
        // Frames it flies: the one it started on and every one after that it is still dashing.
        int frames = 1, ended = 0;
        while (dash.Active && frames < 600)
        {
            ended += dash.Step(dt, true, seconds, cooldown) ? 1 : 0; // held and pressed again: no new dash
            if (dash.Active)
                frames++;
        }
        Check(ended == 1 && Mathf.Abs(frames * dt - seconds) <= dt + 1e-4f, $"dashed {frames * dt:0.000} s, ended {ended} times");
        int waited = 0;
        while (!dash.Active && waited < 600)
        {
            dash.Step(dt, true, seconds, cooldown);
            waited++;
        }
        Check(Mathf.Abs(waited * dt - cooldown) <= dt + 1e-4f, $"the next dash came {waited * dt:0.000} s after, expected {cooldown}");
    }
}
