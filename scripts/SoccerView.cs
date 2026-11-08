using System;
using Godot;

namespace Meadow;

public readonly record struct SoccerViewFrame(float Yaw, float Pitch, float Distance);

/// <summary>Select context from world geometry before camera smoothing; never from the camera's lagging pose.</summary>
public sealed class SoccerViewFocus
{
    public bool Goal { get; private set; }
    private float _pending;

    public void Reset() { Goal = false; _pending = 0f; }

    public bool Update(PlayingField field, int attacks, Vector2 player, Vector2 ball, float dt)
    {
        bool wanted = SoccerView.GoalContext(field, attacks, player, ball, Goal);
        if (wanted == Goal) _pending = 0f;
        else
        {
            _pending += MathF.Max(0f, dt);
            if (_pending >= (Goal ? 0.4f : 0.25f)) { Goal = wanted; _pending = 0f; }
        }
        return Goal;
    }
}

/// <summary>Ball-first framing of the attacking goal, without widening the lens or changing the turn speed.</summary>
public static class SoccerView
{
    public static bool GoalContext(PlayingField field, int attacks, Vector2 player, Vector2 ball, bool retaining = false)
    {
        Vector2 goal = MobGoalie.GoalOf(field, attacks).Line;
        if (SoccerFormation.ToTeam(field, attacks, ball).X <= (retaining ? 0.48f : 0.52f)) return false;
        Vector2 toward = goal - ball;
        float length = toward.Length();
        if (length < 0.1f) return false;
        float along = (player - ball).Dot(toward) / length;
        float margin = retaining ? -1.5f : 1.5f;
        return along > margin && along < length - margin;
    }

    public static Vector3 CameraPosition(Vector3 eye, float yaw, float pitch, float distance, float rise, float minimumY)
    {
        Vector3 at = eye + Basis.FromEuler(new Vector3(pitch, yaw, 0f)) * new Vector3(0f, rise, distance);
        at.Y = MathF.Max(at.Y, minimumY);
        return at;
    }

    public static bool Fits(Vector3 at, Vector3 eye, float yaw, float pitch, float distance, float rise,
        float fovDegrees, float aspect, float margin = 0.8f, float minimumY = float.NegativeInfinity)
    {
        return FitsFrom(at, CameraPosition(eye, yaw, pitch, distance, rise, minimumY), yaw, pitch, fovDegrees, aspect, margin);
    }

    public static bool FitsFrom(Vector3 at, Vector3 cameraAt, float yaw, float pitch,
        float fovDegrees, float aspect, float margin = 0.8f)
    {
        Basis basis = Basis.FromEuler(new Vector3(pitch, yaw, 0f));
        Vector3 local = basis.Inverse() * (at - cameraAt);
        if (local.Z >= -0.2f) return false;
        float half = Mathf.Tan(Mathf.DegToRad(fovDegrees) * 0.5f) * -local.Z * margin;
        return MathF.Abs(local.Y) < half && MathF.Abs(local.X) < half * aspect;
    }

    /// <summary>Reserve room for the ball throughout the orbit, not just at its final goal-facing pose.</summary>
    public static float TransitionDistance(Vector3 eye, Vector3 ball, float yaw, float pitch,
        SoccerViewFrame frame, float rise, float fovDegrees, float aspect, float minimumY)
    {
        float turn = Mathf.AngleDifference(yaw, frame.Yaw);
        bool FitsPath(float distance)
        {
            for (int n = 0; n <= 24; n++)
            {
                float t = n / 24f;
                if (!Fits(ball, eye, yaw + turn * t, Mathf.Lerp(pitch, frame.Pitch, t), distance,
                    rise, fovDegrees, aspect, 0.65f, minimumY)) return false;
            }
            return true;
        }
        return MinimumDistance(FitsPath, frame.Distance);
    }

    private static float MinimumDistance(Func<float, bool> fits, float minimum)
    {
        if (fits(minimum)) return minimum;
        float low = minimum, high = 120f;
        if (!fits(high)) return high;
        for (int n = 0; n < 14; n++)
        {
            float mid = (low + high) * 0.5f;
            if (fits(mid)) high = mid; else low = mid;
        }
        return high;
    }

    public static bool Frame(Vector3 eye, Vector3 ball, Vector3 goal, Vector3 goalSide, float rise,
        float fovDegrees, float aspect, out SoccerViewFrame frame, float minimumY = float.NegativeInfinity)
    {
        Vector3 toGoal = goal - eye;
        float yaw = MobBrain.HeadingTo(new Vector2(toGoal.X, toGoal.Z), 0f) + Mathf.Pi;
        float pitch = Mathf.DegToRad(-20f);
        Vector3 post = goalSide * (GoalLayout.Width * 0.5f);
        Vector3 bar = Vector3.Up * GoalLayout.Height;
        bool FitsSubjects(float distance)
        {
            return Fits(ball, eye, yaw, pitch, distance, rise, fovDegrees, aspect, 0.65f, minimumY)
                && Fits(goal - post, eye, yaw, pitch, distance, rise, fovDegrees, aspect, minimumY: minimumY)
                && Fits(goal + post, eye, yaw, pitch, distance, rise, fovDegrees, aspect, minimumY: minimumY)
                && Fits(goal + bar, eye, yaw, pitch, distance, rise, fovDegrees, aspect, minimumY: minimumY);
        }
        float distance = MinimumDistance(FitsSubjects, 7f);
        frame = new(yaw, pitch, distance);
        return FitsSubjects(distance);
    }
}
