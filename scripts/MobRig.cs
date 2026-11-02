using System;
using Godot;

namespace Meadow;

/// <summary>The rigged kinds' bones (tools/export_spooky_mobs.py, <c>SKELETON_BONES</c>), in the order the shader reads them.</summary>
public enum RigBone : byte
{
    Torso,
    Head,
    /// <summary>The mob's left arm: +X in the mesh (it faces +Z).</summary>
    ArmL,
    ArmR,
    LegL,
    LegR,
}

/// <summary>
/// One mob's animation state (<see cref="MobStore.Rig"/>): the walk cycle and
/// the springs that give the motion its slow in and out, its overshoot and its
/// lag. <c>default</c> is at rest. Angles in radians.
/// </summary>
public struct RigState
{
    /// <summary>The velocity it moves at, eased (scene XZ, m/s), and that in its own frame (x: to its left, y: forward).</summary>
    public Vector2 Velocity, VelocityRate, Local;
    /// <summary>The walk cycle (rad, wraps at 2π): one step per π.</summary>
    public float Phase;
    /// <summary>How much it walks: 0 standing … 1 in full stride, eased.</summary>
    public float Gait, GaitRate;
    /// <summary>The torso's lean (x: pitch forward, y: roll to its right) and the head's (same axes, on its own lagging spring).</summary>
    public Vector2 Lean, LeanRate, Head, HeadRate;
    /// <summary>The landing squash (+) and its overshoot stretch (−), a fraction of the height.</summary>
    public float Squash, SquashRate;
    /// <summary>The arms thrown up: 0 hanging … 1 up (in the air).</summary>
    public float Arms, ArmsRate;
    /// <summary>The last lift of the feet (m) and how fast it changed (m/s, + rising).</summary>
    public float Lift, LiftRate;
}

/// <summary>What drives a rig this frame: how the mob moves, faces and lifts off (<see cref="MobStore"/>).</summary>
public readonly record struct RigDrive(Vector2 Velocity, float Heading, float Lift, float Anticipation);

/// <summary>
/// The procedural animation of a rigged mob (the skeleton; docs/spooky-mobs.md,
/// *Rig*): six bones (<see cref="RigBone"/>) turned and scaled about their
/// pivots, the bone heads of the Blender rig, on top of the whole-body pose
/// (<see cref="MobPose"/>, the instance's transform). <see cref="Animate"/>
/// advances the state, <see cref="Pose"/> turns it into bone transforms (mesh
/// space, the feet at the origin, +Z forward), <see cref="Pack"/> writes them
/// for the shader (shaders/mob_rig.gdshader). The principles it follows:
/// <list type="bullet">
/// <item>Squash and stretch: a crouch before a jump, a stretch while rising, a squash on
/// landing that bounces back past rest; the width keeps the volume.</item>
/// <item>Anticipation: the crouch, the lean and the arms swung back before the take-off.</item>
/// <item>Slow in and out: the velocity, the gait and every angle follow springs, never jump.</item>
/// <item>Timing: the walk cycle advances with the distance walked, one step per <see cref="MobKindSettings.StrideLength"/>.</item>
/// <item>Exaggeration: a big bob, a roll left and right, swinging arms, arms flung up in the air.</item>
/// <item>Secondary action and follow-through: the head lags the body on an underdamped spring and
/// wobbles after a stop or a landing; the torso's lean overshoots when it stops.</item>
/// </list>
/// Plain static functions over a <see cref="RigState"/>: no allocation, so it runs per mob per frame.
/// </summary>
public static class MobRig
{
    /// <summary>Bones per rig, the shader's stride.</summary>
    public const int BoneCount = 6;
    /// <summary>Floats per bone: a 3×4 transform, row by row (a row is a texel).</summary>
    public const int BoneFloats = 12;
    /// <summary>Floats per mob.</summary>
    public const int Floats = BoneCount * BoneFloats;

    /// <summary>The bone names in <see cref="RigBone"/> order, as the Blender rig calls them.</summary>
    public static readonly string[] BoneNames = ["torso", "head", "arm.L", "arm.R", "leg.L", "leg.R"];

    /// <summary>
    /// The most the rig moves any point away from the feet, as a multiple of the
    /// mesh's own reach: the stretch, the bob and the arms flung up stay within it
    /// (the culling box, <see cref="Mobs"/>).
    /// </summary>
    public const float ReachFactor = 1.4f;

    // Fixed shape of the motion; the amounts users tune are in MobKindSettings.
    private const float ArmHangDegrees = 72f; // T-pose arms down to hanging
    private const float ArmsUpFactor = 1.45f; // Arms = 1 lifts the arms this many hangs: above level
    private const float TwistDegrees = 8f; // shoulders against the hips per step
    private const float HeadNodDegrees = 5f; // the head's nod per step (it lags on its spring)
    private const float LeanMaxDegrees = 30f;
    private const float AnticipationSquash = 0.22f, AnticipationLeanDegrees = 14f, AnticipationArmDegrees = 40f;
    private const float StretchPerSpeed = 0.045f, StretchMax = 0.28f; // per m/s of lift rate, in the air
    private const float LandSquashPerSpeed = 1.2f, LandNodPerSpeed = 1.6f; // spring kicks per m/s of fall
    private const float LegTuckDegrees = 18f; // both legs forward in the air

    /// <summary>
    /// Advances <paramref name="state"/> by <paramref name="dt"/> s towards what
    /// <paramref name="drive"/> says, with <paramref name="kind"/>'s amounts.
    /// dt ≤ 0 (time stopped) changes nothing.
    /// </summary>
    public static void Animate(ref RigState state, in RigDrive drive, MobKindSettings kind, float dt)
    {
        if (dt <= 0f)
            return;
        // Slow in and out: the body eases into and out of every move.
        Spring(ref state.Velocity, ref state.VelocityRate, drive.Velocity, 4f, 1f, dt);
        (float sin, float cos) = MathF.SinCos(drive.Heading);
        state.Local = new Vector2(state.Velocity.X * cos - state.Velocity.Y * sin, state.Velocity.X * sin + state.Velocity.Y * cos);
        float speed = state.Velocity.Length();
        bool airborne = drive.Lift > 0f;
        float walking = airborne ? 0f : SmoothStep(0.05f, 0.5f, speed);
        Spring(ref state.Gait, ref state.GaitRate, walking, 3f, 1f, dt);
        state.Phase = Mathf.PosMod(state.Phase + dt * speed / MathF.Max(1e-3f, kind.StrideLength) * MathF.PI, MathF.Tau);

        // The lean into the motion (and forward for a jump), overshooting when it stops.
        float perSpeed = Mathf.DegToRad(kind.LeanDegreesPerSpeed), max = Mathf.DegToRad(LeanMaxDegrees);
        var lean = new Vector2(
            Math.Clamp(state.Local.Y * perSpeed, -max, max) + Mathf.DegToRad(AnticipationLeanDegrees) * Ease(drive.Anticipation),
            Math.Clamp(-state.Local.X * perSpeed, -max, max));
        Spring(ref state.Lean, ref state.LeanRate, lean, 2.5f, 0.45f, dt);

        // Landing: a squash kick that bounces back past rest, and a nod.
        float liftRate = (drive.Lift - state.Lift) / dt;
        if (state.Lift > 0f && drive.Lift <= 0f)
        {
            float fall = MathF.Min(-state.LiftRate, 8f);
            if (fall > 0f)
            {
                state.SquashRate += LandSquashPerSpeed * fall * kind.SquashStretch;
                state.HeadRate.X += LandNodPerSpeed * fall;
            }
        }
        state.Lift = MathF.Max(0f, drive.Lift);
        state.LiftRate = liftRate;
        Spring(ref state.Squash, ref state.SquashRate, 0f, 4.5f, 0.3f, dt);
        Spring(ref state.Arms, ref state.ArmsRate, airborne ? 1f : 0f, 3.5f, 0.55f, dt);

        // The head lags the body (secondary action): it counters the lean and the sway, a step late.
        float sway = state.Gait * Mathf.DegToRad(kind.SwayDegrees) * MathF.Sin(state.Phase);
        float nod = state.Gait * Mathf.DegToRad(HeadNodDegrees) * MathF.Cos(2f * state.Phase);
        var head = new Vector2(-0.6f * state.Lean.X + nod - 0.05f * state.LiftRate, -0.7f * (state.Lean.Y + sway));
        Spring(ref state.Head, ref state.HeadRate, head, kind.HeadSpringHz, kind.HeadDamping, dt);
    }

    /// <summary>
    /// The bone transforms (mesh space, <see cref="RigBone"/> order) of
    /// <paramref name="state"/> with <paramref name="anticipation"/> (0 … 1) for a
    /// mesh whose bones turn about <paramref name="pivots"/>. <c>default</c> state
    /// stands at rest with the arms hanging.
    /// </summary>
    public static void Pose(in RigState state, float anticipation, MobKindSettings kind, ReadOnlySpan<Vector3> pivots, Span<Transform3D> bones)
    {
        float g = state.Gait, sinPhase = MathF.Sin(state.Phase);
        float antic = Ease(anticipation), stretchy = kind.SquashStretch;

        // Root: the bob and the roll left and right over the feet, then squash and stretch.
        float bob = g * kind.BobHeight * sinPhase * sinPhase;
        float sway = g * Mathf.DegToRad(kind.SwayDegrees) * sinPhase;
        float squash = state.Squash + AnticipationSquash * antic * stretchy;
        if (state.Lift > 0f)
            squash -= MathF.Min(StretchMax, MathF.Abs(state.LiftRate) * StretchPerSpeed) * stretchy;
        float up = Math.Clamp(1f - squash, 0.4f, 1.6f), across = 1f / MathF.Sqrt(up);
        var root = new Transform3D(new Basis(Vector3.Back, sway) * Basis.FromScale(new Vector3(across, up, across)), new Vector3(0f, bob, 0f));

        // Torso: the lean, and the shoulders twisting against the hips.
        float twist = g * Mathf.DegToRad(TwistDegrees) * sinPhase;
        Basis torsoTurn = new Basis(Vector3.Right, state.Lean.X) * new Basis(Vector3.Back, state.Lean.Y) * new Basis(Vector3.Up, twist);
        Transform3D torso = root * About(pivots[(int)RigBone.Torso], torsoTurn);
        bones[(int)RigBone.Torso] = torso;
        bones[(int)RigBone.Head] = torso * About(pivots[(int)RigBone.Head], new Basis(Vector3.Right, state.Head.X) * new Basis(Vector3.Back, state.Head.Y));

        // Which way it walks, in its own frame (x: to its left, z: forward); forward when standing.
        Vector2 local = state.Local;
        float localSpeed = local.Length();
        Vector2 dir = localSpeed > 1e-3f ? local / localSpeed : new Vector2(0f, 1f);
        float forwardShare = MathF.Abs(dir.Y), sideShare = MathF.Abs(dir.X);

        // Arms: hanging from the T-pose, swinging against the legs (forward and back when it walks
        // ahead, flapping out when it steps sideways), swung back before a jump, flung up in the air.
        float hang = Mathf.DegToRad(ArmHangDegrees) * (1f - ArmsUpFactor * state.Arms);
        float swing = g * Mathf.DegToRad(kind.ArmSwingDegrees) * sinPhase;
        float back = Mathf.DegToRad(AnticipationArmDegrees) * antic;
        float flap = 0.5f * swing * sideShare;
        bones[(int)RigBone.ArmL] = torso * About(pivots[(int)RigBone.ArmL],
            new Basis(Vector3.Right, swing * forwardShare + back) * new Basis(Vector3.Back, -(hang - flap)));
        bones[(int)RigBone.ArmR] = torso * About(pivots[(int)RigBone.ArmR],
            new Basis(Vector3.Right, -swing * forwardShare + back) * new Basis(Vector3.Back, hang + flap));

        // Legs: swinging along the walk (the left one forward first), tucked forward in the air.
        var axis = new Vector3(-dir.Y, 0f, dir.X); // turns the hanging leg towards dir
        float legSwing = g * Mathf.DegToRad(kind.LegSwingDegrees) * sinPhase;
        Basis tuck = new(Vector3.Right, -Mathf.DegToRad(LegTuckDegrees) * state.Arms);
        bones[(int)RigBone.LegL] = root * About(pivots[(int)RigBone.LegL], tuck * new Basis(axis, legSwing));
        bones[(int)RigBone.LegR] = root * About(pivots[(int)RigBone.LegR], tuck * new Basis(axis, -legSwing));
    }

    /// <summary>Writes <paramref name="bones"/> (<see cref="BoneCount"/>) into <paramref name="buffer"/> at <paramref name="offset"/>: three rows of x, y, z, origin each.</summary>
    public static void Pack(ReadOnlySpan<Transform3D> bones, Span<float> buffer, int offset)
    {
        for (int b = 0; b < BoneCount; b++)
        {
            Transform3D t = bones[b];
            int o = offset + b * BoneFloats;
            buffer[o] = t.Basis.X.X; buffer[o + 1] = t.Basis.Y.X; buffer[o + 2] = t.Basis.Z.X; buffer[o + 3] = t.Origin.X;
            buffer[o + 4] = t.Basis.X.Y; buffer[o + 5] = t.Basis.Y.Y; buffer[o + 6] = t.Basis.Z.Y; buffer[o + 7] = t.Origin.Y;
            buffer[o + 8] = t.Basis.X.Z; buffer[o + 9] = t.Basis.Y.Z; buffer[o + 10] = t.Basis.Z.Z; buffer[o + 11] = t.Origin.Z;
        }
    }

    /// <summary>The longest step (s) a spring takes: finer steps keep the implicit step's own damping small.</summary>
    public const float SpringStep = 1f / 240f;

    /// <summary>
    /// A damped spring: <paramref name="x"/> moves towards <paramref name="target"/> at
    /// <paramref name="hz"/> with damping ratio <paramref name="zeta"/> (1: no overshoot),
    /// in implicit Euler steps of at most <see cref="SpringStep"/>: stable at any dt, and
    /// close to the true spring's overshoot (one 60 Hz step would damp it visibly).
    /// </summary>
    public static void Spring(ref float x, ref float v, float target, float hz, float zeta, float dt)
    {
        int steps = Math.Clamp((int)MathF.Ceiling(dt / SpringStep), 1, 32);
        float h = dt / steps, w = MathF.Tau * hz;
        float divide = 1f / (1f + 2f * zeta * w * h + w * w * h * h);
        for (int n = 0; n < steps; n++)
        {
            v = (v - w * w * h * (x - target)) * divide;
            x += h * v;
        }
    }

    /// <summary><see cref="Spring(ref float, ref float, float, float, float, float)"/> on both components.</summary>
    public static void Spring(ref Vector2 x, ref Vector2 v, Vector2 target, float hz, float zeta, float dt)
    {
        Spring(ref x.X, ref v.X, target.X, hz, zeta, dt);
        Spring(ref x.Y, ref v.Y, target.Y, hz, zeta, dt);
    }

    // The turn (and scale) b about the point p.
    private static Transform3D About(Vector3 p, Basis b) => new(b, p - b * p);

    private static float SmoothStep(float from, float to, float x)
    {
        float t = Math.Clamp((x - from) / (to - from), 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    // Eases 0 … 1 in and out.
    private static float Ease(float t) => SmoothStep(0f, 1f, t);
}
