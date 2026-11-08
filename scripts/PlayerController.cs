using System;
using Godot;

namespace Meadow;

/// <summary>
/// The walker, seen in third person (Death, floating, <see cref="PlayerAvatar"/>, with
/// the camera circling it with the mouse; the body turns to the view only as it moves, <see cref="BodyHeading"/>) or first person (V; benches and screenshots, which must stay
/// comparable with older ones, unless <c>--third-person</c>). Instead of physics collision the controller samples
/// the height of an <see cref="IGround"/> (in the meadow, the analytic terrain
/// height field): cheap, exact and infinite.
///
/// The gait (one phase per footfall) drives both the head bob and the
/// <see cref="Footstep"/> event, so what you see matches what you hear.
/// </summary>
public partial class PlayerController : Node3D
{
    /// <summary>Node implementing <see cref="IGround"/> to walk on.</summary>
    [Export] public Node Ground { get; set; } = null!;
    /// <summary>Pitches with the mouse and carries the camera at eye height. Optional: without
    /// it the player still walks and looks along its body (the unit tests build such a bare player).</summary>
    [Export] public Node3D? Head { get; set; }
    /// <summary>Gets the head bob and the sprint FOV boost. Optional, like <see cref="Head"/>.</summary>
    [Export] public Camera3D? Camera { get; set; }
    /// <summary>The player starts turned toward where this node's +Z points (the sun: its
    /// direction toward the sun), unless `--yaw` says otherwise. Optional.</summary>
    [Export] public Node3D? FaceAtStart { get; set; }

    /// <summary>Other walkers the player can't walk into (the mobs), an <see cref="IBodies"/>. Optional:
    /// without it only the ground's obstacles block (the unit tests' bare player). With <c>--no-mobs</c> it holds no bodies.</summary>
    [Export] public Node? Bodies { get; set; }

    [ExportGroup("Movement")]
    [Export] public float WalkSpeed { get; set; } = 16.8f;
    [Export] public float SprintSpeed { get; set; } = 18f;
    [Export] public float GroundAcceleration { get; set; } = 10f;
    /// <summary>
    /// Air control, platformer style: steering in the air eases toward the input as fast as this
    /// (/s), and the air keeps the take-off's speed (a sprint jump stays fast without Shift); with
    /// no input it slows only at <see cref="AirDrag"/> (/s), so a jump keeps its momentum.
    /// </summary>
    [Export] public float AirAcceleration { get; set; } = 8f;
    [Export] public float AirDrag { get; set; } = 0.5f;
    [Export] public float CrouchSpeed { get; set; } = 2f;

    [ExportGroup("Jump")]
    /// <summary>The jump (<see cref="JumpTuning"/>): its height (m) with jump held, and how long it takes to rise there.</summary>
    [Export] public float JumpHeight { get; set; } = new JumpTuning().Height;
    [Export] public float JumpRiseSeconds { get; set; } = new JumpTuning().RiseSeconds;
    [Export] public float FallGravityScale { get; set; } = new JumpTuning().FallGravityScale;
    [Export] public float JumpCutGravityScale { get; set; } = new JumpTuning().CutGravityScale;
    [Export] public float ApexSpeed { get; set; } = new JumpTuning().ApexSpeed;
    [Export] public float ApexGravityScale { get; set; } = new JumpTuning().ApexGravityScale;
    [Export] public float MaxFallSpeed { get; set; } = new JumpTuning().MaxFallSpeed;
    [Export] public float CoyoteSeconds { get; set; } = new JumpTuning().CoyoteSeconds;
    [Export] public float JumpBufferSeconds { get; set; } = new JumpTuning().BufferSeconds;

    public JumpTuning Jump => new(JumpHeight, JumpRiseSeconds, FallGravityScale, JumpCutGravityScale,
        ApexSpeed, ApexGravityScale, MaxFallSpeed, CoyoteSeconds, JumpBufferSeconds);
    /// <summary>Take-off speed (m/s) of a jump; it rises <see cref="JumpHeight"/> under <see cref="Gravity"/>.</summary>
    public float JumpVelocity => Jump.TakeoffSpeed;
    /// <summary>The gravity (m/s²) on the way up; falling is <see cref="FallGravityScale"/> times it.</summary>
    public float Gravity => Jump.RiseGravity;

    [ExportGroup("Ground")]
    /// <summary>Highest ledge (m) the player walks up onto; higher ones block (<see cref="IObstacles"/>).</summary>
    [Export] public float StepHeight { get; set; } = 0.45f;
    /// <summary>How close (m) the player's centre comes to an obstacle.</summary>
    [Export] public float BodyRadius { get; set; } = 0.3f;

    // The hit (left click, docs/spooky-mobs.md task 20): a sphere of AttackRadius (m), AttackReach
    // ahead of the feet along the body's heading (the camera's, level), at the chest, AttackHeight
    // above the feet standing (lower while crouching, with the eyes): see AttackSphere.
    [ExportGroup("Attack")]
    [Export] public float AttackRadius { get; set; } = 1.8f;
    [Export] public float AttackReach { get; set; } = 1.1f;
    [Export] public float AttackHeight { get; set; } = 1.2f;
    /// <summary>The shortest time (s) between two hits; a click sooner is dropped.</summary>
    [Export] public float AttackCooldown { get; set; } = 0.4f;

    [ExportGroup("Dash")]
    /// <summary>The dash (right mouse button held, <see cref="PlayerDash"/>): how fast (m/s) and how long (s) at most it flies forward; the wait after it is as long as it lasted.</summary>
    [Export] public float DashSpeed { get; set; } = 30f;
    [Export] public float DashSeconds { get; set; } = 1f;

    [ExportGroup("Fly")]
    [Export] public float FlySpeed { get; set; } = 24f;
    [Export] public float FlySprintSpeed { get; set; } = 120f;
    [Export] public float FlyAcceleration { get; set; } = 4f;

    /// <summary>
    /// Eye height of a 1.85 m tall person standing: the eyes sit about 12 cm below
    /// the top of the head. The default of <see cref="EyeHeight"/>, and the height
    /// other systems are tuned for (the wind audio's loudness, where motes are densest).
    /// </summary>
    public const float StandingEyeHeight = 1.73f;

    [ExportGroup("Camera")]
    [Export] public float EyeHeight { get; set; } = StandingEyeHeight;
    /// <summary>Eye height while crouching, as a share of <see cref="EyeHeight"/>: squatting on
    /// the heels puts the eyes of a 1.85 m person at about 1.0 m.</summary>
    [Export] public float CrouchEyeFraction { get; set; } = 0.58f;
    /// <summary>How fast the eyes follow crouching and standing up (1/s).</summary>
    [Export] public float CrouchRate { get; set; } = 10f;
    [Export] public float MouseSensitivity { get; set; } = 0.0022f;
    [Export] public float BaseFov { get; set; } = 72f;
    [Export] public float SprintFovBoost { get; set; } = 6f;
    [Export] public float HeadBobAmount { get; set; } = 0.035f;
    /// <summary>
    /// Third person: the camera sits <see cref="CameraDistance"/> behind the eyes and
    /// <see cref="CameraRise"/> above them, orbiting them as the view pitches, pulled in so it stays
    /// <see cref="CameraClearance"/> above the ground (boulders too); no head bob.
    /// </summary>
    [Export] public float CameraDistance { get; set; } = 3.5f;
    [Export] public float CameraRise { get; set; } = 0.35f;
    [Export] public float CameraClearance { get; set; } = 0.3f;

    private Vector3 _velocity;
    private float _pitch;
    private bool _grounded;
    private float _gaitPhase; // footfalls; wraps at 2 (a left and a right step)
    private float _eyeHeight;
    private IGround _ground = null!;
    private IBodies? _bodies;
    private PlayerAttack _attack;
    private readonly PlayerJump _jump = new();
    private readonly PlayerDash _dash = new();
    /// <summary>A jump during the dash (one per dash): its rise (m/s, down negative) and how high above the dash's line it is (m).</summary>
    private float _dashLift, _dashRise;
    private bool _dashJumped;

    /// <summary>Dashing (<see cref="PlayerDash"/>): flying forward fast, where the view looks.</summary>
    public bool Dashing => _dash.Active;
    /// <summary>The horizontal speed (m/s) the feet last left the ground with: the air keeps it.</summary>
    private float _takeoffSpeed;
    private PlayerAvatar? _avatar;
    /// <summary>The balls, found by path once (null in the unit tests' bare player); Death's head follows the nearest.</summary>
    private Pumpkins? _pumpkins;
    /// <summary>In the air after a jump: another jump press takes off flying.</summary>
    private bool _canDoubleJump;
    /// <summary>The double jump's rise into flight (m/s up), on top of the flying: a jump's take-off
    /// speed slowing at its rise gravity, so it climbs a jump's height in a jump's rise time.</summary>
    private float _flyLift;
    /// <summary><see cref="BodyHeading"/>; NaN: not yet set, it takes the view's.</summary>
    private float _bodyHeading = float.NaN;
    /// <summary>Seconds the body still turns toward the view after an attack.</summary>
    private float _attackTurn;
    /// <summary>The third-person camera's distance now: pulled in at once by the ground, easing back out.</summary>
    private float _cameraDistance;
    private Vector3 _cameraWorldPosition;
    private bool _cameraWorldReady;
    private static readonly StringName PlayerPosition = "player_position";

    public bool Flying { get; private set; }

    /// <summary>Seen from behind with the body (Death, see the class summary), or through the eyes.</summary>
    public bool ThirdPerson { get; private set; }

    public void SetThirdPerson(bool on)
    {
        if (on != ThirdPerson)
        {
            _cameraWorldReady = false;
            _cameraDistance = 0f; // eases out from the eyes
            _bodyHeading = float.NaN; // seen from behind, as the eyes looked
        }
        if (SoccerActive) on = true;
        ThirdPerson = on;
        _avatar?.SetVisible(on && IsVisibleInTree());
    }

    /// <summary>Crouch held on foot (Ctrl or C): slower, no sprint, eyes at <see cref="CrouchEyeFraction"/> of the height.</summary>
    public bool Crouching { get; private set; }

    /// <summary>Horizontal speed (m/s) of the last frame's move, after boulders stopped it.</summary>
    public float Speed { get; private set; }

    /// <summary>
    /// Horizontal velocity (scene XZ, m/s) of the last frame's move, as <see cref="Speed"/>: a hit
    /// knocks a skeleton back farther the faster the player moves towards it.
    /// </summary>
    public Vector2 Velocity { get; private set; }

    /// <summary>How fast (m/s, in 3D) the player flies through the air; 0 on foot. The wind's rumble and whoosh rise with it (<see cref="WindAudio"/>).</summary>
    public float FlightSpeed => Flying ? _velocity.Length() : 0f;

    /// <summary>The player jumped off the ground in this frame's <c>_Process</c> (read by nodes that process after it, e.g. <see cref="Mobs"/>).</summary>
    public bool JumpedThisFrame { get; private set; }

    /// <summary>Jump was pressed on foot in this frame's <c>_Process</c>, whether the player took off or not (in the air it doesn't).</summary>
    public bool JumpPressedThisFrame { get; private set; }

    /// <summary>
    /// The player hit in this frame's <c>_Process</c> (left click while in mouse look, at most once per
    /// <see cref="AttackCooldown"/>, again every cooldown while held; read by nodes that process after it: <see cref="Mobs"/> stuns the
    /// skeletons <see cref="AttackSphere"/> meets).
    /// </summary>
    public bool AttackedThisFrame { get; private set; }

    /// <summary>
    /// Where the hit lands (scene space): a sphere of <see cref="AttackRadius"/>, <see cref="AttackReach"/>
    /// ahead of the feet along <see cref="Heading"/> and <see cref="AttackHeight"/> above them, scaled
    /// with the eyes while crouching.
    /// </summary>
    public AttackSphere AttackSphere =>
        AttackSphere.InFront(GlobalPosition, Heading, AttackReach, AttackHeight * (EyeHeight > 0f ? _eyeHeight / EyeHeight : 1f), AttackRadius);

    /// <summary>
    /// Where the view faces (level, the camera's yaw), as an angle about +Y in
    /// (−π, π]: 0 faces +Z and h faces (sin h, cos h), the mobs' heading
    /// (<see cref="MobStore.Heading"/>). The body looks along its −Z.
    /// </summary>
    public float Heading
    {
        get
        {
            Vector3 back = GlobalBasis.Z;
            return Mathf.Atan2(-back.X, -back.Z);
        }
    }

    /// <summary>
    /// Where the third-person body faces, as a <see cref="Heading"/>: the view turns on its own, so
    /// the body can be seen from the front while it stands; moving (or attacking) it turns toward
    /// the view at <see cref="BodyTurnRate"/>.
    /// </summary>
    public float BodyHeading => float.IsNaN(_bodyHeading) ? Heading : _bodyHeading;

    /// <summary>The body (Death), posed every frame, drawn only in third person; null without a head and camera.</summary>
    public PlayerAvatar? Avatar => _avatar;

    /// <summary>How fast the body turns toward the view while it moves (1/s: the share of the
    /// remaining angle per second is 1 − e^−rate).</summary>
    [Export] public float BodyTurnRate { get; set; } = 10f;

    /// <summary>Below this horizontal speed (m/s), without move input, the body stands and keeps its heading.</summary>
    private const float BodyStandSpeed = 0.3f;

    /// <summary>The head's height above the feet now: easing between standing and crouching.</summary>
    public float CurrentEyeHeight => _eyeHeight;

    /// <summary>The feet are on the ground (not jumping, falling or flying).</summary>
    public bool Grounded => _grounded;

    public void SetFlying(bool flying)
    {
        if (SoccerActive && flying) return;
        bool tookOff = flying && !Flying;
        Flying = flying;
        _grounded = false;
        _canDoubleJump = false;
        _flyLift = 0f;
        if (tookOff)
            TookOff?.Invoke();
    }

    /// <summary>False while a menu has the controls: no movement or looking (gravity still applies).</summary>
    public bool InputEnabled { get; set; } = true;

    /// <summary>A foot touches the ground; the argument is its strength, about 0.3 (gentle) to 1.2 (hard landing).</summary>
    public event Action<float>? Footstep;

    /// <summary>Flying switched on (<see cref="SetFlying"/>: F, the double jump or the menu), not when it was on already.</summary>
    public event Action? TookOff;

    /// <summary>The player hit (<see cref="AttackedThisFrame"/>), told in that frame, hit or miss.</summary>
    public event Action? Attacked;

    /// <summary>Metres covered per footfall at a speed: longer strides when running. The strides grow
    /// with the player's fast walk (16.8 m/s) so its cadence stays natural: about 2.7 steps/s walking
    /// and sprinting, 1.3 crouching.</summary>
    public static float StrideLength(float speed) => 0.9f + 0.32f * speed;

    /// <summary>Footfalls the gait passes moving from phase <paramref name="from"/> to <paramref name="to"/>
    /// (a footfall lands on every whole phase).</summary>
    public static int FootfallsBetween(float from, float to) => Mathf.FloorToInt(to) - Mathf.FloorToInt(from);

    public override void _EnterTree() => WorldOrigin.Shifted += OnOriginShifted;

    public override void _ExitTree()
    {
        WorldOrigin.Shifted -= OnOriginShifted;
        _avatar?.Dispose();
        _avatar = null;
    }

    private void OnOriginShifted(Vector3 shift)
    {
        GlobalPosition -= shift;
        _cameraWorldPosition -= shift;
        ShaderGlobals.Publish(PlayerPosition, GlobalPosition);
    }

    public override void _Ready()
    {
        // Moves first, so the followers see this frame's position (see ProcessOrder).
        ProcessPriority = ProcessOrder.Player;
        MouseCapture.Apply();

        if (!NodeRefs.Validate(this))
            return;
        if (Ground is not IGround ground)
        {
            NodeRefs.Fail(this, $"Ground ({Ground.Name}) does not implement IGround");
            return;
        }
        _ground = ground;
        if (Bodies != null)
        {
            if (Bodies is not IBodies bodies)
            {
                NodeRefs.Fail(this, $"Bodies ({Bodies.Name}) does not implement IBodies");
                return;
            }
            _bodies = bodies;
        }
        _eyeHeight = EyeHeight;
        if (Head != null)
            Head.Position = new Vector3(0f, _eyeHeight, 0f);
        if (Camera != null)
            Camera.Fov = BaseFov;
        // The body only where a camera can see it (the unit tests' bare player has none).
        if (Head != null && Camera != null)
            _avatar = new PlayerAvatar(this, false);
        SetThirdPerson(CommandLine.Has("--third-person") || (!CommandLine.AutomatedRun && !CommandLine.Has("--first-person")));
        _cameraDistance = CameraDistance; // starts out there; only a switch eases out from the eyes

        // Optional start pose, e.g. `-- --pos=120,-40 --yaw=180 --pitch=-10`
        // (world metres, degrees).
        var invariant = System.Globalization.CultureInfo.InvariantCulture;
        if (float.TryParse(CommandLine.Value("--yaw"), invariant, out float yaw))
            RotateY(Mathf.DegToRad(yaw));
        else if (FaceAtStart != null)
            CallDeferred(MethodName.FaceTarget); // after every _Ready: SceneSettings places the sun in its own
        if (float.TryParse(CommandLine.Value("--pitch"), invariant, out float pitch))
            _pitch = Mathf.DegToRad(pitch);
        if (CommandLine.Value("--pos")?.Split(',') is [string xs, string zs]
            && double.TryParse(xs, invariant, out double x) && double.TryParse(zs, invariant, out double z))
            GlobalPosition = WorldOrigin.ToScene(x, GlobalPosition.Y, z);
        if (CommandLine.AutomatedRun)
            InputEnabled = false; // a stray mouse move would change the view mid-measurement
        if (_ground.TryGetHeight(GlobalPosition, out float spawnHeight))
            GlobalPosition = GlobalPosition with { Y = spawnHeight };
        // `--fly=H`: start flying H m above the ground (a view from above, e.g. the whole pitch).
        if (float.TryParse(CommandLine.Value("--fly"), invariant, out float flyHeight))
        {
            SetFlying(true);
            GlobalPosition += Vector3.Up * MathF.Max(0f, flyHeight);
        }
        if (Head != null)
            Head.Rotation = new Vector3(_pitch, 0f, 0f);
    }

    /// <summary>Turns the body toward where <see cref="FaceAtStart"/>'s +Z points, level.</summary>
    private void FaceTarget()
    {
        Vector3 toward = FaceAtStart!.GlobalBasis.Z;
        if (new Vector2(toward.X, toward.Z).LengthSquared() > 1e-8f)
        {
            Rotation = Rotation with { Y = Mathf.Atan2(-toward.X, -toward.Z) };
            _bodyHeading = float.NaN;
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!InputEnabled)
            return;
        if (@event is InputEventMouseMotion motion && Input.MouseMode == Input.MouseModeEnum.Captured
            && !(SoccerActive && KeyboardSoccerControls))
        {
            RotateY(-motion.ScreenRelative.X * MouseSensitivity);
            _pitch = Mathf.Clamp(_pitch - motion.ScreenRelative.Y * MouseSensitivity, -1.5f, 1.5f);
            if (Head != null)
                Head.Rotation = new Vector3(_pitch, 0f, 0f);
        }
        else if (SoccerActive)
        {
            if (@event is InputEventMouseButton { Pressed: true } && !MouseCapture.CursorWanted) MouseCapture.Apply();
        }
        else if (@event.IsActionPressed(InputActions.ToggleFly))
        {
            SetFlying(!Flying);
            Toasts.Post($"Flying: {Toasts.OnOff(Flying)}");
        }
        else if (@event.IsActionPressed(InputActions.ToggleView))
        {
            SetThirdPerson(!ThirdPerson);
            Toasts.Post(ThirdPerson ? "View: third person" : "View: first person");
        }
        else if (@event.IsActionPressed(InputActions.TeleportSide))
        {
            TeleportSide();
        }
        else if (@event is InputEventMouseButton { Pressed: true })
        {
            // A click counts as an attack only in mouse look: not the one that captures the mouse
            // (below), nor one on a menu or the tuning panel (the GUI takes those, and the cursor
            // is free while they are open).
            bool captured = Input.MouseMode == Input.MouseModeEnum.Captured;
            if (@event.IsActionPressed(InputActions.Attack))
                _attack.Press(captured);
            // Back to mouse look, e.g. after the window lost the capture.
            if (!captured && !MouseCapture.CursorWanted)
                MouseCapture.Apply();
        }
    }

    /// <summary>
    /// G: jumps <see cref="TeleportDistance"/> to the right and turns around, so the
    /// view looks back at where it was. On foot it lands on the ground; flying it
    /// keeps its height above the ground. Stops all motion.
    /// </summary>
    private void TeleportSide()
    {
        Vector3 right = GlobalBasis.X with { Y = 0f };
        Vector3 from = GlobalPosition;
        Vector3 to = from + right.Normalized() * TeleportDistance;
        float above = _ground.TryGetHeight(from, out float groundFrom) ? from.Y - groundFrom : 0f;
        if (_ground.TryGetHeight(to, out float groundTo))
            to.Y = groundTo + (Flying ? above : 0f);
        GlobalPosition = to;
        RotateY(Mathf.Pi);
        _bodyHeading = float.NaN;
        _velocity = Vector3.Zero;
        ShaderGlobals.Publish(PlayerPosition, GlobalPosition);
        Toasts.Post($"Teleported {TeleportDistance:0} m right, turned around");
    }

    private const float TeleportDistance = 100f;

    // Movement runs per rendered frame: there is no physics body, and this
    // keeps the camera perfectly smooth on high refresh rate displays.
    public override void _Process(double delta)
    {
        using var _ = FrameProfiler.Measure("Player controller");

        // Unscaled: the player moves while time stands still (GameTime).
        float dt = Mathf.Min((float)GameTime.Unscaled(delta), 0.1f);

        if (SoccerActive) { SoccerProcess(dt); return; }

        Vector2 input = InputEnabled
            ? Input.GetVector(InputActions.MoveLeft, InputActions.MoveRight, InputActions.MoveForward, InputActions.MoveBack)
            : Vector2.Zero;
        // A second jump in the air takes off flying; a jump while flying lands (falls) again.
        bool jumpPressed = InputEnabled && Input.IsActionJustPressed(InputActions.Jump);
        if (jumpPressed && !_dash.Active && (Flying || _canDoubleJump))
        {
            bool doubleJump = !Flying;
            SetFlying(!Flying);
            if (doubleJump)
                _flyLift = JumpVelocity; // takes off flying as high as a jump rises
            Toasts.Post($"Flying: {Toasts.OnOff(Flying)}");
            jumpPressed = false;
        }
        Crouching = !Flying && InputEnabled && Input.IsActionPressed(InputActions.Crouch);
        JumpPressedThisFrame = !Flying && jumpPressed;
        JumpedThisFrame = false;
        // Held down in mouse look, the attack goes on every cooldown.
        bool attackHeld = InputEnabled && Input.MouseMode == Input.MouseModeEnum.Captured && Input.IsActionPressed(InputActions.Attack);
        AttackedThisFrame = _attack.Step(dt, AttackCooldown, attackHeld);
        if (AttackedThisFrame)
            Attacked?.Invoke();
        bool sprinting = !Crouching && InputEnabled && Input.IsActionPressed(InputActions.Sprint) && input.Y < 0f;
        bool dashPressed = InputEnabled && Input.IsActionJustPressed(InputActions.Dash);
        bool dashHeld = InputEnabled && Input.IsActionPressed(InputActions.Dash);
        bool wasDashing = _dash.Active;
        if (_dash.Step(dt, dashPressed, dashHeld, DashSeconds))
        {
            // Out of the dash: on at no more than a sprint, falling from where it got to (a dash jump's rise goes on).
            Vector2 carried = new Vector2(_velocity.X, _velocity.Z).LimitLength(SprintSpeed);
            _velocity = new Vector3(carried.X, _dashLift, carried.Y);
            _takeoffSpeed = carried.Length();
        }
        bool dashing = _dash.Active;
        if (dashing && !wasDashing)
        {
            _dashLift = _dashRise = 0f;
            _dashJumped = false;
        }
        Vector3 position = dashing ? Dash(dt, jumpPressed) : Flying ? Fly(dt, input) : Walk(dt, input, sprinting);
        // Round the mobs first, then the boulders, so neither puts the player inside a boulder.
        // The velocity keeps pointing into a mob (unlike a boulder's blocked axis): pressing on, the
        // player keeps its speed and slides round it as soon as it steps aside.
        if (_bodies != null)
            position = _bodies.Slide(GlobalPosition, position, BodyRadius, _eyeHeight);
        if (_ground is IObstacles obstacles)
        {
            Vector3 moved = obstacles.Slide(GlobalPosition, position, BodyRadius, StepHeight);
            if (moved.X != position.X)
                _velocity.X = 0f;
            if (moved.Z != position.Z)
                _velocity.Z = 0f;
            position = moved;
        }
        bool wasGrounded = _grounded;
        float fallSpeed = -_velocity.Y;

        // Never below the ground; walking also snaps to it (glued downhill). Asked from a
        // step above the feet, so a ledge up to StepHeight counts as ground to step onto.
        float ground = 0f;
        bool hasGround = _ground.TryGetHeight(position + Vector3.Up * StepHeight, out ground);
        if (hasGround && (position.Y <= ground || (!Flying && _grounded && _velocity.Y <= 0f && position.Y - ground < 0.35f)))
        {
            position.Y = ground;
            _velocity.Y = Mathf.Max(_velocity.Y, 0f);
            _grounded = !Flying;
        }
        else
        {
            _grounded = false;
        }
        if (_grounded)
            _canDoubleJump = false;

        var horizontal = new Vector2(_velocity.X, _velocity.Z);
        Velocity = horizontal;
        Speed = horizontal.Length();
        GlobalPosition = position;
        AdvanceGait(dt, horizontal.Length(), wasGrounded && !dashing, fallSpeed); // no footsteps while dashing
        UpdateCamera(dt, horizontal.Length(), sprinting || dashing);
        // Posed in first person too, hidden: its scythe cuts the grass either way (GrassCutting).
        if (AttackedThisFrame)
            _avatar?.Attack();
        TurnBody(dt, input);
        _pumpkins ??= GetNodeOrNull<Pumpkins>("../Mobs/Pumpkins");
        _avatar?.Update(position, BodyHeading, _velocity, !Flying && !_grounded, Crouching, Flying, dt, _pumpkins?.LookTarget(position));

        ShaderGlobals.Publish(PlayerPosition, GlobalPosition);
    }

    /// <summary>Turns <see cref="BodyHeading"/> toward the view while the body moves or attacks.</summary>
    private void TurnBody(float dt, Vector2 input)
    {
        if (AttackedThisFrame)
            _attackTurn = AttackCooldown;
        _attackTurn = Mathf.Max(_attackTurn - dt, 0f);
        // Through the eyes the body faces the view, so the scythe cuts ahead.
        if (float.IsNaN(_bodyHeading) || !ThirdPerson)
            _bodyHeading = Heading;
        else if (input != Vector2.Zero || Speed > BodyStandSpeed || _attackTurn > 0f)
            _bodyHeading = Mathf.Wrap(_bodyHeading + Mathf.AngleDifference(_bodyHeading, Heading) * (1f - Mathf.Exp(-BodyTurnRate * dt)), -Mathf.Pi, Mathf.Pi);
    }

    private Vector3 Walk(float dt, Vector2 input, bool sprinting)
    {
        float speed = Crouching ? CrouchSpeed : sprinting ? SprintSpeed : WalkSpeed;
        Vector3 forward = -GlobalBasis.Z;
        Vector3 right = GlobalBasis.X;
        Vector3 wish = (right * input.X - forward * input.Y) with { Y = 0f };
        wish = wish.LimitLength(1f) * speed;

        var horizontal = new Vector2(_velocity.X, _velocity.Z);
        if (_grounded)
        {
            horizontal = horizontal.Lerp(new Vector2(wish.X, wish.Z), 1f - Mathf.Exp(-GroundAcceleration * dt));
            _takeoffSpeed = horizontal.Length();
        }
        else if (input != Vector2.Zero)
        {
            Vector2 target = new Vector2(wish.X, wish.Z).Normalized() * Mathf.Max(wish.Length(), _takeoffSpeed);
            horizontal = horizontal.Lerp(target, 1f - Mathf.Exp(-AirAcceleration * dt));
        }
        else
            horizontal *= Mathf.Exp(-AirDrag * dt);
        _velocity.X = horizontal.X;
        _velocity.Z = horizontal.Y;

        bool held = InputEnabled && Input.IsActionPressed(InputActions.Jump);
        if (_jump.Step(Jump, dt, _grounded, JumpPressedThisFrame, held, ref _velocity.Y))
        {
            _grounded = false;
            JumpedThisFrame = true;
            _canDoubleJump = true;
        }
        return GlobalPosition + _velocity * dt;
    }

    // The dash: straight where the view looks at DashSpeed, no gravity, steered by looking. One jump during
    // it lifts it in a jump's arc above that line (rising as a jump does, falling back at its fall gravity),
    // and the arc ends where it meets the line again.
    private Vector3 Dash(float dt, bool jumpPressed)
    {
        if (jumpPressed && !_dashJumped)
        {
            _dashJumped = true;
            _dashLift = JumpVelocity;
            _grounded = false;
            JumpedThisFrame = true;
        }
        if (_dashLift != 0f || _dashRise > 0f)
        {
            float gravity = Jump.RiseGravity * (_dashLift < 0f ? Jump.FallGravityScale : 1f);
            _dashLift -= gravity * dt;
            _dashRise += _dashLift * dt;
            if (_dashRise <= 0f)
                _dashLift = _dashRise = 0f; // back on the dash's line
        }
        Vector3 forward = -(Head?.GlobalBasis ?? GlobalBasis).Z;
        _velocity = forward.Normalized() * DashSpeed + Vector3.Up * _dashLift;
        return GlobalPosition + _velocity * dt;
    }

    /// <summary>Moves where the camera looks; Ctrl moves straight down (jump lands, see <c>_Process</c>).</summary>
    private Vector3 Fly(float dt, Vector2 input)
    {
        float speed = InputEnabled && Input.IsActionPressed(InputActions.Sprint) ? FlySprintSpeed : FlySpeed;
        Basis look = Head?.GlobalBasis ?? GlobalBasis;
        float vertical = InputEnabled
            ? -(Input.IsActionPressed(InputActions.Crouch) ? 1f : 0f)
            : 0f;
        Vector3 wish = look.X * input.X + look.Z * input.Y + Vector3.Up * vertical;
        wish = wish.LimitLength(1f) * speed;

        _velocity = _velocity.Lerp(wish, 1f - Mathf.Exp(-FlyAcceleration * dt));
        // The double jump's rise: v dt - g dt²/2 per step, so it climbs exactly a jump's height.
        float lift = 0f;
        if (_flyLift > 0f)
        {
            float g = Jump.RiseGravity, step = Mathf.Min(dt, _flyLift / g);
            lift = _flyLift * step - 0.5f * g * step * step;
            _flyLift = Mathf.Max(0f, _flyLift - g * dt);
        }
        return GlobalPosition + _velocity * dt + Vector3.Up * lift;
    }

    private void AdvanceGait(float dt, float horizontalSpeed, bool wasGrounded, float fallSpeed)
    {
        if (Flying)
            return;
        if (_grounded && !wasGrounded && fallSpeed > 2.5f)
        {
            Footstep?.Invoke(Mathf.Clamp(fallSpeed / 9f, 0.4f, 1.2f));
            return;
        }
        if (!_grounded || horizontalSpeed < 0.5f)
            return;

        float before = _gaitPhase;
        _gaitPhase += dt * horizontalSpeed / StrideLength(horizontalSpeed);
        if (FootfallsBetween(before, _gaitPhase) > 0)
            Footstep?.Invoke(Mathf.Clamp(horizontalSpeed / SprintSpeed, 0.35f, 1f));
        _gaitPhase = Mathf.PosMod(_gaitPhase, 2f);
    }

    /// <summary>The camera stays at least 1.5 times the controlled figure's full height above its feet.</summary>
    public float MinimumCameraHeight
    {
        get
        {
            if (SoccerMobs?.Store is MobStore store)
            {
                int human = SoccerDribble.IndexOf(store, store.Soccer.HumanId);
                if (human >= 0) return 1.5f * SoccerMobs.KindSettings(store.Kind[human]).Height * store.Scale[human];
            }
            return 1.5f * (EyeHeight + 0.12f);
        }
    }

    /// <summary>Pulls the camera in where its orbit meets ground, and eases it back out.</summary>
    private float ThirdPersonDistance(float dt)
    {
        const int Samples = 12;
        Transform3D head = Head!.GlobalTransform;
        float reach = Mathf.Max(0f, SoccerActive && KeyboardSoccerControls ? _soccerViewDistance : CameraDistance);
        for (int k = 1; k <= Samples; k++)
        {
            float d = reach * k / Samples;
            Vector3 point = head * new Vector3(0f, CameraRise * k / Samples, d);
            point.Y = MathF.Max(point.Y, GlobalPosition.Y + MinimumCameraHeight);
            if (_ground.TryGetHeight(point, out float height) && point.Y < height + CameraClearance)
            {
                reach = reach * (k - 1) / Samples;
                break;
            }
        }
        _cameraDistance = reach < _cameraDistance ? reach : Mathf.Lerp(_cameraDistance, reach, 1f - Mathf.Exp(-4f * dt));
        return _cameraDistance;
    }

    private void UpdateCamera(float dt, float horizontalSpeed, bool sprinting)
    {
        float targetEye = EyeHeight * (Crouching ? CrouchEyeFraction : 1f);
        _eyeHeight = Mathf.Lerp(_eyeHeight, targetEye, 1f - Mathf.Exp(-CrouchRate * dt));
        if (Head == null || Camera == null)
            return;
        Head.Position = new Vector3(0f, _eyeHeight, 0f);

        if (ThirdPerson)
        {
            float distance = ThirdPersonDistance(dt);
            Vector3 wanted = Head.GlobalTransform * new Vector3(0f, CameraRise, distance);
            wanted.Y = MathF.Max(wanted.Y, GlobalPosition.Y + MinimumCameraHeight);
            if (!_cameraWorldReady || _cameraWorldPosition.DistanceSquaredTo(wanted) > 40f * 40f)
            {
                _cameraWorldPosition = wanted;
                _cameraWorldReady = true;
            }
            else
                _cameraWorldPosition = _cameraWorldPosition.Lerp(wanted, 1f - Mathf.Exp(-8f * dt));
            _cameraWorldPosition.Y = MathF.Max(_cameraWorldPosition.Y, GlobalPosition.Y + MinimumCameraHeight);
            Camera.GlobalPosition = _cameraWorldPosition;
        }
        else
        {
            // Lowest as a foot lands (whole phases); swaying once per left/right pair.
            float bobWeight = _grounded ? Mathf.Clamp(horizontalSpeed / WalkSpeed, 0f, 1.6f) : 0f;
            float angle = _gaitPhase * Mathf.Tau;
            float bob = -Mathf.Cos(angle) * HeadBobAmount * bobWeight;
            Camera.Position = Camera.Position.Lerp(new Vector3(Mathf.Cos(angle * 0.5f) * bob * 0.5f, bob, 0f), 1f - Mathf.Exp(-12f * dt));
        }

        float targetFov = BaseFov + (sprinting && horizontalSpeed > WalkSpeed ? SprintFovBoost : 0f);
        Camera.Fov = Mathf.Lerp(Camera.Fov, targetFov, 1f - Mathf.Exp(-6f * dt));
    }
}
