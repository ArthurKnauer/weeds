using Godot;

namespace Meadow.Tests;

// Tests of the attack's slash (AttackSlash): the arc's head sweeps along it, the trail fades
// out after, and each attack sweeps the other way. Marked [Test], run by TestRunner.
public partial class TestRunner
{
    [Test("Attack slash: the head sweeps the arc, then the trail fades out; each attack the other way")]
    private static void AttackSlashSweeps()
    {
        var slash = new SlashTiming();
        Check(!slash.Active && slash.Fade == 0f, "before any attack a slash shows");

        slash.Start();
        Check(slash.Active && slash.Direction == 1f && slash.Head == 0f && slash.Fade == 1f,
            $"the first attack: direction {slash.Direction}, head {slash.Head}, fade {slash.Fade}; expected left to right from the start, opaque");
        slash.Step(SlashTiming.SweepSeconds / 2f);
        Check(Mathf.Abs(slash.Head - 0.5f) < 1e-5f && slash.Fade == 1f, $"half the sweep: head {slash.Head}, fade {slash.Fade}");
        slash.Step(SlashTiming.SweepSeconds / 2f);
        Check(Mathf.Abs(slash.Head - 1f) < 1e-5f && slash.Fade == 1f, $"the sweep done: head {slash.Head}, fade {slash.Fade}");
        slash.Step(SlashTiming.FadeSeconds / 2f);
        Check(slash.Head == 1f && Mathf.Abs(slash.Fade - 0.5f) < 1e-4f, $"half the fade: head {slash.Head}, fade {slash.Fade}");
        slash.Step(SlashTiming.FadeSeconds / 2f + 1e-3f);
        Check(!slash.Active && slash.Fade == 0f, $"faded out it still shows ({slash.Fade})");

        slash.Start();
        Check(slash.Direction == -1f && slash.Head == 0f, $"the second attack goes {slash.Direction}, expected right to left");
        slash.Step(SlashTiming.SweepSeconds / 3f);
        slash.Start(); // a third attack cuts the second off
        Check(slash.Direction == 1f && slash.Head == 0f && slash.Fade == 1f, "an attack mid-slash didn't start a new one the other way");

        slash.Step(-1f);
        Check(slash.Head == 0f, "a negative step moved the slash");
    }
}
