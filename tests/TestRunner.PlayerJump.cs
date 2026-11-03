using System;

namespace Meadow.Tests;

// Tests of the platformer jump (PlayerJump, JumpTuning); marked [Test], run by TestRunner.
public partial class TestRunner
{
    private const float JumpDt = 1f / 60f;

    /// <summary>
    /// Jumps from the ground at frame 0 (with a press <paramref name="pressAt"/> frames from the
    /// first, on the ground from frame <paramref name="groundFrom"/> to <paramref name="groundUntil"/>,
    /// jump held for <paramref name="holdFrames"/>) until it comes back to its height: its peak (m),
    /// the frames to the peak and in the air, and the frame it took off (−1: never).
    /// </summary>
    private static (float Peak, int RiseFrames, int AirFrames, int TookOff) SimulateJump(JumpTuning tuning,
        int holdFrames = int.MaxValue, int pressAt = 0, int groundFrom = 0, int groundUntil = 1)
    {
        var jump = new PlayerJump();
        float y = 0f, vy = 0f, peak = 0f;
        int riseFrames = 0, tookOff = -1;
        for (int n = 0; n < 600; n++)
        {
            bool grounded = tookOff < 0 && n >= groundFrom && n < groundUntil;
            bool held = n >= pressAt && n - pressAt < holdFrames;
            if (jump.Step(tuning, JumpDt, grounded, n == pressAt, held, ref vy))
                tookOff = n;
            if (tookOff < 0)
            {
                vy = 0f; // before the take-off only the jump's timing counts, not where the feet are
                continue;
            }
            y += vy * JumpDt;
            if (y > peak)
            {
                peak = y;
                riseFrames = n - Math.Max(tookOff, 0) + 1;
            }
            if (tookOff >= 0 && y <= 0f)
                return (peak, riseFrames, n - tookOff + 1, tookOff);
        }
        return (peak, riseFrames, 600, tookOff);
    }

    [Test("Jump: held, it rises its height in its rise time and falls faster than it rose")]
    private static void JumpArc()
    {
        var tuning = new JumpTuning();
        var (peak, rise, air, tookOff) = SimulateJump(tuning);
        Check(tookOff == 0, $"took off at frame {tookOff}");
        // The apex float adds a few cm (ApexSpeed² / RiseGravity at most); the per-frame steps lose about TakeoffSpeed · dt / 2.
        float extra = tuning.ApexSpeed * tuning.ApexSpeed / tuning.RiseGravity;
        Check(peak >= tuning.Height * 0.95f && peak <= tuning.Height + extra, $"peak {peak:F3} m, expected {tuning.Height} m (+ up to {extra:F3})");
        float riseSeconds = rise * JumpDt;
        Check(Math.Abs(riseSeconds - tuning.RiseSeconds) < 0.06f, $"rose in {riseSeconds:F3} s, expected about {tuning.RiseSeconds} s");
        int fall = air - rise;
        Check(fall < rise, $"fell in {fall} frames, rose in {rise}: the fall should be quicker");
    }

    [Test("Jump: letting go early cuts it short; a tap is a hop")]
    private static void JumpCut()
    {
        var tuning = new JumpTuning();
        float full = SimulateJump(tuning).Peak;
        float tap = SimulateJump(tuning, holdFrames: 2).Peak;
        float half = SimulateJump(tuning, holdFrames: 12).Peak;
        Check(tap < 0.45f * full, $"a tap rose {tap:F2} m of {full:F2} m");
        Check(half > tap && half < full, $"a 0.2 s hold rose {half:F2} m, between the tap {tap:F2} and the full {full:F2}");
    }

    [Test("Jump: coyote time after a ledge, a buffered press before landing, no jump in mid-air")]
    private static void JumpForgiveness()
    {
        var tuning = new JumpTuning();
        int coyote = (int)MathF.Round(tuning.CoyoteSeconds / JumpDt);
        // Walked off the ledge at frame 10; pressed shortly after: still jumps.
        var late = SimulateJump(tuning, pressAt: 10 + coyote - 2, groundUntil: 10);
        Check(late.TookOff == 10 + coyote - 2, $"a press {coyote - 1} frames after the ledge took off at {late.TookOff}");
        var tooLate = SimulateJump(tuning, pressAt: 10 + coyote + 3, groundUntil: 10);
        Check(tooLate.TookOff < 0, $"a press {coyote + 3} frames after the ledge took off at {tooLate.TookOff}");

        // In the air until frame 20, pressed shortly before: jumps on landing.
        int buffer = (int)MathF.Floor(tuning.BufferSeconds / JumpDt);
        var early = SimulateJump(tuning, pressAt: 20 - buffer + 1, groundFrom: 20, groundUntil: 30);
        Check(early.TookOff == 20, $"a press {buffer - 1} frames before landing took off at {early.TookOff}");
        var tooEarly = SimulateJump(tuning, pressAt: 20 - buffer - 3, groundFrom: 20, groundUntil: 30);
        Check(tooEarly.TookOff < 0, $"a press {buffer + 3} frames before landing took off at {tooEarly.TookOff}");

        // One jump per press: no second take-off in the air from a press held or repeated within the coyote time.
        var jump = new PlayerJump();
        float vy = 0f;
        Check(jump.Step(tuning, JumpDt, true, true, true, ref vy), "took off");
        Check(!jump.Step(tuning, JumpDt, false, true, true, ref vy), "a second press right after took off again");
    }

    [Test("Jump: a bounce isn't cut by letting go, and the fall is capped")]
    private static void JumpBounceAndFall()
    {
        var tuning = new JumpTuning();
        var jump = new PlayerJump();
        float vy = tuning.TakeoffSpeed, y = 0f, peak = 0f;
        jump.Launched();
        for (int n = 0; n < 300 && (n == 0 || y > 0f); n++)
        {
            jump.Step(tuning, JumpDt, false, false, false, ref vy);
            y += vy * JumpDt;
            peak = Math.Max(peak, y);
        }
        Check(peak > 0.95f * tuning.Height, $"a bounce at the take-off speed, jump not held, rose {peak:F2} m of {tuning.Height}");

        vy = 0f;
        for (int n = 0; n < 600; n++)
            jump.Step(tuning, JumpDt, false, false, false, ref vy);
        Check(vy == -tuning.MaxFallSpeed, $"falling for 10 s reached {vy:F1} m/s, expected the cap {-tuning.MaxFallSpeed}");
    }
}
