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
    /// <summary>
    /// The shock layer (a stun): its strength now (0 none … 1 at the hit, <see cref="RigDrive.Shock"/>)
    /// and its clock (s), which runs while there is a shock and starts at the mob's
    /// <see cref="RigDrive.ShockSeed"/>, so two mobs hit together don't shake in step.
    /// </summary>
    public float Shock, ShockTime;
    /// <summary>
    /// The act layer (<see cref="MobActs"/>): the act it shows, how far it is blended in (0 … 1, eased
    /// in <see cref="MobRig.Pose"/>), its clock (s into the act) and its length (s). A cut act fades out
    /// over <see cref="MobRig.ActBlendSeconds"/> before another one shows.
    /// </summary>
    public MobAct Act;
    public float ActBlend, ActTime, ActLength;
}

/// <summary>
/// What drives a rig this frame: how the mob moves, faces and lifts off (<see cref="MobStore"/>),
/// and how strong its shock is (a stun, <see cref="MobPose.ShockOf"/>; 0 none), with a fixed
/// number in [0, 1) per mob that offsets its shock's clock (<see cref="RigState.ShockTime"/>), and the act it
/// plays (<see cref="MobStore.Act"/>; <see cref="MobAct.None"/> none) with its time in (s) and its length (s).
/// </summary>
public readonly record struct RigDrive(Vector2 Velocity, float Heading, float Lift, float Anticipation, float Shock = 0f, float ShockSeed = 0f,
    MobAct Act = MobAct.None, float ActTime = 0f, float ActLength = 0f);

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

    /// <summary>How long (s) an act (<see cref="MobActs"/>) takes to blend in, and a cut one to fade out.</summary>
    public const float ActBlendSeconds = 0.25f;

    // The acts' fixed shapes (the plan tunes only their gaps and weights): each eases in and out over its
    // first and last ActEdgeSeconds. The head bob nods HeadBobDegrees at HeadBobHz beats a second (120 bpm)
    // with a dip of HeadBobDip of the height; the waddle rolls WaddleRollDegrees each way at WaddleHz,
    // lifting each leg WaddleLegDegrees forward in turn, the arms WaddleArmDegrees out.
    private const float ActEdgeSeconds = 0.2f;
    private const float HeadBobDegrees = 18f, HeadBobHz = 2f, HeadBobDip = 0.03f;
    private const float WaddleRollDegrees = 9f, WaddleHz = 1.25f, WaddleLegDegrees = 16f, WaddleArmDegrees = 12f;
    // The kick (MobAct.Kick): the right leg back KickBackDegrees by shortly before the contact, through to
    // KickThroughDegrees forward just after it, then down; the arms fling KickArmDegrees out, the body leans back.
    private const float KickBackDegrees = 45f, KickThroughDegrees = 80f, KickArmDegrees = 30f, KickLeanDegrees = 10f;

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

    /// <summary>The least <see cref="RigState.Gait"/> at which a foot lands audibly (<see cref="Stepped"/>): not a shuffle into a turn.</summary>
    public const float StepGait = 0.3f;

    /// <summary>
    /// Whether a foot landed as one <see cref="Animate"/> took the walk cycle from <paramref name="before"/> to
    /// <paramref name="after"/> (rad): it passed a multiple of π, the bottom of the bob, walking at a
    /// <paramref name="gait"/> of at least <see cref="StepGait"/>. An advance stays below π (a step a frame).
    /// </summary>
    public static bool Stepped(float before, float after, float gait) =>
        gait >= StepGait && (int)(before / MathF.PI) != (int)(after / MathF.PI);

    /// <summary>How fast (m/s²) the pieces of a broken mob fall (<see cref="Shatter"/>).</summary>
    public const float ShatterGravity = 12f;
    /// <summary>The lowest a piece's joint comes (m above the feet): it lands there and stays.</summary>
    public const float PieceRest = 0.08f;
    /// <summary>Over its last this many seconds a broken mob's pieces shrink to nothing.</summary>
    public const float ShrinkSeconds = 0.3f;

    /// <summary>
    /// The bones of a mob broken apart (the stomp) <paramref name="elapsed"/> s ago, with
    /// <paramref name="left"/> s to go: each bone a rigid piece leaving its pose at the stomp
    /// (<paramref name="from"/>, mesh space) about its joint (<paramref name="pivots"/>), thrown in its
    /// own direction drawn from <paramref name="seed"/> (a fixed number per mob) at up to
    /// <see cref="MobKindSettings.ShatterSpeed"/> sideways and <see cref="MobKindSettings.ShatterLift"/>
    /// up, tumbling at up to <see cref="MobKindSettings.ShatterSpinDegrees"/>, falling at
    /// <see cref="ShatterGravity"/> until its joint is down to <see cref="PieceRest"/>, where it lies still.
    /// Over the last <see cref="ShrinkSeconds"/> the pieces shrink to nothing. Writes <paramref name="bones"/>.
    /// </summary>
    public static void Shatter(ReadOnlySpan<Transform3D> from, ReadOnlySpan<Vector3> pivots, float elapsed, float left, float seed,
        MobKindSettings kind, Span<Transform3D> bones)
    {
        float t0 = MathF.Max(0f, elapsed), shrink = Math.Clamp(left / ShrinkSeconds, 0f, 1f);
        float spinMax = Mathf.DegToRad(kind.ShatterSpinDegrees);
        uint state = (uint)(Math.Clamp(seed, 0f, 1f) * 16777215f) * 747796405u + 2891336453u | 1u; // never 0, which xorshift keeps
        for (int b = 0; b < BoneCount; b++)
        {
            float heading = MathF.Tau * Random(ref state), out_ = kind.ShatterSpeed * (0.4f + 0.6f * Random(ref state));
            float up = kind.ShatterLift * (0.5f + 0.5f * Random(ref state));
            float z = 2f * Random(ref state) - 1f, around = MathF.Tau * Random(ref state), ring = MathF.Sqrt(MathF.Max(0f, 1f - z * z));
            var axis = new Vector3(ring * MathF.Cos(around), z, ring * MathF.Sin(around));
            float spin = spinMax * (0.5f + 0.5f * Random(ref state)) * (Random(ref state) < 0.5f ? -1f : 1f);

            Vector3 joint = from[b] * pivots[b];
            // Down to the rest height: the later root of joint.Y + up·t − g t²/2 = PieceRest.
            float drop = MathF.Max(0f, joint.Y - PieceRest);
            float landing = (up + MathF.Sqrt(up * up + 2f * ShatterGravity * drop)) / ShatterGravity;
            float t = MathF.Min(t0, landing);
            (float sin, float cos) = MathF.SinCos(heading);
            var moved = new Vector3(out_ * sin * t, up * t - 0.5f * ShatterGravity * t * t, out_ * cos * t);
            var turn = new Basis(axis, spin * t).Scaled(new Vector3(shrink, shrink, shrink));
            bones[b] = new Transform3D(turn, joint + moved - turn * joint) * from[b];
        }
    }

    /// <summary>The farthest (m) a broken mob's piece lands from where it stood, beyond the mesh's own reach (<see cref="Shatter"/>).</summary>
    public static float ShatterReach(MobKindSettings kind)
    {
        float up = MathF.Max(0f, kind.ShatterLift), high = ReachFactor * MathF.Max(0f, kind.Height);
        float landing = (up + MathF.Sqrt(up * up + 2f * ShatterGravity * high)) / ShatterGravity;
        return MathF.Max(0f, kind.ShatterSpeed) * landing + up * up / (2f * ShatterGravity);
    }

    // A number in [0, 1) from the stream (a 32-bit xorshift).
    private static float Random(ref uint state)
    {
        state ^= state << 13;
        state ^= state >> 17;
        state ^= state << 5;
        return (state >> 8) / 16777216f;
    }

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

        // The shock (a stun) is a layer on top, read by Pose: the springs above carry on under it.
        if (drive.Shock > 0f)
        {
            if (!(state.Shock > 0f))
                state.ShockTime = drive.ShockSeed;
            state.ShockTime += dt;
            state.Shock = drive.Shock;
        }
        else
            state.Shock = 0f;

        // The act (a layer read by Pose, like the shock): it blends in while the brain plays it and fades
        // out once it ends or is cut; another act waits until the fade is over.
        if (drive.Act != MobAct.None && (state.Act == drive.Act || !(state.ActBlend > 0f)))
        {
            state.Act = drive.Act;
            state.ActTime = drive.ActTime;
            state.ActLength = drive.ActLength;
            state.ActBlend = MathF.Min(1f, state.ActBlend + dt / ActBlendSeconds);
        }
        else if (state.Act != MobAct.None)
        {
            // The bob and the waddle play on as they fade; the spin holds where it was cut, and fades
            // to the nearest full turn (Pose).
            if (state.Act != MobAct.HeadSpin)
                state.ActTime += dt;
            state.ActBlend = MathF.Max(0f, state.ActBlend - dt / ActBlendSeconds);
            if (!(state.ActBlend > 0f))
                state = state with { Act = MobAct.None, ActBlend = 0f, ActTime = 0f, ActLength = 0f };
        }
    }

    /// <summary>
    /// The bone transforms (mesh space, <see cref="RigBone"/> order) of
    /// <paramref name="state"/> with <paramref name="anticipation"/> (0 … 1) for a
    /// mesh whose bones turn about <paramref name="pivots"/>. <c>default</c> state
    /// stands at rest with the arms hanging. A shock (<see cref="RigState.Shock"/>, a stun) lays
    /// on top, as if hit by electricity: every bone jitters by up to
    /// <see cref="MobKindSettings.ShockDegrees"/> at about <see cref="MobKindSettings.ShockHz"/>, each
    /// at its own rate and phase, the body flickers between squashes and stretches of
    /// <see cref="MobKindSettings.ShockSquash"/> and the arms jerk out from the sides by up to
    /// <see cref="MobKindSettings.ShockArmDegrees"/>, all scaled by the shock's strength. An act
    /// (<see cref="RigState.Act"/>, <see cref="MobActs"/>) lays on top too, blended in and out: the head bob
    /// nods the head to a beat with a dip of the knees, the waddle rolls the body left and right lifting
    /// the leg off the ground in turn, arms a little out, and the head spin turns the skull a full turn
    /// about its neck, eased in and out (cut off, it fades to the nearest full turn).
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
        bool shocked = state.Shock > 0f;
        if (shocked)
            squash += kind.ShockSquash * state.Shock * MathF.Sin(ShockWave(state, kind, ShockSquashRate, ShockSquashPhase));
        // The act: how far it shows (blend × its own ease in and out at the edges) and its parts.
        float act = 0f, nod = 0f, waddle = 0f, spin = 0f, kick = 0f, kickOut = 0f;
        if (state.Act != MobAct.None)
        {
            float t = state.ActTime, blend = Ease(state.ActBlend);
            act = blend * Ease(Math.Clamp(MathF.Min(t, state.ActLength - t) / ActEdgeSeconds, 0f, 1f));
            switch (state.Act)
            {
                case MobAct.HeadBob:
                    float beat = 0.5f * (1f - MathF.Cos(MathF.Tau * HeadBobHz * t));
                    nod = Mathf.DegToRad(HeadBobDegrees) * beat * act;
                    squash += HeadBobDip * beat * act;
                    break;
                case MobAct.Waddle:
                    waddle = MathF.Sin(MathF.Tau * WaddleHz * t) * act;
                    sway += Mathf.DegToRad(WaddleRollDegrees) * waddle;
                    break;
                case MobAct.HeadSpin:
                    // One eased full turn; shown as the turn's nearest angle, so a fade goes the short way
                    // to a full turn (the start, as a rotation) and never jumps.
                    float turn = MathF.Tau * Ease(state.ActLength > 0f ? Math.Clamp(t / state.ActLength, 0f, 1f) : 1f);
                    spin = Mathf.Wrap(turn, -MathF.PI, MathF.PI) * blend;
                    break;
                case MobAct.Kick:
                    // Its own curve starts and ends at rest: the blend only, not the edges' ease.
                    float u = state.ActLength > 0f ? Math.Clamp(t / state.ActLength, 0f, 1f) : 1f;
                    kick = KickSwing(u) * blend;
                    kickOut = Math.Clamp(kick / Mathf.DegToRad(KickThroughDegrees), 0f, 1f);
                    break;
            }
        }
        float up = Math.Clamp(1f - squash, 0.4f, 1.6f), across = 1f / MathF.Sqrt(up);
        var root = new Transform3D(new Basis(Vector3.Back, sway) * Basis.FromScale(new Vector3(across, up, across)), new Vector3(0f, bob, 0f));

        // Torso: the lean, and the shoulders twisting against the hips.
        float twist = g * Mathf.DegToRad(TwistDegrees) * sinPhase;
        Basis torsoTurn = new Basis(Vector3.Right, state.Lean.X - Mathf.DegToRad(KickLeanDegrees) * kickOut)
            * new Basis(Vector3.Back, state.Lean.Y) * new Basis(Vector3.Up, twist);
        if (shocked)
            torsoTurn *= Jitter(state, kind, RigBone.Torso);
        Transform3D torso = root * About(pivots[(int)RigBone.Torso], torsoTurn);
        bones[(int)RigBone.Torso] = torso;
        Basis headTurn = new Basis(Vector3.Right, state.Head.X + nod) * new Basis(Vector3.Back, state.Head.Y);
        if (spin != 0f)
            headTurn *= new Basis(Vector3.Up, spin);
        if (shocked)
            headTurn *= Jitter(state, kind, RigBone.Head);
        bones[(int)RigBone.Head] = torso * About(pivots[(int)RigBone.Head], headTurn);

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
        Basis armL = new Basis(Vector3.Right, swing * forwardShare + back) * new Basis(Vector3.Back, -(hang - flap));
        Basis armR = new Basis(Vector3.Right, -swing * forwardShare + back) * new Basis(Vector3.Back, hang + flap);
        if (shocked)
        {
            // Jerked out from the sides (towards the T-pose, less hanging), each arm in its own rhythm.
            armL = armL * new Basis(Vector3.Back, ArmJerk(state, kind, RigBone.ArmL)) * Jitter(state, kind, RigBone.ArmL);
            armR = armR * new Basis(Vector3.Back, -ArmJerk(state, kind, RigBone.ArmR)) * Jitter(state, kind, RigBone.ArmR);
        }
        if (waddle != 0f)
        {
            // A little out from the sides while it waddles, like a penguin's.
            float armsOut = Mathf.DegToRad(WaddleArmDegrees) * act;
            armL *= new Basis(Vector3.Back, armsOut);
            armR *= new Basis(Vector3.Back, -armsOut);
        }
        if (kickOut > 0f)
        {
            float armsOut = Mathf.DegToRad(KickArmDegrees) * kickOut;
            armL *= new Basis(Vector3.Back, armsOut);
            armR *= new Basis(Vector3.Back, -armsOut);
        }
        bones[(int)RigBone.ArmL] = torso * About(pivots[(int)RigBone.ArmL], armL);
        bones[(int)RigBone.ArmR] = torso * About(pivots[(int)RigBone.ArmR], armR);

        // Legs: swinging along the walk (the left one forward first), tucked forward in the air.
        var axis = new Vector3(-dir.Y, 0f, dir.X); // turns the hanging leg towards dir
        float legSwing = g * Mathf.DegToRad(kind.LegSwingDegrees) * sinPhase;
        Basis tuck = new(Vector3.Right, -Mathf.DegToRad(LegTuckDegrees) * state.Arms);
        Basis legL = tuck * new Basis(axis, legSwing), legR = tuck * new Basis(axis, -legSwing);
        if (waddle != 0f)
        {
            // Stepping on the spot: rolled onto one leg (a roll to its right, +, stands on the right leg),
            // it lifts the other forward.
            float step = Mathf.DegToRad(WaddleLegDegrees);
            legL *= new Basis(Vector3.Left, step * MathF.Max(0f, waddle));
            legR *= new Basis(Vector3.Left, step * MathF.Max(0f, -waddle));
        }
        if (kick != 0f)
            legR *= new Basis(Vector3.Left, kick); // + forward, as the waddle lifts it
        if (shocked)
        {
            legL *= Jitter(state, kind, RigBone.LegL);
            legR *= Jitter(state, kind, RigBone.LegR);
        }
        bones[(int)RigBone.LegL] = root * About(pivots[(int)RigBone.LegL], legL);
        bones[(int)RigBone.LegR] = root * About(pivots[(int)RigBone.LegR], legR);
    }

    // The shock's rhythm: each bone's jitter at its own share of ShockHz (two axes, two rates) and
    // phase (golden-angle steps), so no two bones move in step; the squash and the arms' jerks apart.
    private static readonly float[] ShockRates = [1.00f, 1.17f, 0.89f, 1.08f, 0.94f, 1.23f];
    private const float ShockSecondRate = 0.83f, ShockSecondPhase = 1.3f, GoldenAngle = 2.39996f;
    private const float ShockSquashRate = 0.71f, ShockSquashPhase = 0.4f, ShockArmRate = 0.53f;

    // The phase (rad) of a shock wave at rate × ShockHz plus phase, on the rig's shock clock.
    private static float ShockWave(in RigState state, MobKindSettings kind, float rate, float phase) =>
        MathF.Tau * kind.ShockHz * rate * state.ShockTime + phase;

    // A bone's jitter: a small turn about its own right and front axes, scaled by the shock's strength.
    private static Basis Jitter(in RigState state, MobKindSettings kind, RigBone bone)
    {
        int b = (int)bone;
        float amount = Mathf.DegToRad(kind.ShockDegrees) * state.Shock, phase = b * GoldenAngle;
        float x = amount * MathF.Sin(ShockWave(state, kind, ShockRates[b], phase));
        float z = amount * MathF.Sin(ShockWave(state, kind, ShockRates[b] * ShockSecondRate, phase + ShockSecondPhase));
        return new Basis(Vector3.Right, x) * new Basis(Vector3.Back, z);
    }

    // How far (rad) an arm is jerked out from hanging: three quarters steady, a quarter jerking, scaled by the shock.
    private static float ArmJerk(in RigState state, MobKindSettings kind, RigBone arm) =>
        Mathf.DegToRad(kind.ShockArmDegrees) * state.Shock
        * (0.75f + 0.25f * MathF.Sin(ShockWave(state, kind, ShockRates[(int)arm] * ShockArmRate, (int)arm * GoldenAngle)));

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

    /// <summary>
    /// The kicking leg's swing (radians, + forward) at <paramref name="u"/> (0 … 1) of the kick: eased back
    /// until 0.1 before the contact (<see cref="MobActs.KickContactShare"/>), whipped through to the
    /// follow-through 0.05 after it, then eased down to rest at the end. Zero at both ends.
    /// </summary>
    public static float KickSwing(float u)
    {
        float back = -Mathf.DegToRad(KickBackDegrees), through = Mathf.DegToRad(KickThroughDegrees);
        float wound = MobActs.KickContactShare - 0.1f, swung = MobActs.KickContactShare + 0.05f;
        if (u < wound)
            return back * Ease(u / wound);
        if (u < swung)
            return Mathf.Lerp(back, through, Ease((u - wound) / (swung - wound)));
        return through * (1f - Ease((u - swung) / (1f - swung)));
    }
}
