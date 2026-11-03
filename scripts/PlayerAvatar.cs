using System;
using Godot;

namespace Meadow;

/// <summary>
/// The player's body as the third-person camera sees it: a placeholder skeleton, the
/// mobs' rigged mesh (<see cref="MobDraw"/>, one instance) driven by the same procedural
/// rig (<see cref="MobRig"/>) from the player's own motion: walk cycle from its velocity,
/// the jump's stretch and landing squash from its lift, a crouch as the mimic's squash.
/// <see cref="PlayerController"/> owns it and updates it once per frame.
/// </summary>
public sealed class PlayerAvatar : IDisposable
{
    private readonly MobDraw _draw;
    private readonly MobKindSettings _skeleton = MobKindSettings.Defaults()[(int)MobKind.Skeleton];
    private RigState _rig;
    private float _squash;

    public PlayerAvatar(Rid scenario, bool visible)
    {
        _draw = new MobDraw(MobKind.Skeleton, _skeleton, MobMesh.Material(), scenario, visible);
        _draw.EnsureCapacity(1);
    }

    public void SetVisible(bool visible) => _draw.SetVisible(visible);

    /// <summary>
    /// Poses the body at <paramref name="feet"/> (scene space, on the ground) facing
    /// <paramref name="heading"/> (<see cref="PlayerController.Heading"/>), moving at
    /// <paramref name="velocity"/> (XZ, m/s), <paramref name="lift"/> m above the ground
    /// (0 standing on it) and crouching or not, after <paramref name="dt"/> seconds.
    /// </summary>
    public void Update(Vector3 feet, float heading, Vector2 velocity, float lift, bool crouching, float dt)
    {
        _squash = Mathf.MoveToward(_squash, crouching ? _skeleton.MimicSquash : 0f, Mathf.Max(0f, _skeleton.MimicSquashRate) * dt);
        MobRig.Animate(ref _rig, new RigDrive(velocity, heading, lift, 0f), _skeleton, dt);
        Span<Transform3D> bones = stackalloc Transform3D[MobRig.BoneCount];
        MobRig.Pose(_rig, 0f, _skeleton, _draw.Pivots!, bones);
        MobRig.Pack(bones, _draw.Bones.Slice(0, MobRig.Floats), 0);

        var pose = new MobPose(Hop: lift, Squash: _squash);
        float ground = feet.Y - lift;
        Mobs.InitInstance(_draw.Buffer, 0);
        Mobs.PackInstance(_draw.Buffer, 0, feet.X, ground, feet.Z, heading, pose, 0f);
        float r = _draw.Sphere;
        var centre = new Vector3(feet.X, ground + lift, feet.Z);
        _draw.Upload(1, new Aabb(centre - new Vector3(r, r, r), new Vector3(2f * r, 2f * r, 2f * r)));
    }

    public void Dispose() => _draw.Free();
}
