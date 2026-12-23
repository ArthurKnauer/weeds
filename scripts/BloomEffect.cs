using System;
using System.Runtime.InteropServices;
using Godot;

namespace Meadow;

/// <summary>
/// The rendering side of <see cref="Bloom"/>: a <see cref="PostEffect"/>
/// last in the camera's list (after the motion blur, as Godot's glow was), on the HDR
/// image before tonemapping. <c>shaders/bloom_prefilter.glsl</c> keeps what is brighter than
/// the threshold at half resolution; <c>bloom_down.glsl</c> halves it <see cref="Levels"/> − 1
/// times; <c>bloom_up.glsl</c> adds the levels back up, each weighed and blurred (round, or wider across);
/// <c>bloom_composite.glsl</c> adds the sum to the image.
/// </summary>
public partial class BloomEffect : PostEffect
{
    /// <summary>Levels from half resolution down: the last is 1/64 of the image's width.</summary>
    public const int Levels = 6;
    /// <summary>The levels <see cref="Bloom.Tight"/> weighs, from the finest: their glow stays within some 20 pixels.</summary>
    public const int TightLevels = 3;
    private static readonly StringName Context = "bloom";
    private static readonly StringName[] DownNames = Names("down", Levels), UpNames = Names("up", Levels - 1);

    /// <summary>One frame's bloom, as <see cref="Bloom"/> sets it.</summary>
    public readonly record struct Frame(float Threshold, float Knee, float Clamp, float Intensity, float Spread, float Tight);

    [StructLayout(LayoutKind.Sequential)]
    private struct PrefilterPush
    {
        public Vector2 InvSourceSize;
        public float Threshold, Knee, Clamp, Pad0, Pad1, Pad2;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DownPush
    {
        public Vector2 InvSourceSize, Pad;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct UpPush
    {
        public Vector2 InvCoarseSize;
        public float Spread, Weight;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CompositePush
    {
        public Vector2 InvSize;
        public float Intensity, Pad;
    }

    // A view's sets: the prefilter's, then the down passes' (1 to Levels - 1), the up passes' and the composite's.
    private const int PrefilterSet = 0, FirstUpSet = Levels, CompositeSet = 2 * Levels - 1;

    private readonly Handover<Frame> _next = new();
    private Frame _frame;
    private (Rid Shader, Rid Pipeline) _prefilter, _down, _up;
    private Rid _compositeShader;
    private readonly Vector2I[] _levelSizes = new Vector2I[Levels];
    // Reused every frame: a new array would be garbage each time.
    private readonly byte[] _prefilterPush = new byte[Marshal.SizeOf<PrefilterPush>()],
        _compositePush = new byte[Marshal.SizeOf<CompositePush>()];
    private readonly byte[][] _downPush = Pushes<DownPush>(), _upPushes = Pushes<UpPush>();

    protected override bool ReadsDepth => false;

    private static byte[][] Pushes<T>() where T : struct
    {
        var pushes = new byte[Levels][];
        for (int i = 0; i < Levels; i++)
            pushes[i] = new byte[Marshal.SizeOf<T>()];
        return pushes;
    }

    private static StringName[] Names(string prefix, int count)
    {
        var names = new StringName[count];
        for (int i = 0; i < count; i++)
            names[i] = $"{prefix}{i}";
        return names;
    }

    /// <summary>Called on the main thread once a frame; the next render uses these values.</summary>
    public void SetFrame(Frame frame) => _next.Set(frame);

    protected override bool TakeFrame()
    {
        _frame = _next.Get();
        return _frame.Intensity > 0f;
    }

    protected override void Create()
    {
        _prefilter = Compute("res://shaders/bloom_prefilter.glsl");
        _down = Compute("res://shaders/bloom_down.glsl");
        _up = Compute("res://shaders/bloom_up.glsl");
        _compositeShader = DrawWith("res://shaders/bloom_composite.glsl", adds: true);
    }

    protected override void Render(RenderSceneBuffersRD buffers, RenderSceneData? scene, Vector2I size)
    {
        Frame frame = _frame;
        EnsureTextures(buffers, size);

        Write(_prefilterPush, new PrefilterPush
        {
            InvSourceSize = new Vector2(1f / size.X, 1f / size.Y), Threshold = frame.Threshold, Knee = frame.Knee, Clamp = frame.Clamp,
        });
        for (int i = 1; i < Levels; i++)
        {
            Vector2I source = _levelSizes[i - 1];
            Write(_downPush[i], new DownPush { InvSourceSize = new Vector2(1f / source.X, 1f / source.Y) });
        }
        for (int i = 0; i + 1 < Levels; i++)
        {
            Vector2I coarse = _levelSizes[i + 1];
            Write(_upPushes[i], new UpPush { InvCoarseSize = new Vector2(1f / coarse.X, 1f / coarse.Y), Spread = frame.Spread, Weight = i < TightLevels ? frame.Tight : 1f });
        }
        // The up chain sums every level: divided by their number, the intensity is the share of
        // a bright texel's excess that glows (at Tight 1; more or less with the small levels' weight).
        Write(_compositePush, new CompositePush { InvSize = new Vector2(1f / size.X, 1f / size.Y), Intensity = frame.Intensity / Levels });

        int views = PrepareViews(buffers);
        for (int view = 0; view < views; view++)
        {
            ViewBindings b = Bind(buffers, view, size);
            Dispatch(_prefilter.Pipeline, b.Sets[PrefilterSet], _prefilterPush, _levelSizes[0]);
            for (int i = 1; i < Levels; i++)
                Dispatch(_down.Pipeline, b.Sets[i], _downPush[i], _levelSizes[i]);
            for (int i = Levels - 2; i >= 0; i--)
                Dispatch(_up.Pipeline, b.Sets[FirstUpSet + i], _upPushes[i], _levelSizes[i]);
            Draw(b, b.Sets[CompositeSet], _compositePush);
        }
    }

    protected override Rid[] MakeSets(RenderSceneBuffersRD buffers, uint view, Rid color, Rid depth)
    {
        Rid Down(int i) => buffers.GetTextureSlice(Context, DownNames[i], view, 0, 1, 1);
        // The up chain's coarsest sum is the coarsest level itself.
        Rid Up(int i) => i == Levels - 1 ? Down(i) : buffers.GetTextureSlice(Context, UpNames[i], view, 0, 1, 1);
        var sets = new Rid[2 * Levels];
        sets[PrefilterSet] = MakeSet(_prefilter.Shader, Sampler(0, LinearSampler, color), Image(1, Down(0)));
        for (int i = 1; i < Levels; i++)
            sets[i] = MakeSet(_down.Shader, Sampler(0, LinearSampler, Down(i - 1)), Image(1, Down(i)));
        for (int i = 0; i + 1 < Levels; i++)
            sets[FirstUpSet + i] = MakeSet(_up.Shader, Sampler(0, LinearSampler, Up(i + 1)), Sampler(1, LinearSampler, Down(i)), Image(2, Up(i)));
        sets[CompositeSet] = MakeSet(_compositeShader, Sampler(0, LinearSampler, Up(0)));
        return sets;
    }

    /// <summary>(Re)creates the level textures (half resolution, then halving) when the render size changes.</summary>
    private void EnsureTextures(RenderSceneBuffersRD buffers, Vector2I size)
    {
        if (!NeedsTextures(buffers, Context, DownNames[0], size))
            return;
        var level = size;
        for (int i = 0; i < Levels; i++)
        {
            level = new Vector2I(Math.Max(1, (level.X + 1) / 2), Math.Max(1, (level.Y + 1) / 2));
            _levelSizes[i] = level;
            MakeTexture(buffers, Context, DownNames[i], level);
            if (i < Levels - 1)
                MakeTexture(buffers, Context, UpNames[i], level);
        }
    }
}
