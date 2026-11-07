using System;
using System.Threading.Tasks;
using Godot;

namespace Meadow.Tests;

// The jumping dribble with the real ball (docs/tasks-2026-11-07.md, task 3): the ball rises and falls with a jumping
// dribbler's feet (Pumpkins.AssistDribbler, SoccerDribble.LiftSpeed), lands with it, and the steal goes by the real feet
// (SoccerDribble.Stealer). Each runs with the default settings and with the user's stiff tuning (StiffTuning).
public partial class TestRunner
{
    // The user's tuning (tuning.cfg) that the dribble must also hold with: a far reach, a tight, stiff spring and a high
    // dribble height. The scene's settings belong to its Mobs node, freed after the test.
    private static void StiffTuning(SoccerSettings s)
    {
        s.ControlReach = 3f;
        s.ControlSpeed = 20f;
        s.DribbleAhead = 1f;
        s.DribbleHeight = 1f;
        s.AssistStiffness = 300f;
    }

    // The human at the centre spot facing `run`, walking onto the ball lying 3.5 m ahead (beyond the control reach of
    // either tuning) until it takes it into its dribble; its index. A ball teleported 1.2 m in front of the standing human
    // was now and then (not every run) thrown off at 25 m/s by the next physics step, cause not found; laid down out of
    // reach, it never was.
    private static async Task<int> HumanDribbling(PhysicsScene s, Vector2 run)
    {
        SoccerMatch match = s.Store.Soccer;
        int h = SoccerDribble.IndexOf(s.Store, match.HumanId);
        float heading = MobBrain.HeadingTo(run, 0f);
        match.HumanInput = new SoccerHumanInput(Vector2.Zero, heading, 10f, false, false);
        s.Place(h, s.Field.Centre, run);
        await s.Send(PhysicsScene.Above(s.Field.Centre + run * 3.5f), Vector3.Zero);
        int ticks = await s.Run(120, _ =>
        {
            match.HumanInput = new SoccerHumanInput(run * 0.2f, heading, 10f, false, false);
            return match.Dribbler == match.HumanId;
        });
        Check(match.Dribbler == match.HumanId, $"the human did not take the ball in front of it in {ticks} ticks");
        return h;
    }

    // The human's run input at tick `n`: from its walk up to full speed over half a second.
    private static Vector2 RunUp(Vector2 run, int n) => run * MathF.Min(1f, 0.2f + (n + 1) / 30f);

    // The ball's bottom above the pitch (m).
    private static float BallBottom(PhysicsScene s) => s.Body.GlobalPosition.Y - PumpkinKicks.Radius - PhysicsScene.Level;

    [Test("Soccer physics: a dribbler jumping on the run takes the ball up with its feet, keeps it at them through the jump and lands with it, no bounce (default and stiff tuning)")]
    private async Task SoccerPhysicsJumpDribble()
    {
        foreach (bool stiff in new[] { false, true })
        {
            PhysicsScene s = await SoccerPhysicsScene();
            try
            {
                string tuning = stiff ? "stiff" : "default";
                if (stiff)
                    StiffTuning(s.Settings);
                SoccerMatch match = s.Store.Soccer;
                Vector2 run = -s.Field.Along; // away from the players waiting at the far end
                int h = await HumanDribbling(s, run);
                float heading = MobBrain.HeadingTo(run, 0f), height = SoccerHeader.Height(s.Store, h);
                float reach = s.Settings.DribbleAhead + 0.6f;
                float lastLift = 0f, worstLift = 0f, peak = 0f, farthest = 0f, bounce = 0f;
                int jumpedAt = -1, landedAt = -1, lostAt = -1;
                await s.Run(240, n =>
                {
                    match.HumanInput = new SoccerHumanInput(RunUp(run, n), heading, 10f, false, false, n == 50);
                    if (n <= 50)
                    {
                        lastLift = 0f;
                        return false;
                    }
                    bool jumping = SoccerHeader.Jumping(s.Store, h);
                    if (jumping && jumpedAt < 0)
                        jumpedAt = n;
                    if (!jumping && jumpedAt >= 0 && landedAt < 0)
                        landedAt = n;
                    float bottom = BallBottom(s);
                    // The ball stands where the last step put it: at the feet's height of the step before.
                    if (jumping && lastLift > 0f)
                        worstLift = MathF.Max(worstLift, MathF.Abs(bottom - lastLift));
                    peak = MathF.Max(peak, bottom);
                    if (landedAt >= 0 && n > landedAt + 2)
                        bounce = MathF.Max(bounce, bottom);
                    farthest = MathF.Max(farthest, s.Ball.DistanceTo(s.Store.Position[h] + s.Offset));
                    if (lostAt < 0 && match.Dribbler != match.HumanId)
                        lostAt = n;
                    lastLift = SoccerHeader.Lift(s.Store, h);
                    return landedAt >= 0 && n >= landedAt + 90;
                });
                GD.Print($"    jump dribble ({tuning}): peak {peak:F2} m of the feet's {height:F2}, worst off the feet {worstLift:F3} m, "
                    + $"farthest {farthest:F2} m, after landing up to {bounce:F3} m");
                Check(jumpedAt >= 0 && landedAt >= 0, $"{tuning}: the human did not jump and land (jumped {jumpedAt}, landed {landedAt})");
                Check(lostAt < 0, $"{tuning}: the dribble was lost at tick {lostAt} (jumped at {jumpedAt}, landed at {landedAt})");
                Check(peak > 0.9f * height, $"{tuning}: the ball rose only {peak:F2} m with feet lifted {height:F2} m");
                Check(worstLift < 0.1f, $"{tuning}: the ball's bottom strayed {worstLift:F3} m from the feet's height in the jump");
                Check(farthest < reach, $"{tuning}: the ball got {farthest:F2} m from the feet (the spot is {s.Settings.DribbleAhead} m)");
                Check(bounce < 0.1f, $"{tuning}: after landing the ball bounced {bounce:F3} m up");
            }
            finally { FreePhysicsScene(s); }
        }
    }

    [Test("Soccer physics: an opponent on the ground beside the ball's path steals it from a dribbler on the ground, not from one jumping over it with the ball (default and stiff tuning)")]
    private async Task SoccerPhysicsJumpKeepsBall()
    {
        foreach (bool stiff in new[] { false, true })
            foreach (bool jump in new[] { false, true })
            {
                PhysicsScene s = await SoccerPhysicsScene();
                try
                {
                    string what = $"{(stiff ? "stiff" : "default")}, {(jump ? "jumping" : "on the ground")}";
                    if (stiff)
                        StiffTuning(s.Settings);
                    SoccerMatch match = s.Store.Soccer;
                    Vector2 run = -s.Field.Along, side = new(-run.Y, run.X);
                    int h = await HumanDribbling(s, run);
                    float heading = MobBrain.HeadingTo(run, 0f);
                    // An opponent standing 15 m up the run, 1.1 m beside the ball's path: its body short of the ball, its
                    // feet nearer to it than a body can come (SoccerDribble.StealContact) as the ball passes.
                    int o = -1;
                    for (int j = 0; o < 0 && j < s.Store.Count; j++)
                        if (s.Store.Role[j] >= 0 && s.Store.Goal[j] < 0 && SoccerTeams.TeamOf(s.Store.Kind[j]) == 1)
                            o = j;
                    Vector2 stand = s.Field.Centre + run * 15f + side * 1.1f;
                    Check(1.1f < SoccerDribble.StealContact * s.Store.Scale[o], "the opponent's spot is not within the steal by contact");
                    int jumpedAt = -1, stolenAt = -1, passedAt = -1;
                    await s.Run(240, n =>
                    {
                        // The jump timed so its top passes the opponent.
                        float toGo = (stand - s.Ball).Dot(run), speed = s.Store.Velocity[h].Length();
                        bool press = jump && jumpedAt < 0 && n >= 30 && toGo <= 0.5f * SoccerHeader.Seconds(s.Store, h) * speed;
                        if (press)
                            jumpedAt = n;
                        match.HumanInput = new SoccerHumanInput(RunUp(run, n), heading, 10f, false, false, press);
                        s.Place(o, stand, -run);
                        s.Store.Action[o] = MobAction.Play;
                        s.Store.Cooldown[o] = 0f;
                        if (stolenAt < 0 && match.Dribbler == s.Store.Id[o])
                            stolenAt = n;
                        if (passedAt < 0 && toGo < -3f)
                            passedAt = n;
                        return stolenAt >= 0 || passedAt >= 0;
                    });
                    Check(!jump || jumpedAt >= 0, $"{what}: the human never jumped");
                    if (jump)
                    {
                        Check(stolenAt < 0, $"{what}: the opponent below stole the ball lifted with the jump at tick {stolenAt} (jumped at {jumpedAt})");
                        Check(passedAt >= 0 && match.Dribbler == match.HumanId, $"{what}: the human did not carry the ball past the opponent");
                    }
                    else
                        Check(stolenAt >= 0, $"{what}: the opponent beside the path did not steal the ball from the dribbler on the ground");
                }
                finally { FreePhysicsScene(s); }
            }
    }
}
