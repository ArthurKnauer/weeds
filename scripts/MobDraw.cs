using System;
using System.Runtime.InteropServices;
using Godot;

namespace Meadow;

/// <summary>
/// One kind's drawing: its mesh (with the shared material, or a rigged kind's
/// own, <see cref="MobMesh.RigMaterial"/>), a MultiMesh and its
/// RenderingServer instance, the buffer its mobs are packed into and, rigged,
/// the bone texture (<see cref="MobRig"/>, a row per <see cref="BoneRowMobs"/> mobs).
/// The buffer grows with the kind's count (with headroom, so the mix
/// drifting doesn't reallocate every frame) and is uploaded whole, so it
/// stays near the count rather than the store's capacity.
/// </summary>
public sealed class MobDraw
{
    private readonly ArrayMesh _mesh;
    private readonly Rid _multimesh, _instance;
    /// <summary>Packed instances, <see cref="Mobs.InstanceFloats"/> each; its length is the allocated count.</summary>
    public float[] Buffer { get; private set; } = [];
    /// <summary>The mesh's reach about the feet at any yaw (XZ), its lowest and highest point, and its sphere.</summary>
    public float Reach { get; }
    public float Bottom { get; }
    public float Top { get; }
    public float Sphere { get; }

    /// <summary>Mobs per row of the bone texture: the shader's <c>bone_row_mobs</c>.</summary>
    public const int BoneRowMobs = 64;
    /// <summary>A rigged kind's bone pivots (<see cref="RigModel"/>); null for the others.</summary>
    public Vector3[]? Pivots { get; }
    /// <summary>The rest pose's packed bones (<see cref="MobRig.Floats"/>), for the mobs that don't animate.</summary>
    public float[] RestBones { get; } = [];
    /// <summary>Packed bones per mob slot, <see cref="MobRig.Floats"/> each (a view of the texture's bytes).</summary>
    public Span<float> Bones => MemoryMarshal.Cast<byte, float>(_boneBytes.AsSpan());
    private byte[] _boneBytes = [];
    private Image? _boneImage;
    private ImageTexture? _boneTexture;
    private readonly ShaderMaterial? _rigMaterial;

    public MobDraw(MobKind kind, MobKindSettings settings, Material material, Rid scenario, bool visible)
    {
        if (MobMesh.IsRigged(kind))
        {
            RigModel model = MobMesh.LoadRig(kind);
            _mesh = model.Mesh;
            Pivots = model.Pivots;
            _rigMaterial = MobMesh.RigMaterial();
            _rigMaterial.SetShaderParameter("bone_row_mobs", BoneRowMobs);
            material = _rigMaterial;
            Span<Transform3D> rest = stackalloc Transform3D[MobRig.BoneCount];
            MobRig.Pose(default, 0f, settings, Pivots, rest);
            RestBones = new float[MobRig.Floats];
            MobRig.Pack(rest, RestBones, 0);
        }
        else
            _mesh = MobMesh.CreateMesh(kind);
        _mesh.SurfaceSetMaterial(0, material);
        Aabb bounds = _mesh.GetAabb();
        // A rig moves points farther from the feet than the rest pose has them.
        float grow = Pivots != null ? MobRig.ReachFactor : 1f;
        Bottom = bounds.Position.Y * grow;
        Top = bounds.End.Y * grow;
        float x = Mathf.Max(Mathf.Abs(bounds.Position.X), Mathf.Abs(bounds.End.X));
        float y = Mathf.Max(Mathf.Abs(bounds.Position.Y), Mathf.Abs(bounds.End.Y));
        float z = Mathf.Max(Mathf.Abs(bounds.Position.Z), Mathf.Abs(bounds.End.Z));
        Reach = Mathf.Sqrt(x * x + z * z) * grow; // any yaw stays within this of the feet
        Sphere = Mathf.Sqrt(x * x + y * y + z * z) * grow; // any rotation about the feet does

        _multimesh = RenderingServer.MultimeshCreate();
        Allocate(0);
        RenderingServer.MultimeshSetMesh(_multimesh, _mesh.GetRid());
        _instance = RenderingServer.InstanceCreate2(_multimesh, scenario);
        RenderingServer.InstanceSetVisible(_instance, visible);
    }

    /// <summary>
    /// Sizes the MultiMesh and its buffer to <paramref name="capacity"/>
    /// instances: <c>MultimeshSetBuffer</c> takes exactly that many. A new
    /// buffer is all zero, which <see cref="InitInstance"/> would write.
    /// </summary>
    public void Allocate(int capacity)
    {
        Buffer = new float[capacity * Mobs.InstanceFloats];
        if (_rigMaterial != null)
        {
            // Whole rows, at least one, so the texture is never empty.
            int rows = Math.Max(1, (capacity + BoneRowMobs - 1) / BoneRowMobs);
            _boneBytes = new byte[rows * BoneRowMobs * MobRig.Floats * sizeof(float)];
            _boneImage = Image.CreateFromData(BoneTextureWidth, rows, false, Image.Format.Rgbaf, _boneBytes);
            _boneTexture = ImageTexture.CreateFromImage(_boneImage);
            _rigMaterial.SetShaderParameter("bones", _boneTexture);
        }
        RenderingServer.MultimeshAllocateData(_multimesh, capacity, RenderingServer.MultimeshTransformFormat.Transform3D,
            colorFormat: false, customDataFormat: true);
        RenderingServer.MultimeshSetVisibleInstances(_multimesh, 0);
    }

    /// <summary>Grows the buffer to hold <paramref name="count"/> mobs, with a quarter (at least 16) to spare.</summary>
    public void EnsureCapacity(int count)
    {
        if (count > Buffer.Length / Mobs.InstanceFloats)
            Allocate(count + Math.Max(16, count / 4));
    }

    /// <summary>Shows the first <paramref name="count"/> packed mobs within <paramref name="aabb"/>; none draws nothing.</summary>
    public void Upload(int count, Aabb aabb)
    {
        if (count > 0)
        {
            RenderingServer.MultimeshSetCustomAabb(_multimesh, aabb);
            RenderingServer.MultimeshSetBuffer(_multimesh, Buffer);
            if (_boneImage != null)
            {
                _boneImage.SetData(BoneTextureWidth, _boneImage.GetHeight(), false, Image.Format.Rgbaf, _boneBytes);
                _boneTexture!.Update(_boneImage);
            }
        }
        RenderingServer.MultimeshSetVisibleInstances(_multimesh, count);
    }

    // Texels per row: four floats each.
    private const int BoneTextureWidth = BoneRowMobs * MobRig.Floats / 4;

    public void SetVisible(bool visible) => RenderingServer.InstanceSetVisible(_instance, visible);

    public void Free()
    {
        RenderingServer.FreeRid(_instance);
        RenderingServer.FreeRid(_multimesh);
    }
}
