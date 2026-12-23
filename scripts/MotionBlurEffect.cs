using System;
using System.Runtime.InteropServices;
using Godot;

namespace Meadow;

/// <summary>
/// The rendering side of <see cref="MotionBlur"/>: a <see cref="PostEffect"/>,
/// so run after the transparent pass: alpha-pass materials blur too (the grass
/// with its near fade as MSAA coverage, the flower cards). It copies the
/// image into a mip chain (<c>shaders/motion_blur_mips.glsl</c>, compute),
/// then <c>shaders/motion_blur.glsl</c> draws a full-screen triangle into the
/// image that smears every pixel along its screen motion since last frame,
/// from the depth buffer and last frame's camera.
/// It does nothing while the camera stands still, so a still view renders
/// exactly as without it.
/// </summary>
public partial class MotionBlurEffect : PostEffect
{
    /// <summary>Most mip levels the blur reads: log2(longest blur / 2 taps), with room to spare.</summary>
    private const int MaxMips = 8;
    private static readonly StringName Context = "motion_blur", SourceName = "source";

    /// <summary>One frame's blur, as <see cref="MotionBlur"/> sets it.</summary>
    public readonly record struct Frame(
        Transform3D PreviousCamera, bool Moving, float BlurScale, float MaxBlurPixels, int Samples, float HighlightKnee);

    private readonly Handover<Frame> _next = new();
    private Frame _frame;
    private (Rid Shader, Rid Pipeline) _mip;
    private Rid _blurShader, _mipSampler, _params;
    private int _mips;

    [StructLayout(LayoutKind.Sequential)]
    private struct Params
    {
        public Projection InvProjection, Reproject;
        public Vector4 Size, Settings;
    }

    /// <summary>Called on the main thread once a frame; the next render uses these values.</summary>
    public void SetFrame(Frame frame) => _next.Set(frame);

    protected override bool TakeFrame()
    {
        _frame = _next.Get();
        return _frame.Moving;
    }

    protected override void Create()
    {
        _blurShader = DrawWith("res://shaders/motion_blur.glsl", adds: false);
        _mip = Compute("res://shaders/motion_blur_mips.glsl");
        RDSamplerState trilinear = ClampedSampler(RenderingDevice.SamplerFilter.Linear);
        trilinear.MipFilter = RenderingDevice.SamplerFilter.Linear;
        _mipSampler = Own(Rd!.SamplerCreate(trilinear));
        _params = Own(Rd.UniformBufferCreate((uint)Marshal.SizeOf<Params>()));
    }

    protected override void Render(RenderSceneBuffersRD buffers, RenderSceneData? scene, Vector2I size)
    {
        Frame frame = _frame;
        EnsureSource(buffers, size);

        // Already as Godot renders with it (reverse Z in [0, 1], its y flip): the
        // inverse rebuilds view positions from the depth buffer.
        Projection projection = scene!.GetCamProjection();
        Projection reproject = projection * new Projection(frame.PreviousCamera.AffineInverse() * scene.GetCamTransform());
        var data = new Params
        {
            InvProjection = projection.Inverse(),
            Reproject = reproject,
            Size = new Vector4(size.X, size.Y, 1f / size.X, 1f / size.Y),
            Settings = new Vector4(frame.BlurScale, frame.MaxBlurPixels, frame.Samples, frame.HighlightKnee),
        };
        Rd!.BufferUpdate(_params, 0, (uint)Marshal.SizeOf<Params>(), MemoryMarshal.AsBytes(new ReadOnlySpan<Params>(in data)));

        int views = PrepareViews(buffers);
        for (int view = 0; view < views; view++)
        {
            ViewBindings b = Bind(buffers, view, size);
            Vector2I levelSize = size;
            for (int mip = 0; mip < _mips; mip++)
            {
                Dispatch(_mip.Pipeline, b.Sets[mip], null, levelSize);
                levelSize = new Vector2I(Math.Max(levelSize.X / 2, 1), Math.Max(levelSize.Y / 2, 1));
            }
            Draw(b, b.Sets[_mips], null);
        }
    }

    /// <summary>The source mip chain's sets (level 0 copied from the image, then each from the last), then the blur's.</summary>
    protected override Rid[] MakeSets(RenderSceneBuffersRD buffers, uint view, Rid color, Rid depth)
    {
        var sets = new Rid[_mips + 1];
        for (int mip = 0; mip < _mips; mip++)
        {
            Rid from = mip == 0 ? color : buffers.GetTextureSlice(Context, SourceName, view, (uint)mip - 1, 1, 1);
            Rid to = buffers.GetTextureSlice(Context, SourceName, view, (uint)mip, 1, 1);
            sets[mip] = MakeSet(_mip.Shader, Sampler(0, _mipSampler, from), Image(1, to));
        }
        Rid source = buffers.GetTextureSlice(Context, SourceName, view, 0, 1, (uint)_mips);
        sets[_mips] = MakeSet(_blurShader, Sampler(0, _mipSampler, source), Sampler(1, NearestSampler, depth), Buffer(2, _params));
        return sets;
    }

    /// <summary>(Re)creates the source mip chain when the render size changes.</summary>
    private void EnsureSource(RenderSceneBuffersRD buffers, Vector2I size)
    {
        if (!NeedsTextures(buffers, Context, SourceName, size))
            return;
        _mips = Math.Min(MaxMips, (int)Math.Floor(Math.Log2(Math.Max(size.X, size.Y))) + 1);
        MakeTexture(buffers, Context, SourceName, size, _mips);
    }
}
