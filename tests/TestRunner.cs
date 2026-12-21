using System;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

namespace Meadow.Tests;

/// <summary>
/// Minimal in-engine test runner. Needs a rendering device (the height parity
/// test runs a shader), so run it with a display:
///
///     godot --path . res://tests/run_tests.tscn
///
/// Exits with code 0 when every test passes, 1 otherwise. The tests live in
/// TestRunner.&lt;Area&gt;.cs beside this file; mark each with <see cref="TestAttribute"/>
/// (sync or Task-returning, no arguments). They run file by file, in declaration order.
/// </summary>
public partial class TestRunner : Node
{
    private readonly List<string> _failures = new();

    private int _passed;

    public override async void _Ready()
    {
        PlayerSettings.Enabled = false; // tests load the main scene: never read or write the player's settings
        // --only=<text>: run only the tests whose name contains it (e.g. to loop a flaky one).
        string? only = OS.GetCmdlineUserArgs().FirstOrDefault(arg => arg.StartsWith("--only="))?["--only=".Length..];
        foreach ((TestAttribute test, MethodInfo method) in DiscoverTests())
            if (only == null || test.Name.Contains(only, StringComparison.OrdinalIgnoreCase))
                await RunAsync(test.Name, method);

        GD.Print($"\n{_passed} passed, {_failures.Count} failed");
        foreach (string failure in _failures)
            GD.PrintErr("  FAIL " + failure);
        GetTree().Quit(_failures.Count == 0 ? 0 : 1);
    }

    /// <summary>The [Test] methods of every TestRunner.&lt;Area&gt;.cs, in file order, then declaration order.</summary>
    private static IEnumerable<(TestAttribute, MethodInfo)> DiscoverTests() =>
        typeof(TestRunner)
            .GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
            .Select(method => (test: method.GetCustomAttribute<TestAttribute>(), method))
            .Where(pair => pair.test != null)
            .Select(pair => (test: pair.test!, pair.method))
            .OrderBy(pair => System.IO.Path.GetFileName(pair.test.File), StringComparer.Ordinal)
            .ThenBy(pair => pair.test.Line);

    private async Task RunAsync(string name, MethodInfo method)
    {
        try
        {
            if (method.GetParameters().Length != 0 || (method.ReturnType != typeof(void) && method.ReturnType != typeof(Task)))
                throw new Exception($"[Test] method {method.Name} must take no arguments and return void or Task");
            object? result = method.Invoke(method.IsStatic ? null : this, null);
            if (result is Task task)
                await task;
            _passed++;
            GD.Print("  ok   " + name);
        }
        catch (Exception e)
        {
            if (e is TargetInvocationException { InnerException: { } inner })
                e = inner;
            _failures.Add($"{name}: {e.Message}");
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new Exception(message);
    }

    private async Task NextFrame() => await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

    private const int Grid = 96;

    /// <summary>
    /// Renders a test shader that writes one float's raw bits per pixel into a
    /// Grid x Grid viewport, once per configuration (which sets uniforms), and
    /// passes the values (row-major) to <paramref name="check"/>.
    /// </summary>
    private async Task GpuFloatGrid(string shaderPath, IEnumerable<Action<ShaderMaterial>> configurations, Action<int, float[]> check)
    {
        var material = new ShaderMaterial { Shader = GD.Load<Shader>(shaderPath) };
        material.SetShaderParameter("grid_size", (float)Grid);

        var viewport = new SubViewport
        {
            Size = new Vector2I(Grid, Grid),
            TransparentBg = true,
            Disable3D = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
        };
        viewport.AddChild(new ColorRect { Size = new Vector2(Grid, Grid), Material = material });
        AddChild(viewport);

        try
        {
            int index = 0;
            foreach (Action<ShaderMaterial> configure in configurations)
            {
                configure(material);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);

                byte[] pixels = viewport.GetTexture().GetImage().GetData();
                var values = new float[Grid * Grid];
                for (int i = 0; i < values.Length; i++)
                    values[i] = BitConverter.ToSingle(pixels, i * 4);
                check(index++, values);
            }
        }
        finally
        {
            viewport.QueueFree();
        }
    }
}

/// <summary>
/// Marks a <see cref="TestRunner"/> method as a test with a readable name. The
/// compiler fills in the file and line, which give the run order.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class TestAttribute(string name, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) : Attribute
{
    public string Name { get; } = name;
    public string File { get; } = file;
    public int Line { get; } = line;
}
