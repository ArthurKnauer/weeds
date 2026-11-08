using System;
using Godot;

namespace Meadow;

/// <summary>
/// The player's body as the third-person camera sees it: Death (scenes/death.tscn, inheriting
/// assets/player/death.blend, a copy of death.blend with its textures packed), boombox on its back, floating, its bones driven by
/// <see cref="DeathRig"/> from the player's motion and attacks. A top-level node under the
/// player, so it hides with it, with the slash's trail (<see cref="WeaponTrail"/>); <see cref="PlayerController"/> owns it and updates it once
/// per frame.
/// </summary>
public sealed class PlayerAvatar : IDisposable
{
    public const string ScenePath = "res://scenes/death.tscn";
    /// <summary>The GLB's size to the scene's: Death is about 4.5 m tall in death.blend, 2 m drawn.</summary>
    public const float Scale = 0.45f;
    /// <summary>Death as a ground NPC keeps its robe at the ground instead of hovering.</summary>
    public bool GroundedStyle { get; set; }
    /// <summary>Drawn this many times <see cref="Scale"/> (the referee Death walking round the pitch: 2).</summary>
    public float Size { get; set; } = 1f;
    /// <summary>The height (model space, the GLB's metres) the body leans about: the middle of the robe.</summary>
    private const float LeanPivot = 1.1f;
    /// <summary>Where the slash's trail starts, a share of the way from the weapon bone's head (the hand)
    /// to <c>Weapon.tip</c> (the scythe's top end, the trail's outer edge).</summary>
    private const float TrailInner = 0.6f;

    // The bones as death.blend names them; Godot may write the '.' as '_'.
    private static readonly string[] HeadChain = ["Head.1", "Head.2", "Head.3"], TorsoChain = ["Torso.1", "Torso.2"];
    private const string HeadBone = "Head.0", TorsoBone = "Torso.0", WeaponBone = "Weapon", WeaponTipBone = "Weapon.tip";

    private readonly Node3D _root;
    private readonly Skeleton3D _skeleton;
    private readonly DeathRig _rig;
    private readonly WeaponTrail _trail;
    private readonly int _head, _torso, _weapon, _weaponTip;
    private readonly int[] _headChain, _torsoChain;
    private readonly Transform3D[] _rest;
    /// <summary>The model's lowest point at rest (the robe's hem), model space.</summary>
    private readonly float _bottom;

    public PlayerAvatar(Node parent, bool visible)
    {
        _root = new Node3D { Name = "Death", TopLevel = true, Visible = visible };
        _root.AddChild(GD.Load<PackedScene>(ScenePath).Instantiate());
        parent.AddChild(_root);
        _skeleton = Find<Skeleton3D>(_root) ?? throw new InvalidOperationException($"{ScenePath}: no Skeleton3D");
        // The skinned mesh, not the boombox hanging on a bone.
        MeshInstance3D body = Find<MeshInstance3D>(_root, m => m.Skin != null) ?? throw new InvalidOperationException($"{ScenePath}: no skinned mesh");
        _bottom = body.Mesh.GetAabb().Position.Y;

        _head = Bone(HeadBone);
        _torso = Bone(TorsoBone);
        _weapon = Bone(WeaponBone);
        _weaponTip = Bone(WeaponTipBone);
        _headChain = Array.ConvertAll(HeadChain, Bone);
        _torsoChain = Array.ConvertAll(TorsoChain, Bone);
        _rest = new Transform3D[_skeleton.GetBoneCount()];
        for (int b = 0; b < _rest.Length; b++)
            _rest[b] = _skeleton.GetBoneGlobalRest(b);
        // A Godot bone points along its +Y.
        _trail = new WeaponTrail(parent);
        _trail.SetVisible(visible);
        _rig = new DeathRig(
            Array.ConvertAll(_headChain, b => _rest[b].Basis.Y),
            Array.ConvertAll(_torsoChain, b => _rest[b].Basis.Y));
    }

    private int Bone(string name)
    {
        int bone = _skeleton.FindBone(name);
        if (bone < 0)
            bone = _skeleton.FindBone(name.Replace('.', '_'));
        return bone >= 0 ? bone : throw new InvalidOperationException($"{ScenePath}: no bone \"{name}\"");
    }

    /// <summary>The scythe sweeps through a slash now (<see cref="DeathRig.Sweeping"/>): it cuts the grass (<see cref="GrassCutting"/>).</summary>
    public bool Sweeping => _rig.Sweeping;
    /// <summary>The part of the weapon that cuts, as of the last <see cref="Update"/> (scene space):
    /// from partway along the staff out to the <c>Weapon.tip</c> bone, the trail's span.</summary>
    public Vector3 BladeInner { get; private set; }
    public Vector3 BladeTip { get; private set; }

    public void SetVisible(bool visible)
    {
        _root.Visible = visible;
        _trail.SetVisible(visible);
    }

    /// <summary>The player attacked: the scythe swings with the slash.</summary>
    public void Attack() => _rig.Swing();

    /// <summary>
    /// Poses the body above <paramref name="feet"/> (scene space) facing <paramref name="heading"/>
    /// (<see cref="PlayerController.Heading"/>), moving at <paramref name="velocity"/> (m/s), in the
    /// air on foot or not, crouching or not, flying or not, after <paramref name="dt"/> seconds, its head turning toward
    /// <paramref name="lookAt"/> (scene space, e.g. the ball) if given (<see cref="DeathGaze"/>: as the players look).
    /// </summary>
    public void Update(Vector3 feet, float heading, Vector3 velocity, bool airborne, bool crouching, bool flying, float dt, Vector3? lookAt = null)
    {
        // The point to look at (scene space) in the body's frame, from the head: the head bone's rest height, scaled.
        Vector3? look = lookAt is Vector3 at
            ? new Basis(Vector3.Up, -heading) * (at - (feet + Vector3.Up * (_rest[_head].Origin.Y * Scale * Size + (GroundedStyle ? 0f : _rig.Hover))))
            : null;
        _rig.Step(new DeathDrive(velocity, heading, airborne, crouching, flying, look), dt);

        // The body: up from the feet by the hover, turned to the heading, leaning about the robe's
        // middle, squashed about the hem (keeping its volume), the hem at the origin.
        float y = 1f - _rig.Squash, xz = 1f / MathF.Sqrt(y);
        float scale = Scale * Size;
        var pivot = new Vector3(0f, (LeanPivot - _bottom) * scale, 0f);
        _root.GlobalTransform = new Transform3D(new Basis(Vector3.Up, heading), feet + Vector3.Up * (GroundedStyle ? _rig.WalkBob * Size : _rig.Hover))
            * About(pivot, Turn(_rig.Lean))
            * new Transform3D(Basis.FromScale(new Vector3(xz, y, xz)), Vector3.Zero)
            * new Transform3D(Basis.FromScale(Vector3.One * scale), new Vector3(0f, -_bottom * scale, 0f));

        // The bones, model space: each a turn about its rest head, carried by its parent's.
        Span<Transform3D> moved = stackalloc Transform3D[_rest.Length];
        moved.Fill(Transform3D.Identity);
        moved[_head] = About(_rest[_head].Origin, Turn(_rig.Head));
        moved[_torso] = About(_rest[_torso].Origin, Turn(_rig.Torso));
        Chain(moved, _head, _headChain, _rig.HeadLinks);
        Chain(moved, _torso, _torsoChain, _rig.TorsoLinks);
        var swing = new Basis(Vector3.Up, _rig.WeaponYaw) * new Basis(Vector3.Back, DeathRig.SwingTilt * _rig.WeaponTilt);
        moved[_weapon] = About(_rest[_weapon].Origin, swing);
        moved[_weaponTip] = moved[_weapon]; // carried by the weapon

        for (int b = 0; b < _rest.Length; b++)
        {
            int parent = _skeleton.GetBoneParent(b);
            Transform3D global = moved[b] * _rest[b];
            Transform3D local = parent < 0 ? global : (moved[parent] * _rest[parent]).AffineInverse() * global;
            _skeleton.SetBonePosePosition(b, local.Origin);
            _skeleton.SetBonePoseRotation(b, local.Basis.GetRotationQuaternion());
        }

        // The slash's trail along the weapon's outer part, out to the tip bone.
        Vector3 hand = _skeleton.GlobalTransform * (moved[_weapon] * _rest[_weapon]).Origin;
        Vector3 tip = _skeleton.GlobalTransform * (moved[_weaponTip] * _rest[_weaponTip]).Origin;
        BladeInner = hand.Lerp(tip, TrailInner);
        BladeTip = tip;
        _trail.Update(feet, BladeInner, BladeTip, _rig.Sweeping, dt);
    }

    private void Chain(Span<Transform3D> moved, int main, int[] links, ReadOnlySpan<Vector3> turns)
    {
        int above = main;
        for (int k = 0; k < links.Length; k++)
        {
            moved[links[k]] = moved[above] * About(_rest[links[k]].Origin, Turn(turns[k]));
            above = links[k];
        }
    }

    // A rotation vector (axis × angle) as a basis.
    private static Basis Turn(Vector3 v)
    {
        float angle = v.Length();
        return angle > 1e-6f ? new Basis(v / angle, angle) : Basis.Identity;
    }

    // The turn b about the point p.
    private static Transform3D About(Vector3 p, Basis b) => new(b, p - b * p);

    private static T? Find<T>(Node node, Func<T, bool>? where = null) where T : Node
    {
        if (node is T found && (where == null || where(found)))
            return found;
        foreach (Node child in node.GetChildren())
            if (Find<T>(child, where) is T inner)
                return inner;
        return null;
    }

    public void Dispose()
    {
        _trail.Dispose();
        if (GodotObject.IsInstanceValid(_root))
            _root.QueueFree();
    }
}
