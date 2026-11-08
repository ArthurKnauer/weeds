using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

namespace Meadow.Tests;

// Tests of the goals (scripts/GoalLayout.cs) and the player's hit direction (PumpkinKicks.HitDirection):
// the field's two goals stand at its ends; a ball scores through the mouth from the front, not wide of the posts, over the bar or without crossing. Marked [Test], run by TestRunner.
public partial class TestRunner
{
    [Test("Goal effects: first and repeat celebration render without errors")]
    private async Task GoalEffectsFirstUse()
    {
        int maxFps = Engine.MaxFps;
        // Measurements pass --fixed-fps 60; ordinary test runs need the same timing.
        if (Array.IndexOf(OS.GetCmdlineArgs(), "--fixed-fps") < 0) Engine.MaxFps = 60;
        Node main = GD.Load<PackedScene>("res://scenes/main.tscn").Instantiate();
        AddChild(main);
        Rid viewport = GetViewport().GetViewportRid();
        RenderingServer.ViewportSetMeasureRenderTime(viewport, true);
        try
        {
            for (int n = 0; n < 90; n++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            main.ProcessMode = ProcessModeEnum.Disabled;
            main.GetNode<CanvasLayer>("Hud").Visible = false;
            // Keep GPU submissions current after moving the probe camera; otherwise grass
            // retains the old view's occlusion/frustum state instead of measuring this view.
            main.GetNode<GrassField>("Grass").ProcessMode = ProcessModeEnum.Always;
            PhysicsServer3D.SetActive(false);
            var pumpkins = main.GetNode<Pumpkins>("Mobs/Pumpkins");
            var goals = main.GetNode<Goals>("Goals");
            var mobs = main.GetNode<Mobs>("Mobs");
            var body = main.GetNode<RigidBody3D>("Mobs/Pumpkins/Pumpkin0");
            for (int i = 0; i < mobs.Store!.Count; i++)
                if (mobs.Store.Goal[i] >= 0) mobs.Store.Position[i] += Vector2.One * 500f;
            goals.ProcessMode = ProcessModeEnum.Always; // particles must run while the match is frozen for measurements
            var prepared = new HashSet<ulong>();
            foreach (Node child in goals.GetChildren())
                if (child is Firework effect)
                {
                    prepared.Add(effect.GetInstanceId());
                    Check(!effect.Busy, "startup warmup never returned its celebration slot");
                }
            Check(prepared.Count == 2, "celebrations were not prepared before the first goal");
            PlayingField field = goals.Field!;
            (Vector2 line, Vector2 inward) = MobGoalie.GoalOf(field, 1);
            Vector3 target = WorldOrigin.ToScene(line.X, PitchSurface.Current!.Level + 1.5f, line.Y);
            Vector3 direction = new(inward.X, 0f, inward.Y);
            var camera = main.GetNode<PlayerController>("Player").Camera!;
            camera.GlobalPosition = target + direction * 18f + Vector3.Up * 3f;
            camera.LookAt(target);
            var blur = main.GetNode<MotionBlur>("Player/Head/Camera3D/MotionBlur");
            blur.Visible = false;
            blur._Process(1f / 60f);
            var baseline = new List<double>();
            for (int n = 0; n < 20; n++)
            {
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                baseline.Add(RenderingServer.ViewportGetMeasuredRenderTimeGpu(viewport));
            }
            baseline.Sort();
            for (int round = 0; round < 3; round++)
            {
                if (round > 0) pumpkins.ResetMatch();
                mobs.Store!.Soccer.Phase = SoccerPhase.Play;
                mobs.Store.Soccer.Restart.Clear();
                body.GlobalPosition = target + direction;
                body.ForceUpdateTransform();
                pumpkins._PhysicsProcess(1f / 60f);
                double pipelines = Performance.GetMonitor(Performance.Monitor.PipelineCompilationsDraw);
                ulong start = Time.GetTicksUsec();
                body.GlobalPosition = target - direction;
                body.ForceUpdateTransform();
                pumpkins._PhysicsProcess(1f / 60f);
                double launchMs = (Time.GetTicksUsec() - start) / 1000.0;
                Check(goals.Scored == round + 1, "probe did not score through the actual goal path");
                var used = new HashSet<ulong>();
                foreach (Node child in goals.GetChildren())
                    if (child is Firework effect) used.Add(effect.GetInstanceId());
                Check(used.SetEquals(prepared), "scoring allocated or replaced prepared effects");
                var gpu = new List<double>();
                double renderPeak = 0f;
                ulong last = Time.GetTicksUsec();
                double framePeak = 0f;
                for (int n = 0; n < 180; n++)
                {
                    await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                    ulong now = Time.GetTicksUsec();
                    framePeak = Math.Max(framePeak, (now - last) / 1000.0); last = now;
                    if (n < 120) gpu.Add(RenderingServer.ViewportGetMeasuredRenderTimeGpu(viewport));
                    renderPeak = Math.Max(renderPeak, RenderingServer.ViewportGetMeasuredRenderTimeCpu(viewport) + RenderingServer.GetFrameSetupTimeCpu());
                    if (n == 48)
                        foreach (Node child in goals.GetChildren())
                            if (child is Firework { Busy: true } effect)
                            {
                                int visible = 0;
                                foreach (Node burst in effect.GetChildren())
                                    if (burst is GpuParticles3D { Visible: true }) visible++;
                                Check(visible == 3, "celebration lost one of its three bursts");
                            }
                    if (round == 0 && n == 46) Banner.HideForCapture();
                    if (round == 0 && n == 48 && CommandLine.Value("--goal-perf-capture") is string path)
                    {
                        GetViewport().GetTexture().GetImage().SavePng(path);
                        last = Time.GetTicksUsec(); // exclude screenshot readback/encoding from frame latency
                    }
                }
                gpu.Sort();
                GD.Print(FormattableString.Invariant($"GOAL_PERF round={round + 1} launch_cpu_ms={launchMs:F3} frame_peak_ms={framePeak:F3} render_cpu_peak_ms={renderPeak:F3} gpu_base_ms={baseline[baseline.Count / 2]:F3} gpu_ms={gpu[gpu.Count / 2]:F3} gpu_peak_ms={gpu[^1]:F3} draw_compiles={Performance.GetMonitor(Performance.Monitor.PipelineCompilationsDraw) - pipelines}"));
            }
            for (int n = 0; n < 30; n++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            foreach (Node child in goals.GetChildren())
                if (child is Firework effect) Check(!effect.Busy, "completed celebration did not become reusable");
        }
        finally
        {
            Engine.MaxFps = maxFps;
            RenderingServer.ViewportSetMeasureRenderTime(viewport, false);
            PhysicsServer3D.SetActive(true);
            RemoveChild(main); main.Free(); Input.MouseMode = Input.MouseModeEnum.Visible;
        }
    }

    [Test("Goals: the field's two goals stand half its length ahead and behind its middle, across its long side")]
    private static void GoalsField()
    {
        // Heading +X (90°): the goals 50 m to either side along X, their lines along Z.
        (Goal ahead, Goal behind) = GoalLayout.Field(new Vector2(10f, 20f), Mathf.Pi / 2f, 100f);
        Check(ahead.Centre.DistanceTo(new Vector2(60f, 20f)) < 1e-3f && behind.Centre.DistanceTo(new Vector2(-40f, 20f)) < 1e-3f,
            $"goals at {ahead.Centre} and {behind.Centre}, expected (60, 20) and (-40, 20)");
        // A ball rolling along the field through either goal scores; one rolling across the field doesn't.
        foreach (Goal goal in new[] { ahead, behind })
        {
            var at = new Vector3(goal.Centre.X, 2f, goal.Centre.Y);
            Vector2 normal = MobBrain.Forward(goal.Yaw);
            Vector3 into = new(normal.X, 0f, normal.Y);
            Check(GoalLayout.Crosses(goal.Centre, goal.Yaw, 0f, at - into, at + into),
                $"a ball along the field through the goal at {goal.Centre} didn't score");
            var beside = at + new Vector3(0.5f, 0f, 0f); // half a metre off the line, rolling along it
            Check(!GoalLayout.Crosses(goal.Centre, goal.Yaw, 0f, beside - new Vector3(0f, 0f, 1f), beside + new Vector3(0f, 0f, 1f)),
                $"a ball across the field beside the goal at {goal.Centre} scored");
        }
    }

    [Test("Goals: the posts stand on the painted goal area's side lines (GoalLayout's marked sizes match pitch.gdshaderinc)")]
    private static void GoalsMatchMarkings()
    {
        string source = FileAccess.GetFileAsString("res://shaders/pitch.gdshaderinc");
        var match = System.Text.RegularExpressions.Regex.Match(source, @"const float PITCH_GOAL_AREA_HALF = ([0-9.]+);");
        Check(match.Success, "PITCH_GOAL_AREA_HALF not found in pitch.gdshaderinc");
        float shader = float.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        Check(shader == GoalLayout.MarkedGoalAreaHalf, $"PITCH_GOAL_AREA_HALF is {shader} but GoalLayout has {GoalLayout.MarkedGoalAreaHalf}: the goals would miss the painted goal area");
        float postAxis = 0.5f * GoalLayout.Width + GoalLayout.PostRadius;
        Check(MathF.Abs(postAxis - GoalLayout.MarkedGoalAreaHalf) < 1e-4f, $"the posts' axes stand {postAxis} m out, off the goal area's lines");
    }

    [Test("Goals: a score card reads left : right as the teams' halves lie for the reader, on both faces")]
    private static void GoalsScoreCard()
    {
        // Reader at a face with normal +Z looks towards −Z, so −X is on the left; the face behind it is the mirror.
        Check(Goals.LeftTeam(Vector3.Back, Vector3.Left) == 0, "team 0's half is on the left when it lies towards −X");
        Check(Goals.LeftTeam(Vector3.Forward, Vector3.Left) == 1, "the face behind mirrors it");
        Check(Goals.LeftTeam(Vector3.Back, Vector3.Right) == 1, "team 0 on the right when its half lies towards +X");
        Check(Goals.FormatScore(3, 12) == "3 : 12", $"formatted {Goals.FormatScore(3, 12)}");
    }

    [Test("Goals: a ball through the mouth scores from the field side only; wide of the posts, over the bar, under the foot or not crossing it doesn't")]
    private static void GoalsCrossing()
    {
        // The goal at the origin facing +Z (yaw 0): its line runs along X, its foot at 1 m; w the mouth's half width, h its height.
        Vector2 centre = Vector2.Zero;
        const float yaw = 0f, foot = 1f, w = 0.5f * GoalLayout.Width, h = GoalLayout.Height;
        Check(GoalLayout.Crosses(centre, yaw, foot, new Vector3(0f, 2f, -1f), new Vector3(0f, 2f, 1f)), "straight through the middle");
        Check(!GoalLayout.Crosses(centre, yaw, foot, new Vector3(w - 0.5f, h + 0.5f, 1f), new Vector3(w - 0.5f, h + 0.5f, -1f)), "a ball entering from the back scored");
        Check(!GoalLayout.Crosses(centre, yaw, foot, new Vector3(w + 0.5f, 2f, -1f), new Vector3(w + 0.5f, 2f, 1f)), "wide of the post scored");
        Check(!GoalLayout.Crosses(centre, yaw, foot, new Vector3(0f, foot + h + 0.5f, -1f), new Vector3(0f, foot + h + 0.5f, 1f)), "over the bar scored");
        Check(!GoalLayout.Crosses(centre, yaw, foot, new Vector3(0f, 0.5f, -1f), new Vector3(0f, 0.5f, 1f)), "under the foot scored");
        Check(!GoalLayout.Crosses(centre, yaw, foot, new Vector3(0f, 2f, 1f), new Vector3(0f, 2f, 3f)), "a ball in front, not crossing, scored");
        // Turned 90°: the line runs along Z, so a ball along X goes through.
        Check(GoalLayout.Crosses(centre, Mathf.Pi / 2f, foot, new Vector3(-1f, 2f, 0.5f), new Vector3(1f, 2f, 0.5f)), "through a turned goal");
        Check(!GoalLayout.Crosses(centre, Mathf.Pi / 2f, foot, new Vector3(0.5f, 2f, -1f), new Vector3(0.5f, 2f, 1f)), "beside a turned goal's line, along it, scored");
    }

    [Test("Player hit: the view direction tilted 30° up, at most 85°; a view straight down takes the body's heading")]
    private static void PlayerHitDirection()
    {
        Vector3 level = PumpkinKicks.HitDirection(new Vector3(0f, 0f, -1f), 0f, 30f);
        Check(level.DistanceTo(new Vector3(0f, 0.5f, -MathF.Sqrt(3f) / 2f)) < 1e-4f, $"looking level along -Z: {level}, expected 30° up");
        Vector3 down = PumpkinKicks.HitDirection(new Vector3(0f, -MathF.Sin(Mathf.DegToRad(20f)), -MathF.Cos(Mathf.DegToRad(20f))), 0f, 30f);
        Check(MathF.Abs(MathF.Asin(down.Y) - Mathf.DegToRad(10f)) < 1e-4f, $"looking 20° down: {Mathf.RadToDeg(MathF.Asin(down.Y)):F1}° up, expected 10°");
        Vector3 steep = PumpkinKicks.HitDirection(new Vector3(0f, 0.9f, -0.1f).Normalized(), 0f, 30f);
        Check(MathF.Abs(MathF.Asin(steep.Y) - Mathf.DegToRad(85f)) < 1e-3f, $"looking steeply up: {Mathf.RadToDeg(MathF.Asin(steep.Y)):F1}°, expected the 85° cap");
        Vector3 straightDown = PumpkinKicks.HitDirection(Vector3.Down, Mathf.Pi / 2f, 30f);
        Check(straightDown.DistanceTo(new Vector3(MathF.Sqrt(3f) / 2f, 0.5f, 0f)) < 1e-4f, $"looking straight down, heading +X: {straightDown}, expected +X 30° up");
        Check(MathF.Abs(level.Length() - 1f) < 1e-5f, "not a unit vector");
    }
}
