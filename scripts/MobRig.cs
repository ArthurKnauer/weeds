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
    /// <summary>The head's look at its target (<see cref="RigDrive.Look"/>), eased: x yaw (rad, + to its left), y pitch (rad, + up), within <see cref="MobRig.LookYawDegrees"/> and <see cref="MobRig.LookPitchDegrees"/>.</summary>
    public Vector2 Look;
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
    /// The kick layer (<see cref="MobAction.Kick"/>): how far it is blended in (0 … 1, eased in
    /// <see cref="MobRig.Pose"/>), its clock (s into the swing) and the swing's length (s; 0: no kick shows).
    /// A cut kick (a stun) fades out over <see cref="MobRig.KickBlendSeconds"/>.
    /// </summary>
    public float KickBlend, KickTime, KickLength;
    public float Charge, ChargeRate;
    public float Slide;
    /// <summary>The arms reaching forward to hold a ball (<see cref="RigDrive.Hold"/>), eased: 0 not holding … 1 holding.</summary>
    public float Hold;
    /// <summary>Right arm raised to ask for a pass (0 … 1), eased independently of both-arm poses.</summary>
    public float Call;
    /// <summary>
    /// The celebration after a goal (<see cref="SoccerCelebration"/>), as driven (<see cref="RigDrive.Jacks"/>): the jumping
    /// jacks' weight (0 … 1) and their clock (s into them), and the hung head's weight (0 … 1).
    /// </summary>
    public float Jacks, JackTime, Gloom;
}

/// <summary>
/// What drives a rig this frame: how the mob moves, faces and lifts off (<see cref="MobStore"/>; the crouch
/// before a jump, <paramref name="Anticipation"/> 0 … 1, which no brain plays since the copied jump went), how
/// strong its shock is (a stun, <see cref="MobPose.ShockOf"/>; 0 none), with a fixed number in [0, 1) per mob
/// that offsets its shock's clock (<see cref="RigState.ShockTime"/>, <see cref="MobStore.ShockSeed"/>), and its
/// kick's swing (<see cref="MobStore.SwingLeft"/>): its time in (s) and its length (s; 0: not swinging). After a goal
/// (<see cref="SoccerCelebration.Pose(MobStore, int)"/>): the jumping jacks' weight (<paramref name="Jacks"/>, 0 … 1, already
/// eased in and out) and clock (<paramref name="JackTime"/>, s into them), and the hung head's weight (<paramref name="Gloom"/>).
/// </summary>
public readonly record struct RigDrive(Vector2 Velocity, float Heading, float Lift, float Anticipation, float Shock = 0f, float ShockSeed = 0f,
    float KickTime = 0f, float KickLength = 0f, float Charge = 0f, float Slide = 0f, Vector2 Look = default, float Hold = 0f,
    float Jacks = 0f, float JackTime = 0f, float Gloom = 0f, float Call = 0f);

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

    /// <summary>How long (s) the kick layer takes to blend in, and a cut one to fade out.</summary>
    public const float KickBlendSeconds = 0.25f;

    /// <summary>The head's turn limits against the body (degrees): yaw to either side, pitch up or down.</summary>
    public const float LookYawDegrees = 80f, LookPitchDegrees = 45f;

    /// <summary>How fast (s, time constant) the held-ball arm pose (<see cref="RigState.Hold"/>) eases in and out.</summary>
    public const float HoldSeconds = 0.15f;

    /// <summary>
    /// The arms holding a ball in front of the chest (<see cref="RigDrive.Hold"/>): each upper arm lifted this far forward
    /// from hanging, and left this far from the T-pose in the roll about the body's front axis (a little less than hanging,
    /// so the hands meet at the ball's sides). The rig's arms are one bone each, with no forearm to bend.
    /// </summary>
    public const float HoldPitchDegrees = 80f, HoldRollDegrees = 62f;

    /// <summary>The share of the held-ball pose that shows: the eased <paramref name="hold"/>, given up as the punt's kick layer (<paramref name="kickBlend"/>) comes in.</summary>
    public static float HoldShare(float hold, float kickBlend) => Math.Clamp(hold, 0f, 1f) * (1f - Math.Clamp(kickBlend, 0f, 1f));

    /// <summary>The arm (<paramref name="left"/> or right) holding a ball, in the arm bone's frame.</summary>
    public static Basis HoldArm(bool left)
    {
        float roll = Mathf.DegToRad(HoldRollDegrees);
        return new Basis(Vector3.Right, -Mathf.DegToRad(HoldPitchDegrees)) * new Basis(Vector3.Back, left ? -roll : roll);
    }

    /// <summary>Jumping jacks (<see cref="RigDrive.Jacks"/>) per second: one is out (legs apart, arms up) and back in.</summary>
    public const float JackHz = 2f;
    /// <summary>
    /// A jumping jack's shape: each arm swings in the body's front plane from hanging to this far above level (degrees), the legs
    /// spread this far each (degrees), and each of its two hops (out, in) lifts the body this high (m, mesh space): about a quarter
    /// second in the air, as gravity has it.
    /// </summary>
    public const float JackArmUpDegrees = 60f, JackLegDegrees = 16f, JackHopMetres = 0.08f;
    /// <summary>The hung head (<see cref="RigDrive.Gloom"/>): the head pitched down this far (degrees), the shoulders slumped forward this far.</summary>
    public const float HangHeadDegrees = 38f, HangShoulderDegrees = 8f;

    /// <summary>
    /// A jumping jack at <paramref name="time"/> s into them: how far it is open (0 legs together and arms hanging … 1 legs apart and
    /// arms up; a cosine, open at half a jack) and how high it hops (0 on the ground … 1 at the top, landing apart at half a jack and
    /// together at its end).
    /// </summary>
    public static (float Open, float Hop) JackCycle(float time)
    {
        float angle = MathF.Tau * JackHz * MathF.Max(0f, time);
        return (0.5f - 0.5f * MathF.Cos(angle), MathF.Abs(MathF.Sin(angle)));
    }

    /// <summary>The arm (<paramref name="left"/> or right) of a jumping jack <paramref name="open"/> (<see cref="JackCycle"/>), in the arm bone's frame: from hanging up beside the head, sideways (a Y: the big heads hide hands met overhead).</summary>
    public static Basis JackArm(bool left, float open)
    {
        float hang = Mathf.DegToRad(ArmHangDegrees), down = hang - open * (hang + Mathf.DegToRad(JackArmUpDegrees));
        return new Basis(Vector3.Back, left ? -down : down);
    }

    /// <summary>How fast (s, time constant) the head's look eases towards its target.</summary>
    public const float LookSeconds = 0.12f;

    /// <summary>Beyond this yaw (degrees) a target is behind: the head keeps the side it looks to instead of flipping at the seam.</summary>
    private const float LookBehindDegrees = 150f;

    /// <summary>
    /// The look (x yaw, + to the left; y pitch, + up; rad) at a target <paramref name="local"/> to the head, in the body's frame
    /// (x: to its left, y: up, z: forward), clamped to <see cref="LookYawDegrees"/> and <see cref="LookPitchDegrees"/>.
    /// A target far behind (beyond <see cref="LookBehindDegrees"/>) takes the side of <paramref name="previousYaw"/>, so
    /// the head doesn't jump from one side to the other at the 180 degree seam. A target on the head looks forward.
    /// </summary>
    public static Vector2 LookAngles(Vector3 local, float previousYaw)
    {
        float yawLimit = Mathf.DegToRad(LookYawDegrees), pitchLimit = Mathf.DegToRad(LookPitchDegrees);
        float flat = MathF.Sqrt(local.X * local.X + local.Z * local.Z);
        if (flat < 1e-4f && MathF.Abs(local.Y) < 1e-4f)
            return default;
        float yaw = flat < 1e-4f ? 0f : MathF.Atan2(local.X, local.Z);
        if (MathF.Abs(yaw) > Mathf.DegToRad(LookBehindDegrees) && previousYaw != 0f)
            yaw = MathF.Sign(previousYaw) * yawLimit;
        float pitch = MathF.Atan2(local.Y, flat);
        return new Vector2(Math.Clamp(yaw, -yawLimit, yawLimit), Math.Clamp(pitch, -pitchLimit, pitchLimit));
    }

    /// <summary>The share of the kick's swing (<see cref="MobAction.Kick"/>) at which the foot meets the pumpkin.</summary>
    public const float KickContactShare = 0.55f;

    // The kick (MobAction.Kick): the right leg back KickBackDegrees by shortly before the contact, through to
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
        state.Slide = Math.Clamp(drive.Slide, 0f, 1f);
        state.Hold += (Math.Clamp(drive.Hold, 0f, 1f) - state.Hold) * (1f - MathF.Exp(-dt / HoldSeconds));
        // The celebration comes eased (SoccerCelebration): taken as it is, like the slide.
        state.Jacks = Math.Clamp(drive.Jacks, 0f, 1f);
        state.JackTime = drive.JackTime;
        state.Gloom = Math.Clamp(drive.Gloom, 0f, 1f);
        state.Look += (drive.Look - state.Look) * (1f - MathF.Exp(-dt / LookSeconds));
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
        state.Call = Mathf.Lerp(state.Call, Mathf.Clamp(drive.Call, 0f, 1f), 1f - Mathf.Exp(-8f * dt));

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

        Spring(ref state.Charge, ref state.ChargeRate, Math.Clamp(drive.Charge, 0f, 1f), 3f, 0.5f, dt);

        // The kick (a layer read by Pose, like the shock): it blends in while the brain swings and fades
        // out once the swing ends or is cut, playing on as it fades.
        if (drive.KickLength > 0f)
        {
            state.KickTime = drive.KickTime;
            state.KickLength = drive.KickLength;
            state.KickBlend = MathF.Min(1f, state.KickBlend + dt / KickBlendSeconds);
        }
        else if (state.KickLength > 0f)
        {
            state.KickTime += dt;
            state.KickBlend = MathF.Max(0f, state.KickBlend - dt / KickBlendSeconds);
            if (!(state.KickBlend > 0f))
                state = state with { KickBlend = 0f, KickTime = 0f, KickLength = 0f };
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
    /// <see cref="MobKindSettings.ShockArmDegrees"/>, all scaled by the shock's strength. A kick
    /// (<see cref="RigState.KickLength"/>) lays on top too, blended in and out: the right leg swings back,
    /// through and down (<see cref="KickSwing"/>), the arms fling out and the body leans back. After a goal, jumping jacks
    /// (<see cref="RigState.Jacks"/>: the hops, the arms swung up sideways, the legs apart, <see cref="JackCycle"/>) or a hung head
    /// (<see cref="RigState.Gloom"/>: the head pitched down, the look given up, the shoulders slumped) blend in on top by their weights.
    /// </summary>
    public static void Pose(in RigState state, float anticipation, MobKindSettings kind, ReadOnlySpan<Vector3> pivots, Span<Transform3D> bones)
    {
        float slide = state.Slide;
        float g = state.Gait * (1f - slide), sinPhase = MathF.Sin(state.Phase);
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
        // The kick: its own curve starts and ends at rest, scaled by the blend.
        float kick = 0f, kickOut = 0f;
        if (state.KickLength > 0f)
        {
            float u = Math.Clamp(state.KickTime / state.KickLength, 0f, 1f);
            kick = KickSwing(u) * Ease(state.KickBlend);
            kickOut = Math.Clamp(kick / Mathf.DegToRad(KickThroughDegrees), 0f, 1f);
        }
        // A jumping jack (after a goal): the hops lift the body, the arms and legs open and close below.
        float jacks = state.Jacks, gloom = state.Gloom;
        (float jackOpen, float jackHop) = jacks > 0f ? JackCycle(state.JackTime) : (0f, 0f);
        float up = Math.Clamp(1f - squash, 0.4f, 1.6f), across = 1f / MathF.Sqrt(up);
        var root = new Transform3D(new Basis(Vector3.Back, sway) * Basis.FromScale(new Vector3(across, up, across)),
            new Vector3(0f, bob - 0.48f * slide + jacks * JackHopMetres * jackHop, 0f));

        // Torso: the lean, and the shoulders twisting against the hips.
        float twist = g * Mathf.DegToRad(TwistDegrees) * sinPhase;
        Basis torsoTurn = new Basis(Vector3.Right, state.Lean.X * (1f - slide) - Mathf.DegToRad(KickLeanDegrees) * kickOut - Mathf.DegToRad(68f) * slide
                + Mathf.DegToRad(HangShoulderDegrees) * gloom)
            * new Basis(Vector3.Back, state.Lean.Y * (1f - slide)) * new Basis(Vector3.Up, twist);
        if (shocked)
            torsoTurn *= Jitter(state, kind, RigBone.Torso);
        Transform3D torso = root * About(pivots[(int)RigBone.Torso], torsoTurn);
        bones[(int)RigBone.Torso] = torso;
        // The look turns the head on top of that (yaw about the neck, then pitch: up is negative nod), given up in a slide
        // and as the head hangs (after a goal conceded: pitched down, + is a nod).
        float looking = (1f - slide) * (1f - gloom);
        Basis headTurn = new Basis(Vector3.Up, state.Look.X * looking)
            * new Basis(Vector3.Right, state.Head.X * (1f - slide) - state.Look.Y * looking + Mathf.DegToRad(15f) * slide + Mathf.DegToRad(HangHeadDegrees) * gloom)
            * new Basis(Vector3.Back, state.Head.Y);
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
        float hang = Mathf.DegToRad(ArmHangDegrees) * (1f - ArmsUpFactor * state.Arms)
            - Mathf.DegToRad(ArmHangDegrees + 45f) * state.Charge;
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
        if (kickOut > 0f)
        {
            float armsOut = Mathf.DegToRad(KickArmDegrees) * kickOut;
            armL *= new Basis(Vector3.Back, armsOut);
            armR *= new Basis(Vector3.Back, -armsOut);
        }
        if (slide > 0f)
        {
            armL = armL.Slerp(new Basis(Vector3.Back, -0.45f) * new Basis(Vector3.Right, -0.4f), slide);
            armR = armR.Slerp(new Basis(Vector3.Back, 0.45f) * new Basis(Vector3.Right, -0.4f), slide);
        }
        float holdShare = HoldShare(state.Hold, state.KickBlend);
        if (holdShare > 0f)
        {
            armL = armL.Slerp(HoldArm(true), holdShare);
            armR = armR.Slerp(HoldArm(false), holdShare);
        }
        if (jacks > 0f)
        {
            armL = armL.Slerp(JackArm(true, jackOpen), jacks);
            armR = armR.Slerp(JackArm(false, jackOpen), jacks);
        }
        float call = state.Call * (1f - slide) * (1f - Math.Clamp(state.Charge, 0f, 1f)) * (1f - state.KickBlend);
        if (!shocked && call > 0f) armR = armR.Slerp(JackArm(false, 1f), call);
        bones[(int)RigBone.ArmL] = torso * About(pivots[(int)RigBone.ArmL], armL);
        bones[(int)RigBone.ArmR] = torso * About(pivots[(int)RigBone.ArmR], armR);

        // Legs: swinging along the walk (the left one forward first), tucked forward in the air.
        var axis = new Vector3(-dir.Y, 0f, dir.X); // turns the hanging leg towards dir
        float legSwing = g * Mathf.DegToRad(kind.LegSwingDegrees) * sinPhase;
        Basis tuck = new(Vector3.Right, -Mathf.DegToRad(LegTuckDegrees) * state.Arms);
        Basis legL = tuck * new Basis(axis, legSwing), legR = tuck * new Basis(axis, -legSwing);
        if (slide > 0f)
        {
            legL = legL.Slerp(new Basis(Vector3.Left, Mathf.DegToRad(55f)) * new Basis(Vector3.Back, 0.3f), slide);
            legR = legR.Slerp(new Basis(Vector3.Left, Mathf.DegToRad(85f)), slide);
        }
        if (jacks > 0f)
        {
            // Apart: each foot out to its own side (the left one to +X), about the body's front axis.
            float apart = Mathf.DegToRad(JackLegDegrees) * jackOpen;
            legL = legL.Slerp(new Basis(Vector3.Back, apart), jacks);
            legR = legR.Slerp(new Basis(Vector3.Back, -apart), jacks);
        }
        if (kick != 0f)
            legR *= new Basis(Vector3.Left, kick); // + forward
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
    /// until 0.1 before the contact (<see cref="KickContactShare"/>), whipped through to the
    /// follow-through 0.05 after it, then eased down to rest at the end. Zero at both ends.
    /// </summary>
    public static float KickSwing(float u)
    {
        float back = -Mathf.DegToRad(KickBackDegrees), through = Mathf.DegToRad(KickThroughDegrees);
        float wound = KickContactShare - 0.1f, swung = KickContactShare + 0.05f;
        if (u < wound)
            return back * Ease(u / wound);
        if (u < swung)
            return Mathf.Lerp(back, through, Ease((u - wound) / (swung - wound)));
        return through * (1f - Ease((u - swung) / (1f - swung)));
    }
}
