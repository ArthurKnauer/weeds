using System;
using Godot;

namespace Meadow;

public partial class PlayerController
{
    public Mobs? SoccerMobs { get; set; }
    public bool SoccerActive => SoccerMobs?.Store is MobStore store && SoccerDribble.IndexOf(store, store.Soccer.HumanId) >= 0;
    public void EnableSoccerBody()
    {
        _avatar?.Dispose(); _avatar = null;
        SetFlying(false); SetThirdPerson(true);
        _cameraDistance = CameraDistance;
        if (CommandLine.Value("--pitch") == null) _pitch = Mathf.DegToRad(-15f);
        if (Head != null) Head.Rotation = new Vector3(_pitch, 0f, 0f);
    }
    public void FollowSoccer(MobStore store, bool turnCamera = false)
    {
        int i = SoccerDribble.IndexOf(store, store.Soccer.HumanId);
        if (i < 0) return;
        float lift = store.Lift[i] + SoccerHeader.Lift(store, i);
        GlobalPosition = new Vector3(store.Position[i].X, store.GroundHeight[i] + lift, store.Position[i].Y);
        Velocity = store.Velocity[i]; Speed = Velocity.Length();
        _grounded = lift <= 0f;
        _bodyHeading = store.Heading[i];
        _velocity = new Vector3(Velocity.X, 0f, Velocity.Y);
        if (turnCamera) Rotation = Rotation with { Y = store.Heading[i] + Mathf.Pi };
        ShaderGlobals.Publish(PlayerPosition, GlobalPosition);
    }
    private void SoccerProcess(float dt)
    {
        MobStore store = SoccerMobs!.Store!;
        if (!InputEnabled)
        {
            int i = SoccerDribble.IndexOf(store, store.Soccer.HumanId);
            if (i >= 0 && !MobBrain.Swinging(store, i)) SoccerKick.Cancel(store, i);
        }
        bool captured = InputEnabled && Input.MouseMode == Input.MouseModeEnum.Captured;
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
}
