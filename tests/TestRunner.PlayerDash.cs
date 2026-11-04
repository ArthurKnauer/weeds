using Godot;

namespace Meadow.Tests;

// Tests of the dash (scripts/PlayerDash.cs): held, it flies at most its seconds; released, it stops; the
// wait after it is as long as it lasted. Marked [Test], run by TestRunner.
public partial class TestRunner
{
    [Test("Dash: held it flies at most 1 s, released it stops; the wait after is as long as it lasted")]
    private static void DashTiming()
    {
        const float dt = 1f / 60f, seconds = 1f;
        foreach (float hold in new[] { 2f, 0.2f })
        {
            var dash = new PlayerDash();
            dash.Step(dt, false, false, seconds);
            Check(!dash.Active, "dashed without a press");
            // Frames it flies: the one it started on and every one after that it is still dashing.
            int frames = 0, ended = 0;
            for (int frame = 0; frame < 600 && (frame == 0 || dash.Active); frame++)
            {
                ended += dash.Step(dt, frame == 0, frame * dt < hold, seconds) ? 1 : 0;
                frames += dash.Active ? 1 : 0;
            }
            float flew = frames * dt, expected = Mathf.Min(hold, seconds);
            Check(ended == 1 && Mathf.Abs(flew - expected) <= dt + 1e-4f, $"held {hold} s: dashed {flew:0.000} s, expected {expected}");
            int waited = 0;
            while (!dash.Active && waited < 600)
            {
                dash.Step(dt, true, true, seconds);
                waited++;
            }
            Check(Mathf.Abs(waited * dt - expected) <= 2f * dt + 1e-4f, $"held {hold} s: the next dash came {waited * dt:0.000} s after, expected {expected}");
        }
    }
}
