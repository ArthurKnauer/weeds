using System;
using Godot;

namespace Meadow;

/// <summary>What drives Death this frame: the player's velocity (scene, m/s), heading, whether it is in the air on foot (jumping or falling, not flying), crouching and flying.</summary>
/// <param name="LookAt">Where Death looks: the point to look at relative to its head, in the body's frame (+Z ahead, +X its left, +Y up), or null for nothing (see <see cref="DeathGaze"/>).</param>
public readonly record struct DeathDrive(Vector3 Velocity, float Heading, bool Airborne, bool Crouching, bool Flying = false, Vector3? LookAt = null);

/// <summary>
/// Where Death's head looks: the players' look (<see cref="MobRig.LookAngles"/>, clamped to
/// <see cref="MobRig.LookYawDegrees"/> and <see cref="MobRig.LookPitchDegrees"/>, keeping its side for a point behind) and
/// their easing (<see cref="MobRig.LookSeconds"/>), so Death watches the ball as they do. Angles in radians, yaw + toward
/// the body's left, pitch + looking up.
/// </summary>
public static class DeathGaze
{
    /// <summary>The gaze to head for: at the point (head to point, body's frame) within the limits, straight ahead with no point.</summary>
    public static (float Yaw, float Pitch) Target(Vector3? offset, float previousYaw = 0f)
    {
        if (offset is not Vector3 o)
            return (0f, 0f);
        Vector2 look = MobRig.LookAngles(o, previousYaw);
        return (look.X, look.Y);
    }

    /// <summary>One step of an angle toward its target, eased as the players' look. dt ≤ 0 changes nothing.</summary>
    public static float Ease(float current, float target, float dt)
        => dt <= 0f ? current : current + (target - current) * (1f - MathF.Exp(-dt / MobRig.LookSeconds));
}

/// <summary>
/// The procedural animation of the player's body, Death (assets/player/death.glb, from
/// death.blend by tools/export_death.py): a hooded robe with no legs and a scythe. Model
/// space is the GLB's at the rest pose: +Z its front, +X its left, +Y up. It floats
/// <see cref="Hover"/> above the feet, bobbing; the whole body leans into where it moves
/// (<see cref="Lean"/>; flying, <see cref="FlyLean"/> forward whatever the speed) and squashes and stretches (<see cref="Squash"/>: stretched rising and
/// falling, squashed on landing with a bounce back past rest, and while crouching). Two main
/// bones, <c>Head.0</c> and <c>Torso.0</c>, turn on their own springs (<see cref="Head"/>,
/// <see cref="Torso"/>: the head lags the lean, both twist with the swing); the chains below
/// them (<c>Head.1–3</c>, the hood's tip, and <c>Torso.1–2</c>, the robe's tail) jiggle after
/// them on slow underdamped springs, each link following the one above and thrown by the
/// body's acceleration and turns (<see cref="HeadLinks"/>, <see cref="TorsoLinks"/>). The
/// <c>Weapon</c> bone swings with the attack's slash (<see cref="Swing"/>).
/// Plain data and maths, so it is tested without the scene; <see cref="PlayerAvatar"/> applies it.
/// </summary>
public sealed class DeathRig
{
    // The shape of the motion (radians, metres in the scene, seconds, Hz).
    public const float HoverHeight = 0.35f, CrouchHover = 0.12f; // the robe's hem above the feet
    public const float BobAmplitude = 0.05f, BobHz = 0.6f;
    /// <summary>
    /// Walking on the ground (<see cref="PlayerAvatar.GroundedStyle"/>): the body bobs up off the ground once a stride of
    /// <see cref="WalkStride"/> m, on a squared sine (0 at each footfall, <see cref="WalkBobAmplitude"/> between), its height
    /// eased in with the walking speed up to <see cref="WalkBobFullSpeed"/> (m/s): none standing.
    /// </summary>
    public const float WalkBobAmplitude = 0.06f, WalkStride = 1.4f, WalkBobFullSpeed = 1.5f;
    public const float LeanPerSpeed = 0.06f, LeanPerAcceleration = 0.02f, LeanMax = 0.45f; // per m/s, per m/s²
    /// <summary>Flying, the body leans this far forward (60°), the speed's lean replaced and the acceleration's added.</summary>
    public const float FlyLean = MathF.PI / 3f;
    public const float CrouchSquash = 0.28f, StretchPerSpeed = 0.03f, StretchMax = 0.22f, LandSquashPerSpeed = 1.4f, SquashMax = 0.5f;
    public const float JiggleHz = 1.3f, JiggleDamping = 0.18f, JiggleInertia = 0.012f, LinkMax = 0.7f;
    /// <summary>The swing's sides: the weapon's turn about the vertical (0 at rest, on its right; π/2 ahead).</summary>
    public const float SwingLeft = 2.6f, SwingRight = -0.7f;
    /// <summary>How long the weapon takes to reach the slash's start (from rest), how long it stays at its end before going back.</summary>
    public const float WindUpSeconds = 0.06f, HoldSeconds = 0.18f;
    /// <summary>How far the scythe's staff tips down to level during a swing (rad, about the body's forward axis).</summary>
    public const float SwingTilt = 0.55f;
    /// <summary>The body's and the head's twist with the weapon's turn.</summary>
    public const float TorsoTwist = 0.2f, HeadTwist = 0.12f;

    /// <summary>The eased velocity (scene, m/s) and its rate: the body's acceleration.</summary>
    public Vector3 Velocity, Acceleration;
    /// <summary>The whole body's lean as a rotation vector (model space: x pitches forward, z rolls to its right).</summary>
    public Vector3 Lean, LeanRate;
    /// <summary>The squash (+, a share of the height) or stretch (−).</summary>
    public float Squash, SquashRate;
    /// <summary>The crouch eased in: 0 standing … 1 crouched.</summary>
    public float Crouch, CrouchRate;
    /// <summary>The bob's phase (rad).</summary>
    public float BobPhase;
    /// <summary>The walk's bob: its phase (rad, a stride per π) and its height eased in with the speed (0 … 1).</summary>
    public float WalkPhase, WalkShare;
    /// <summary>The main bones' turns about the neck (rotation vectors, model space).</summary>
    public Vector3 Head, HeadRate, Torso, TorsoRate;
    /// <summary>The weapon's turn about the vertical (rad, + toward its left) and its staff's tip toward level (0 … 1).</summary>
    public float WeaponYaw, WeaponYawRate, WeaponTilt, WeaponTiltRate;
    /// <summary>Where the head looks, eased (<see cref="DeathGaze"/>): yaw (+ left) and pitch (+ up), relative to the body.</summary>
    public float GazeYaw, GazePitch;

    private readonly Chain _head, _torso;
    private SlashTiming _slash;
    private float _swingTime = float.MaxValue, _swingStart, _swingFrom, _swingTo;
    private float _heading, _lastVelocityY;
    private bool _started, _airborne;

    /// <summary>
    /// A rig whose chains' links point along <paramref name="headLinks"/> (<c>Head.1</c>…) and
    /// <paramref name="torsoLinks"/> (<c>Torso.1</c>…) at rest, model space (unit or not).
    /// </summary>
    public DeathRig(ReadOnlySpan<Vector3> headLinks, ReadOnlySpan<Vector3> torsoLinks)
    {
        _head = new Chain(headLinks);
        _torso = new Chain(torsoLinks);
    }

    /// <summary>Each link's turn against the one above it (rotation vectors, model space): <c>Head.1</c>… and <c>Torso.1</c>….</summary>
    public ReadOnlySpan<Vector3> HeadLinks => _head.Local;
    public ReadOnlySpan<Vector3> TorsoLinks => _torso.Local;

    /// <summary>The robe's hem above the feet now (m): the hover, lowered by the crouch, bobbing.</summary>
    public float Hover => Mathf.Lerp(HoverHeight, CrouchHover, Crouch) + BobAmplitude * MathF.Sin(BobPhase);

    /// <summary>The walk's bob now (m above the feet, before the avatar's size): <see cref="WalkBobAmplitude"/> × sin² of the stride's phase.</summary>
    public float WalkBob
    {
        get
        {
            float sin = MathF.Sin(WalkPhase);
            return WalkBobAmplitude * WalkShare * sin * sin;
        }
    }

    /// <summary>The weapon sweeps through the slash now (after its wind-up, until a little past the
    /// sweep's end, as the springs carry it on): when its trail is drawn (<see cref="WeaponTrail"/>).</summary>
    public bool Sweeping => _swingTime >= WindUpSeconds && _swingTime < WindUpSeconds + SlashTiming.SweepSeconds + SweepCarry;
    private const float SweepCarry = 0.05f;

    /// <summary>Which way the last slash went (<see cref="SlashTiming.Direction"/>: 1 left to right, −1 back; 0 none yet).</summary>
    public float SwingDirection => _slash.Direction;

    /// <summary>
    /// The player attacked: the weapon goes to the slash's start and sweeps to its end in the
    /// slash's time (<see cref="SlashTiming"/>, the same alternation as the trail on the screen:
    /// first left to right, then back), stays there a moment and swings home.
    /// </summary>
    public void Swing()
    {
        _slash.Start();
        _swingTime = 0f;
        _swingStart = WeaponYaw;
        (_swingFrom, _swingTo) = _slash.Direction > 0f ? (SwingLeft, SwingRight) : (SwingRight, SwingLeft);
    }

    /// <summary>Advances the rig by <paramref name="dt"/> s toward what <paramref name="drive"/> says; dt ≤ 0 changes nothing.</summary>
    public void Step(in DeathDrive drive, float dt)
    {
        if (!_started)
        {
            _started = true;
            _heading = drive.Heading;
            Velocity = drive.Velocity;
            _airborne = drive.Airborne;
        }
        if (dt <= 0f)
            return;

        // The body's motion, eased, in its own frame (+Z ahead, +X its left).
        MobRig.Spring(ref Velocity.X, ref Acceleration.X, drive.Velocity.X, 4f, 1f, dt);
        MobRig.Spring(ref Velocity.Y, ref Acceleration.Y, drive.Velocity.Y, 4f, 1f, dt);
        MobRig.Spring(ref Velocity.Z, ref Acceleration.Z, drive.Velocity.Z, 4f, 1f, dt);
        var toModel = new Basis(Vector3.Up, -drive.Heading);
        Vector3 local = toModel * Velocity, push = toModel * Acceleration;
        float turn = Mathf.AngleDifference(_heading, drive.Heading);
        _heading = drive.Heading;

        // The bob, and its acceleration for the chains.
        BobPhase = Mathf.PosMod(BobPhase + dt * MathF.Tau * BobHz, MathF.Tau);
        float bobOmega = MathF.Tau * BobHz;
        push.Y -= BobAmplitude * bobOmega * bobOmega * MathF.Sin(BobPhase);

        // The walk's bob: a squared sine per stride, as high as the speed allows, eased (no jump when it starts or stops).
        float walking = new Vector2(drive.Velocity.X, drive.Velocity.Z).Length();
        WalkPhase = Mathf.PosMod(WalkPhase + dt * MathF.PI * walking / WalkStride, MathF.PI);
        WalkShare += (Math.Clamp(walking / WalkBobFullSpeed, 0f, 1f) - WalkShare) * (1f - MathF.Exp(-4f * dt));

        // The lean into the motion (forward, to the side it moves to), overshooting when it stops;
        // flying, far forward like a diver, still rocked by the acceleration.
        var lean = new Vector3(
            drive.Flying
                ? FlyLean + Math.Clamp(push.Z * LeanPerAcceleration, -LeanMax, LeanMax)
                : Math.Clamp(local.Z * LeanPerSpeed + push.Z * LeanPerAcceleration, -LeanMax, LeanMax), 0f,
            Math.Clamp(-local.X * LeanPerSpeed - push.X * LeanPerAcceleration, -LeanMax, LeanMax));
        Spring(ref Lean, ref LeanRate, lean, 2.2f, 0.45f, dt);

        // Squash and stretch: crouching squashes, the air stretches with the speed, landing kicks a squash.
        MobRig.Spring(ref Crouch, ref CrouchRate, drive.Crouching ? 1f : 0f, 3f, 0.8f, dt);
        if (_airborne && !drive.Airborne)
            SquashRate += LandSquashPerSpeed * Math.Clamp(-_lastVelocityY, 0f, 12f);
        _airborne = drive.Airborne;
        _lastVelocityY = drive.Velocity.Y;
        float squash = drive.Airborne ? -MathF.Min(StretchMax, MathF.Abs(drive.Velocity.Y) * StretchPerSpeed) : CrouchSquash * Crouch;
        MobRig.Spring(ref Squash, ref SquashRate, squash, 4.5f, 0.3f, dt);
        Squash = Math.Clamp(Squash, -SquashMax, SquashMax);

        StepWeapon(dt);

        // The head turns toward what it looks at (within the limits), smoothly.
        (float gazeYaw, float gazePitch) = DeathGaze.Target(drive.LookAt, GazeYaw);
        GazeYaw = DeathGaze.Ease(GazeYaw, gazeYaw, dt);
        GazePitch = DeathGaze.Ease(GazePitch, gazePitch, dt);

        // The main bones: the head keeps looking ahead against the lean, a little late (or where it looks); both twist with the swing.
        // A bone's positive turn about X tips the head down, so the pitch (+ up) enters negated.
        Spring(ref Head, ref HeadRate, new Vector3(-0.5f * Lean.X - GazePitch, HeadTwist * WeaponYaw + GazeYaw, -0.5f * Lean.Z), 3f, 0.35f, dt);
        Spring(ref Torso, ref TorsoRate, new Vector3(0f, TorsoTwist * WeaponYaw, 0f), 3f, 0.4f, dt);

        // The chains jiggle after their main bone, the lean, the turn and the push.
        _head.Step(Lean + Head, turn, push, dt);
        _torso.Step(Lean + Torso, turn, push, dt);
    }

    private void StepWeapon(float dt)
    {
        float sweep = SlashTiming.SweepSeconds, swing = WindUpSeconds + sweep;
        if (_swingTime < swing)
        {
            // Scripted: to the start, then the sweep (fast, easing out); the springs keep its speed after.
            _swingTime += dt;
            float t = _swingTime;
            float yaw = t < WindUpSeconds
                ? Mathf.Lerp(_swingStart, _swingFrom, Smooth(t / WindUpSeconds))
                : Mathf.Lerp(_swingFrom, _swingTo, 1f - Square(1f - MathF.Min(1f, (t - WindUpSeconds) / sweep)));
            WeaponYawRate = (yaw - WeaponYaw) / dt;
            WeaponYaw = yaw;
            WeaponTilt = MathF.Min(1f, WeaponTilt + dt / WindUpSeconds);
            WeaponTiltRate = 0f;
            return;
        }
        if (_swingTime < float.MaxValue)
            _swingTime += dt;
        bool holding = _swingTime < swing + HoldSeconds;
        MobRig.Spring(ref WeaponYaw, ref WeaponYawRate, holding ? _swingTo : 0f, holding ? 6f : 1.6f, holding ? 0.5f : 0.55f, dt);
        MobRig.Spring(ref WeaponTilt, ref WeaponTiltRate, holding ? 1f : 0f, 2f, 0.7f, dt);
    }

    private static float Smooth(float t) => t * t * (3f - 2f * t);
    private static float Square(float x) => x * x;

    private static void Spring(ref Vector3 x, ref Vector3 v, Vector3 target, float hz, float zeta, float dt)
    {
        MobRig.Spring(ref x.X, ref v.X, target.X, hz, zeta, dt);
        MobRig.Spring(ref x.Y, ref v.Y, target.Y, hz, zeta, dt);
        MobRig.Spring(ref x.Z, ref v.Z, target.Z, hz, zeta, dt);
    }

    /// <summary>
    /// A chain of links below a main bone. Each link's absolute turn (a rotation vector in the
    /// body's frame) follows the one above it on a slow underdamped spring, so a move of the main
    /// bone reaches the tip later and wobbles out; the body's push (acceleration, model space)
    /// swings each link the other way about its joint, and a turn of the body leaves the links
    /// behind about the vertical.
    /// </summary>
    private sealed class Chain
    {
        private readonly Vector3[] _along, _turn, _rate, _local;

        public Chain(ReadOnlySpan<Vector3> along)
        {
            _along = new Vector3[along.Length];
            for (int k = 0; k < along.Length; k++)
                _along[k] = along[k].Normalized();
            _turn = new Vector3[along.Length];
            _rate = new Vector3[along.Length];
            _local = new Vector3[along.Length];
        }

        public ReadOnlySpan<Vector3> Local => _local;

        public void Step(Vector3 root, float yaw, Vector3 push, float dt)
        {
            Vector3 above = root;
            for (int k = 0; k < _turn.Length; k++)
            {
                _turn[k].Y -= yaw;
                // The link's mass lags the push: its tip swings against it about the joint.
                _rate[k] += _along[k].Cross(-push) * (JiggleInertia * MathF.Tau * JiggleHz * MathF.Tau * JiggleHz * dt);
                Spring(ref _turn[k], ref _rate[k], above, JiggleHz, JiggleDamping, dt);
                Vector3 local = (_turn[k] - above).LimitLength(LinkMax);
                _turn[k] = above + local;
                _local[k] = local;
                above = _turn[k];
            }
        }
    }
}
