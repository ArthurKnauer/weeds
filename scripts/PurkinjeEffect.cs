using System.Runtime.InteropServices;
using Godot;

namespace Meadow;

/// <summary>
/// The night's Purkinje shift (<see cref="Purkinje"/>) as a <see cref="PostEffect"/>, last in
/// the camera's list (after the bloom): <c>shaders/purkinje.glsl</c> writes
/// the shifted image beside it, <c>shaders/purkinje_copy.glsl</c> draws it back. Off by day
/// (<see cref="PurkinjeShift"/>), so it costs nothing and leaves the day's image as it is.
/// </summary>
public partial class PurkinjeEffect : PostEffect
{
    private static readonly StringName Context = "purkinje", ShiftedName = "shifted";

    [StructLayout(LayoutKind.Sequential)]
    private struct Push
    {
        public Vector4 Blue, Range, Torch, TorchReach;
        public Projection InvProjection;
    }

    private const int ShiftSet = 0, CopySet = 1; // of a view's sets

    private readonly Handover<(float CdPerUnit, float Strength, Vector4 Torch, float TorchReach)> _next = new();
    private Push _frame;
    private readonly byte[] _push = new byte[Marshal.SizeOf<Push>()];
    private (Rid Shader, Rid Pipeline) _shift;
    private Rid _copyShader;

    /// <summary>Main thread, once a frame: cd/m² per unit of the HDR image (<see cref="Purkinje.CdPerUnit"/>), and how much of the shift shows (0 to 1);
    /// and the torch (<see cref="Torch.InView"/>, its light in the image's units), whose light it leaves alone.</summary>
    public void SetFrame(float cdPerUnit, float strength, Vector4 torch = default, float torchReach = 0f) =>
        _next.Set((cdPerUnit, strength, torch, torchReach));

    protected override void Create()
    {
        _shift = Compute("res://shaders/purkinje.glsl");
        _copyShader = DrawWith("res://shaders/purkinje_copy.glsl", adds: false);
    }

    protected override bool TakeFrame()
    {
        var (cdPerUnit, strength, torch, torchReach) = _next.Get();
        Vector3 blue = Purkinje.NightBlue;
        _frame = new Push
        {
            Blue = new Vector4(blue.X, blue.Y, blue.Z, Purkinje.WhiteScotopicRatio),
            Range = new Vector4(cdPerUnit, Purkinje.ScotopicBelowLog, Purkinje.PhotopicAboveLog, strength),
            Torch = torch, TorchReach = new Vector4(torchReach, 0f, 0f, 0f),
        };
        return true;
    }

    protected override void Render(RenderSceneBuffersRD buffers, RenderSceneData? scene, Vector2I size)
    {
        if (NeedsTextures(buffers, Context, ShiftedName, size))
            MakeTexture(buffers, Context, ShiftedName, size);
        _frame.InvProjection = scene!.GetCamProjection().Inverse();
        Write(_push, _frame);
        int views = PrepareViews(buffers);
        for (int view = 0; view < views; view++)
        {
            ViewBindings b = Bind(buffers, view, size);
            Dispatch(_shift.Pipeline, b.Sets[ShiftSet], _push, size);
            Draw(b, b.Sets[CopySet], null);
        }
    }

    protected override Rid[] MakeSets(RenderSceneBuffersRD buffers, uint view, Rid color, Rid depth)
    {
        Rid shifted = buffers.GetTextureSlice(Context, ShiftedName, view, 0, 1, 1);
        return new[]
        {
            MakeSet(_shift.Shader, Sampler(0, NearestSampler, color), Image(1, shifted), Sampler(2, NearestSampler, depth)),
            MakeSet(_copyShader, Sampler(0, NearestSampler, shifted)),
        };
    }
}
