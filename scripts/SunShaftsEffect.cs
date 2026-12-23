using System.Runtime.InteropServices;
using Godot;

namespace Meadow;

/// <summary>
/// The rendering side of <see cref="SunShafts"/>: a <see cref="PostEffect"/>
/// before <see cref="MotionBlurEffect"/> and the bloom. Three passes, the first two at
/// half resolution: <c>shaders/sun_shafts_emission.glsl</c> keeps the bright
/// sky (the depth decides what is sky, so only the sky emits),
/// <c>shaders/sun_shafts_gather.glsl</c> gathers it along each texel's line
/// toward the sun, and <c>shaders/sun_shafts_composite.glsl</c> adds the rays
/// to the image. The sun is projected here, with the camera Godot renders this frame with.
/// </summary>
public partial class SunShaftsEffect : PostEffect
{
    private static readonly StringName Context = "sun_shafts", EmissionName = "emission", ShaftsName = "shafts";

    /// <summary>One frame's shafts, as <see cref="SunShafts"/> sets them.</summary>
    /// <param name="SunDirection">Unit vector toward the sun, world space.</param>
    /// <param name="Strength">Ray brightness, already faded by the sun's elevation.</param>
    /// <param name="OffScreenFade">How far off the screen (in screen widths) the sun may be before
    /// the rays are gone: they fade out on the way, so they don't pop.</param>
    public readonly record struct Frame(
        Vector3 SunDirection, float Strength, float Threshold, float MaxEmission, float Focus,
        int Samples, float Reach, float Decay, float OffScreenFade);

    [StructLayout(LayoutKind.Sequential)]
    private struct EmissionPush
    {
        public Vector2 FullSize;
        public float Threshold, MaxEmission;
        public Vector3 SunView;
        public float Focus;
        public Projection InvProjection;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct GatherPush
    {
        public Vector2 SunUv;
        public float Strength, Samples, Reach, Decay;
        public Vector2 Pad;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CompositePush
    {
        public Vector2 InvSize, Pad;
    }

    private const int EmissionSet = 0, GatherSet = 1, CompositeSet = 2; // of a view's sets

    private readonly Handover<Frame> _next = new();
    private Frame _frame;
    private (Rid Shader, Rid Pipeline) _emission, _gather;
    private Rid _compositeShader;
    // Reused every frame: a new array would be garbage each time.
    private readonly byte[] _emissionPush = new byte[Marshal.SizeOf<EmissionPush>()],
        _gatherPush = new byte[Marshal.SizeOf<GatherPush>()], _compositePush = new byte[Marshal.SizeOf<CompositePush>()];

    /// <summary>Called on the main thread once a frame; the next render uses these values.</summary>
    public void SetFrame(Frame frame) => _next.Set(frame);

    protected override bool TakeFrame()
    {
        _frame = _next.Get();
        return _frame.Strength > 0f;
    }

    protected override void Create()
    {
        _emission = Compute("res://shaders/sun_shafts_emission.glsl");
        _gather = Compute("res://shaders/sun_shafts_gather.glsl");
        _compositeShader = DrawWith("res://shaders/sun_shafts_composite.glsl", adds: true);
    }

    /// <summary>
    /// The sun's screen position (uv, as the shaders address the image), from its
    /// view-space direction, and the fade as it leaves the screen; null when it is
    /// behind the camera. Godot's
    /// projection already includes its y flip, as in <see cref="MotionBlurEffect"/>.
    /// </summary>
    public static (Vector2 Uv, float Fade)? SunOnScreen(Projection projection, Vector3 view, float offScreenFade)
    {
        Vector4 clip = projection * new Vector4(view.X, view.Y, view.Z, 0f);
        if (clip.W <= 1e-4f)
            return null;
        var uv = new Vector2(clip.X / clip.W * 0.5f + 0.5f, clip.Y / clip.W * 0.5f + 0.5f);
        // Distance outside the screen, in screen widths and heights.
        float outside = Mathf.Max(Mathf.Max(-uv.X, uv.X - 1f), Mathf.Max(-uv.Y, uv.Y - 1f));
        float fade = offScreenFade > 0f ? 1f - Mathf.SmoothStep(0f, offScreenFade, outside) : (outside <= 0f ? 1f : 0f);
        return (uv, fade);
    }

    protected override void Render(RenderSceneBuffersRD buffers, RenderSceneData? scene, Vector2I size)
    {
        Frame frame = _frame;
        Projection projection = scene!.GetCamProjection();
        Vector3 sunView = (scene.GetCamTransform().Basis.Inverse() * frame.SunDirection).Normalized();
        if (SunOnScreen(projection, sunView, frame.OffScreenFade) is not var (sunUv, fade) || fade <= 0f)
            return;
        Vector2I half = EnsureTextures(buffers, size);

        Write(_emissionPush, new EmissionPush
        {
            FullSize = new Vector2(size.X, size.Y), Threshold = frame.Threshold, MaxEmission = frame.MaxEmission,
            SunView = sunView, Focus = frame.Focus, InvProjection = projection.Inverse(),
        });
        Write(_gatherPush, new GatherPush
        {
            SunUv = sunUv, Strength = frame.Strength * fade, Samples = frame.Samples, Reach = frame.Reach, Decay = frame.Decay,
        });
        Write(_compositePush, new CompositePush { InvSize = new Vector2(1f / size.X, 1f / size.Y) });

        int views = PrepareViews(buffers);
        for (int view = 0; view < views; view++)
        {
            ViewBindings b = Bind(buffers, view, size);
            Dispatch(_emission.Pipeline, b.Sets[EmissionSet], _emissionPush, half);
            Dispatch(_gather.Pipeline, b.Sets[GatherSet], _gatherPush, half);
            Draw(b, b.Sets[CompositeSet], _compositePush);
        }
    }

    protected override Rid[] MakeSets(RenderSceneBuffersRD buffers, uint view, Rid color, Rid depth)
    {
        Rid emission = buffers.GetTextureSlice(Context, EmissionName, view, 0, 1, 1);
        Rid shafts = buffers.GetTextureSlice(Context, ShaftsName, view, 0, 1, 1);
        return new[]
        {
            MakeSet(_emission.Shader, Sampler(0, NearestSampler, color), Sampler(1, NearestSampler, depth), Image(2, emission)),
            MakeSet(_gather.Shader, Sampler(0, LinearSampler, emission), Image(1, shafts)),
            MakeSet(_compositeShader, Sampler(0, LinearSampler, shafts)),
        };
    }

    /// <summary>(Re)creates the half-resolution emission and ray textures when the render size changes.</summary>
    private Vector2I EnsureTextures(RenderSceneBuffersRD buffers, Vector2I size)
    {
        var half = new Vector2I((size.X + 1) / 2, (size.Y + 1) / 2);
        if (NeedsTextures(buffers, Context, EmissionName, size))
        {
            MakeTexture(buffers, Context, EmissionName, half);
            MakeTexture(buffers, Context, ShaftsName, half);
        }
        return half;
    }
}
