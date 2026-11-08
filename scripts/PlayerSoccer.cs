using System;
using Godot;

namespace Meadow;

public partial class PlayerController
{
    private bool _keyboardSoccerControls = true;
    private OmniLight3D? _humanLight;
    private float _soccerViewDistance = 7f;
    private readonly SoccerViewFocus _soccerViewFocus = new();
    /// <summary>The kid-friendly preset. Spectator movement and mouse controls are independent.</summary>
    public bool KeyboardSoccerControls
    {
        get => _keyboardSoccerControls;
        set
        {
            if (_keyboardSoccerControls == value) return;
            _keyboardSoccerControls = value;
            _soccerViewDistance = 7f;
            _soccerViewFocus.Reset();
            if (SoccerMobs?.Store is MobStore store)
            {
                int i = SoccerDribble.IndexOf(store, store.Soccer.HumanId);
                if (i >= 0) SoccerKick.Cancel(store, i);
                store.Soccer.HumanHeld = 0f;
                store.Soccer.HumanInput = default;
                store.Soccer.HumanPassReceiver = PumpkinKicks.NoHitter;
                store.Soccer.HumanShotAim = null;
                store.Soccer.HumanCallLeft = 0f;
                store.Soccer.HumanCallPending = false;
            }
        }
    }
    public Mobs? SoccerMobs { get; set; }
    public bool SoccerActive => SoccerMobs?.Store is MobStore store && SoccerDribble.IndexOf(store, store.Soccer.HumanId) >= 0;
    public void EnableSoccerBody()
    {
        _avatar?.Dispose(); _avatar = null;
        if (_humanLight == null)
        {
            _humanLight = new OmniLight3D
            {
                Name = "HumanLight", Position = new Vector3(0f, 1.6f, 0f),
                LightColor = Colors.White, LightEnergy = 1.2f, LightCullMask = Terrain.GroundLightLayer,
                OmniRange = 6f, OmniAttenuation = 1.5f,
                LightSize = 1.5f, ShadowEnabled = false,
            };
            AddChild(_humanLight);
        }
        SetFlying(false); SetThirdPerson(true);
        _cameraWorldReady = false;
        _cameraDistance = CameraDistance;
        _soccerViewDistance = 7f;
        _soccerViewFocus.Reset();
        if (CommandLine.Value("--pitch") == null) _pitch = Mathf.DegToRad(-15f);
        if (Head != null) Head.Rotation = new Vector3(_pitch, 0f, 0f);
    }
    public void FollowSoccer(MobStore store, bool turnCamera = false)
    {
        int i = SoccerDribble.IndexOf(store, store.Soccer.HumanId);
        if (i < 0) return;
        float lift = store.Lift[i] + SoccerHeader.Lift(store, i);
        GlobalPosition = new Vector3(store.Position[i].X, store.GroundHeight[i] + lift, store.Position[i].Y);
        // Mobs follows again after moving, later in the frame. Do not let that parent move bypass camera smoothing.
        if (_cameraWorldReady && Camera != null)
        {
            _cameraWorldPosition.Y = MathF.Max(_cameraWorldPosition.Y, GlobalPosition.Y + MinimumCameraHeight);
            Camera.GlobalPosition = _cameraWorldPosition;
        }
        Velocity = store.Velocity[i]; Speed = Velocity.Length();
        _grounded = lift <= 0f;
        _bodyHeading = store.Heading[i];
        _velocity = new Vector3(Velocity.X, 0f, Velocity.Y);
        if (turnCamera)
        {
            Rotation = Rotation with { Y = store.Heading[i] + Mathf.Pi };
        }
        ShaderGlobals.Publish(PlayerPosition, GlobalPosition);
    }
    private void SoccerProcess(float dt)
    {
        MobStore store = SoccerMobs!.Store!;
        if (!InputEnabled || MouseCapture.CursorWanted)
        {
            int i = SoccerDribble.IndexOf(store, store.Soccer.HumanId);
            if (i >= 0 && !MobBrain.Swinging(store, i)) SoccerKick.Cancel(store, i);
            store.Soccer.HumanHeld = 0f;
        }
        bool captured = InputEnabled && Input.MouseMode == Input.MouseModeEnum.Captured && !MouseCapture.CursorWanted;
        if (KeyboardSoccerControls || SoccerHuman.RestartControlsLocked(store.Soccer))
        {
            SoccerKeyboardProcess(store, dt, InputEnabled && !MouseCapture.CursorWanted && !BackgroundRun.Active);
            return;
        }
        Vector2 move = captured ? Input.GetVector(InputActions.MoveLeft, InputActions.MoveRight, InputActions.MoveForward, InputActions.MoveBack) : Vector2.Zero;
        Vector3 wish = GlobalBasis.X * move.X + GlobalBasis.Z * move.Y;
        float angle = Math.Clamp(Mathf.RadToDeg(_pitch) + store.Soccer.Settings.LoftAboveViewDegrees, 0f, 50f);
        store.Soccer.HumanInput = new(new Vector2(wish.X, wish.Z), Heading, angle,
            captured && Input.IsActionPressed(InputActions.Attack), captured && Input.IsActionJustPressed(InputActions.Dash),
            captured && Input.IsActionJustPressed(InputActions.Jump));
        AttackedThisFrame = JumpedThisFrame = JumpPressedThisFrame = false;
        Crouching = false;
        FollowSoccer(store);
        UpdateCamera(dt, Speed, false);
    }

    internal void SoccerKeyboardProcess(MobStore store, float dt, bool enabled)
    {
        int i = SoccerDribble.IndexOf(store, store.Soccer.HumanId);
        if (i < 0) return;
        FollowSoccer(store);
        if (enabled) UpdateSoccerAutoCamera(store, i, dt);
        bool restartLocked = SoccerHuman.RestartControlsLocked(store.Soccer);
        Vector2 move = enabled && !restartLocked ? Input.GetVector(InputActions.SoccerLeft, InputActions.SoccerRight,
            InputActions.SoccerForward, InputActions.SoccerBack) : Vector2.Zero;
        // The camera follows a world target, not movement, so W can keep chasing it without a steering feedback loop.
        Vector3 wish = GlobalBasis.X * move.X + GlobalBasis.Z * move.Y;
        float heading = move.LengthSquared() > 0.01f
            ? MobBrain.HeadingTo(new Vector2(wish.X, wish.Z), store.Heading[i])
            : SoccerHuman.OwnsBall(store, i) ? Heading : store.Heading[i];
        store.Soccer.HumanInput = new(new Vector2(wish.X, wish.Z), heading, 3f,
            enabled && Input.IsActionPressed(InputActions.SoccerShoot), enabled && !restartLocked && Input.IsActionJustPressed(InputActions.SoccerSlide),
            enabled && !restartLocked && Input.IsActionJustPressed(InputActions.Jump), enabled && Input.IsActionJustPressed(InputActions.SoccerPass), true,
            enabled && restartLocked ? Input.GetAxis(InputActions.SoccerLeft, InputActions.SoccerRight) : 0f,
            enabled && restartLocked ? Input.GetAxis(InputActions.SoccerBack, InputActions.SoccerForward) : 0f);
        AttackedThisFrame = JumpedThisFrame = JumpPressedThisFrame = false;
        Crouching = false;
        FollowSoccer(store);
        UpdateCamera(dt, Speed, false);
    }

    private void UpdateSoccerAutoCamera(MobStore store, int i, float dt)
    {
        bool ownsBall = SoccerHuman.OwnsBall(store, i);
        PlayingField? field = SoccerMobs?.Goals?.Field;
        Vector3? target = null;
        int attacks = SoccerTeams.Attacks(SoccerTeams.TeamOf(store.Kind[i]));
        bool aiming = !SoccerHuman.RestartControlsLocked(store.Soccer) && Input.IsActionPressed(InputActions.SoccerShoot);
        if (ownsBall || aiming || SoccerHuman.RestartAiming(store, i)) _soccerViewFocus.Reset();
        if (SoccerHuman.RestartAiming(store, i))
        {
            Vector2 spot = store.Soccer.Restart.Spot;
            target = WorldOrigin.ToScene(spot.X, store.GroundHeight[i] + 0.8f, spot.Y);
        }
        else if ((ownsBall || aiming) && field != null)
        {
            Vector2 goal = MobGoalie.GoalOf(field, attacks).Line;
            target = WorldOrigin.ToScene(goal.X, store.GroundHeight[i] + 0.8f, goal.Y);
        }
        else
        {
            _pumpkins ??= GetNodeOrNull<Pumpkins>("../Mobs/Pumpkins");
            // Keep the match ball as the subject when several pumpkins are in play.
            target = store.Soccer.BallId != int.MinValue ? _pumpkins?.BallPosition(store.Soccer.BallId) : _pumpkins?.NearestBall(GlobalPosition);
            if (target == null && store.Soccer.BallId != int.MinValue)
            {
                Vector2 ball = store.Soccer.Ball;
                target = WorldOrigin.ToScene(ball.X, store.GroundHeight[i] + PumpkinKicks.Radius, ball.Y);
            }
        }
        if (target is not Vector3 at) return;
        Vector3 offset = at - GlobalPosition;
        Vector2 horizontal = new(offset.X, offset.Z);
        float distance = horizontal.Length();
        float blend = 1f - Mathf.Exp(-1.8f * dt);
        float pitch = Mathf.DegToRad(-18f);
        if (!ownsBall && !aiming)
        {
            // Include the camera's orbit height, so nearby and airborne balls stay in view as well.
            float height = offset.Y - _eyeHeight;
            float length = MathF.Sqrt(distance * distance + height * height);
            pitch = Mathf.Atan2(height, distance) - Mathf.Asin(Mathf.Clamp(CameraRise / MathF.Max(length, 0.01f), -1f, 1f));
            pitch = Mathf.Clamp(pitch, Mathf.DegToRad(-45f), Mathf.DegToRad(25f));
        }
        float yaw = distance > 0.75f ? MobBrain.HeadingTo(horizontal, Heading) + Mathf.Pi : Rotation.Y;
        Vector3 eye = GlobalPosition + Vector3.Up * _eyeHeight;
        if (!ownsBall && !aiming)
        {
            // When the orbit would dip under the height floor, aim from the raised camera instead.
            for (int n = 0; n < 4; n++)
            {
                Vector3 cameraAt = SoccerView.CameraPosition(eye, yaw, pitch, _cameraDistance, CameraRise,
                    GlobalPosition.Y + MinimumCameraHeight);
                Vector3 to = at - cameraAt;
                pitch = Mathf.Clamp(Mathf.Atan2(to.Y, new Vector2(to.X, to.Z).Length()),
                    Mathf.DegToRad(-45f), Mathf.DegToRad(25f));
            }
        }
        float fov = Camera?.Fov ?? BaseFov;
        Vector2 viewport = GetViewport().GetVisibleRect().Size;
        float aspect = viewport.X / MathF.Max(1f, viewport.Y);
        float wantedDistance = 7f;
        bool goalContext = !ownsBall && !aiming && !SoccerHuman.RestartAiming(store, i) && field != null
            && _soccerViewFocus.Update(field, attacks, WorldOrigin.ToWorld(GlobalPosition), WorldOrigin.ToWorld(at), dt);
        if (goalContext && field != null)
        {
            Vector2 goal = MobGoalie.GoalOf(field, attacks).Line;
            Vector3 goalAt = WorldOrigin.ToScene(goal.X, store.GroundHeight[i] + 0.5f, goal.Y);
            Vector3 side = new(field.Across.X, 0f, field.Across.Y);
            if (SoccerView.Frame(eye, at, goalAt, side, CameraRise, fov, aspect, out SoccerViewFrame frame, GlobalPosition.Y + MinimumCameraHeight))
            {
                wantedDistance = SoccerView.TransitionDistance(eye, at, Rotation.Y, _pitch, frame,
                    CameraRise, fov, aspect, GlobalPosition.Y + MinimumCameraHeight);
                float yawStep = Mathf.Clamp(Mathf.AngleDifference(Rotation.Y, frame.Yaw) * blend,
                    -Mathf.DegToRad(65f) * dt, Mathf.DegToRad(65f) * dt);
                float nextPitch = _pitch + Mathf.Clamp((frame.Pitch - _pitch) * blend,
                    -Mathf.DegToRad(30f) * dt, Mathf.DegToRad(30f) * dt);
                // Goal framing stays selected while the orbit opens up. A blocked step waits instead of
                // choosing the ball-facing yaw again, which used to reverse the turn every few frames.
                yaw = Rotation.Y;
                pitch = _pitch;
                Vector3 cameraAt = Camera?.GlobalPosition ?? SoccerView.CameraPosition(eye, Rotation.Y, _pitch,
                    _cameraDistance, CameraRise, GlobalPosition.Y + MinimumCameraHeight);
                if (SoccerView.FitsFrom(at, cameraAt, Rotation.Y + yawStep, nextPitch, fov, aspect, 0.9f))
                {
                    yaw = frame.Yaw;
                    pitch = frame.Pitch;
                }
            }
        }
        _soccerViewDistance += Mathf.Clamp((wantedDistance - _soccerViewDistance) * blend, -8f * dt, 12f * dt);
        float turn = Mathf.AngleDifference(Rotation.Y, yaw) * blend;
        float limit = Mathf.DegToRad(65f) * dt;
        Rotation = Rotation with { Y = Rotation.Y + Mathf.Clamp(turn, -limit, limit) };
        float pitchStep = Mathf.DegToRad(30f) * dt;
        _pitch += Mathf.Clamp((pitch - _pitch) * blend, -pitchStep, pitchStep);
        if (Head != null) Head.Rotation = new Vector3(_pitch, 0f, 0f);
    }
}
