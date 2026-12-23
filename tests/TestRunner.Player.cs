using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

namespace Meadow.Tests;

// Tests of the player grounding, footsteps, gait and the floating origin; marked [Test], run by TestRunner.
public partial class TestRunner
{
    private sealed partial class FlatGround : Node, IGround
    {
        public float Elevation;

        public bool TryGetHeight(Vector3 position, out float height)
        {
            height = Elevation;
            return true;
        }
    }

    [Test("Player stands on any IGround")]
    private async Task PlayerStandsOnInjectedGround()
    {
        var ground = new FlatGround { Elevation = 123.5f };
        var player = new PlayerController { Ground = ground };
        AddChild(ground);
        AddChild(player);
        await NextFrame();
        await NextFrame();

        try
        {
            Check(Mathf.IsEqualApprox(player.GlobalPosition.Y, 123.5f),
                $"expected player at y = 123.5, got {player.GlobalPosition.Y}");
        }
        finally
        {
            player.QueueFree();
            ground.QueueFree();
            Input.MouseMode = Input.MouseModeEnum.Visible;
        }
    }

    [Test("Footstep synth is deterministic, varied and bounded")]
    private static void FootstepSynthShape()
    {
        float[] a = FootstepSynth.Render(SynthRate, 1);
        Check(a.SequenceEqual(FootstepSynth.Render(SynthRate, 1)), "same seed must give the same step");
        Check(!a.SequenceEqual(FootstepSynth.Render(SynthRate, 2)), "different seeds must give different steps");
        for (int seed = 0; seed < 8; seed++)
        {
            float[] step = FootstepSynth.Render(SynthRate, seed);
            float peak = step.Max(v => Mathf.Abs(v));
            Check(step.All(float.IsFinite) && peak <= 1f && peak > 0.8f, $"seed {seed}: peak {peak}");
            float tail = step[^(SynthRate / 100)..].Max(v => Mathf.Abs(v));
            Check(tail < 0.01f, $"seed {seed}: does not end silent ({tail})");
        }
    }

    [Test("Footstep synth has a low thud and a high swish")]
    private static void FootstepSynthSpectrum()
    {
        // One-pole splits around 200 Hz and 1.5 kHz: the thud lives below, the swish and crackle above.
        float[] step = FootstepSynth.Render(SynthRate, 3);
        float lowCoeff = 1f - Mathf.Exp(-Mathf.Tau * 200f / SynthRate);
        float highCoeff = 1f - Mathf.Exp(-Mathf.Tau * 1500f / SynthRate);
        float low = 0f, smooth = 0f;
        double lowEnergy = 0, highEnergy = 0, total = 0;
        foreach (float v in step)
        {
            low += (v - low) * lowCoeff;
            smooth += (v - smooth) * highCoeff;
            lowEnergy += low * low;
            highEnergy += (v - smooth) * (v - smooth);
            total += v * v;
        }
        Check(lowEnergy > 0.1 * total, $"thud too weak: {lowEnergy / total:P0} of the energy below 200 Hz");
        Check(highEnergy > 0.15 * total, $"swish too weak: {highEnergy / total:P0} of the energy above 1.5 kHz");
    }

    [Test("Gait lands a footfall per whole phase at a natural cadence")]
    private static void GaitCadence()
    {
        Check(PlayerController.FootfallsBetween(0.9f, 1.1f) == 1, "crossing a whole phase lands a foot");
        Check(PlayerController.FootfallsBetween(0.1f, 0.6f) == 0, "no footfall within a phase");
        Check(PlayerController.FootfallsBetween(1.95f, 2.3f) == 1, "the wrap point lands a foot");
        var player = new PlayerController();
        try
        {
            float walk = player.WalkSpeed / PlayerController.StrideLength(player.WalkSpeed);
            float sprint = player.SprintSpeed / PlayerController.StrideLength(player.SprintSpeed);
            Check(walk is > 1.8f and < 3f, $"walking cadence {walk:0.00} steps/s");
            Check(sprint > walk && sprint < 4f, $"sprinting cadence {sprint:0.00} steps/s");
            Check(PlayerController.StrideLength(player.SprintSpeed) > PlayerController.StrideLength(player.WalkSpeed), "running strides are longer");
        }
        finally
        {
            player.Free();
        }
    }

    [Test("Fly speed: the wheel doubles and halves it within its range, and a few notches reach above the clouds in 3 s")]
    private static void FlyWheel()
    {
        Check(PlayerController.FlyGainAfter(1f, 1f) == 2f && PlayerController.FlyGainAfter(2f, -1f) == 1f, "a notch and back");
        Check(Mathf.IsEqualApprox(PlayerController.FlyGainAfter(PlayerController.FlyGainAfter(1f, 0.5f), 0.5f), 2f), "two halves of a notch are one");
        float top = PlayerController.FlyGainAfter(1f, 100f), least = PlayerController.FlyGainAfter(1f, -100f);
        Check(top == PlayerController.FlyGainAfter(1f, 8f) && least == PlayerController.FlyGainAfter(1f, -2f), $"clamped to {least} .. {top}");
        Check(PlayerController.SpeedText(12f) == "12 m/s" && PlayerController.SpeedText(3072f) == "3.1 km/s", "the note's text");
        var player = new PlayerController();
        try
        {
            // The way made in 3 s from standing, speeding up as Fly() does.
            float way = 3f - (1f - Mathf.Exp(-3f * player.FlyAcceleration)) / player.FlyAcceleration;
            float ceiling = VolumetricClouds3.Default("layer.cloud_ceiling").AsSingle();
            Check(ceiling > 1000f, $"the clouds' ceiling: {ceiling}");
            Check(player.FlySpeed * top * way > ceiling, $"top speed makes {player.FlySpeed * top * way:0} m in 3 s, the clouds end at {ceiling}");
            Check(player.FlySprintSpeed * PlayerController.FlyGainAfter(1f, 6f) * way > ceiling, "with sprint 6 notches do");
        }
        finally
        {
            player.Free();
        }
    }

    [Test("Floating origin shifts by whole quanta past the rebase distance")]
    private static void FloatingOriginShiftFor()
    {
        Check(FloatingOrigin.ShiftFor(new Vector2(1000f, -1023f), 1024f, 256) == Vector2I.Zero, "no shift within the rebase distance");
        Check(FloatingOrigin.ShiftFor(new Vector2(1030f, 10f), 1024f, 256) == new Vector2I(1024, 0), "x past the distance");
        Check(FloatingOrigin.ShiftFor(new Vector2(-5000.5f, 3000f), 1024f, 256) == new Vector2I(-5120, 3072), "both axes, negative");
        foreach (Vector2 p in new[] { new Vector2(1500f, 0f), new Vector2(-77777f, 12345f), new Vector2(0.5f, -2049f) })
        {
            Vector2I shift = FloatingOrigin.ShiftFor(p, 1024f, 256);
            Check(shift.X % 256 == 0 && shift.Y % 256 == 0, $"{p}: shift {shift} is not whole quanta");
            Check(Mathf.Abs(p.X - shift.X) <= 128f && Mathf.Abs(p.Y - shift.Y) <= 128f, $"{p}: shift {shift} leaves the target far out");
        }
    }

    [Test("World origin converts scene and world positions")]
    private static void WorldOriginConversions()
    {
        try
        {
            var scene = new Vector3(12.25f, 3f, -7.5f);
            Vector2 before = WorldOrigin.ToWorld(scene);
            WorldOrigin.Shift(new Vector2I(4096, -256));
            Vector3 moved = scene - new Vector3(4096f, 0f, -256f);
            Check(WorldOrigin.ToWorld(moved) == before, $"world position changed: {before} -> {WorldOrigin.ToWorld(moved)}");
            var (x, z) = WorldOrigin.ToWorldPrecise(moved);
            Check(WorldOrigin.ToScene(x, 3f, z) == moved, "ToScene must invert ToWorldPrecise");
        }
        finally
        {
            WorldOrigin.Reset();
        }
    }

    [Test("Origin shift keeps the player's world position")]
    private async Task OriginShiftKeepsPlayer()
    {
        var ground = new FlatGround { Elevation = 2f };
        var player = new PlayerController { Ground = ground, Position = new Vector3(1500.25f, 0f, -20.5f) };
        AddChild(ground);
        AddChild(player);
        try
        {
            await NextFrame();
            var before = WorldOrigin.ToWorldPrecise(player.GlobalPosition);
            WorldOrigin.Shift(new Vector2I(1536, 0));
            var after = WorldOrigin.ToWorldPrecise(player.GlobalPosition);
            Check(before == after, $"player moved in the world: {before} -> {after}");
            Check(Mathf.Abs(player.GlobalPosition.X) < 100f, $"player not near the scene origin: {player.GlobalPosition}");
        }
        finally
        {
            player.QueueFree();
            ground.QueueFree();
            WorldOrigin.Reset();
            Input.MouseMode = Input.MouseModeEnum.Visible;
        }
    }

    [Test("Origin shift keeps grass chunks in place")]
    private async Task OriginShiftKeepsGrassChunks()
    {
        var target = new Node3D { Position = new Vector3(900f, 0f, -300f) };
        var field = new GrassField { Target = target, GrassMaterial = new ShaderMaterial(), BladesPerSquareMeter = 0.5f, MaxDistance = 40f };
        AddChild(target);
        AddChild(field);
        try
        {
            await NextFrame();
            await NextFrame();
            var before = new Dictionary<Vector2I, (double, double)>();
            foreach (Vector2I cell in field.ActiveCells)
                before[cell] = WorldOrigin.ToWorldPrecise(field.ChunkPosition(cell)!.Value);
            Check(before.Count > 0 && before.Count <= field.MaxChunkCount, $"unexpected chunk count {before.Count}");

            // Shift as FloatingOrigin would, moving the target along with the scene.
            WorldOrigin.Shift(new Vector2I(768, -256));
            target.Position -= new Vector3(768f, 0f, -256f);
            await NextFrame();
            await NextFrame();

            Check(field.ActiveChunkCount == before.Count, $"chunk count changed: {before.Count} -> {field.ActiveChunkCount}");
            foreach (Vector2I cell in field.ActiveCells)
            {
                Check(before.TryGetValue(cell, out var world), $"new chunk {cell} after a shift without movement");
                var now = WorldOrigin.ToWorldPrecise(field.ChunkPosition(cell)!.Value);
                Check(Math.Abs(now.X - world.Item1) < 1e-3 && Math.Abs(now.Z - world.Item2) < 1e-3, $"chunk {cell} moved: {world} -> {now}");
                Check(field.ChunkSeedCell(cell) == cell, $"chunk {cell} has the wrong chunk_cell");
            }
        }
        finally
        {
            field.QueueFree();
            target.QueueFree();
            WorldOrigin.Reset();
        }
    }

    [Test("Origin shift keeps the terrain grid and height")]
    private async Task OriginShiftKeepsTerrain()
    {
        var target = new Node3D { Position = new Vector3(1010.4f, 0f, -77.7f) };
        var terrain = new Terrain { Target = target, TerrainMaterial = new ShaderMaterial(), Size = 48f, Subdivisions = 16, FarSize = 144f, FarStep = 24f };
        AddChild(target);
        AddChild(terrain);
        try
        {
            await NextFrame();
            var probe = new Vector3(1003.3f, 0f, -71.9f);
            terrain.TryGetHeight(probe, out float heightBefore);
            var gridBefore = WorldOrigin.ToWorldPrecise(terrain.GlobalPosition);

            WorldOrigin.Shift(new Vector2I(1024, 0));
            target.Position -= new Vector3(1024f, 0f, 0f);
            Vector3 shiftedProbe = probe - new Vector3(1024f, 0f, 0f);
            Check(WorldOrigin.ToWorldPrecise(terrain.GlobalPosition) == gridBefore, "terrain moved in the world during the shift");
            await NextFrame();

            var grid = WorldOrigin.ToWorldPrecise(terrain.GlobalPosition);
            Check(grid == gridBefore, $"terrain grid moved: {gridBefore} -> {grid}");
            Check(Math.Abs(grid.X / 3.0 - Math.Round(grid.X / 3.0)) < 1e-6, $"terrain off its 3 m world grid: {grid}");
            terrain.TryGetHeight(shiftedProbe, out float heightAfter);
            Check(Mathf.Abs(heightAfter - heightBefore) < 1e-3f, $"ground height changed: {heightBefore} -> {heightAfter}");
        }
        finally
        {
            terrain.QueueFree();
            target.QueueFree();
            WorldOrigin.Reset();
        }
    }
}
