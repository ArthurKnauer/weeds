using System;
using Godot;

namespace Meadow;

public readonly record struct SoccerViewFrame(float Yaw, float Pitch, float Distance);

/// <summary>Ball-first framing of the attacking goal, without widening the lens or changing the turn speed.</summary>
public static class SoccerView
{
    public static bool GoalContext(PlayingField field, int attacks, Vector2 player, Vector2 ball)
    {
        Vector2 goal = MobGoalie.GoalOf(field, attacks).Line;
        if (SoccerFormation.ToTeam(field, attacks, ball).X <= 0.5f) return false;
        Vector2 toward = goal - ball;
        float along = (player - ball).Dot(toward);
        return along > 0f && along < toward.LengthSquared();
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
        Basis basis = Basis.FromEuler(new Vector3(pitch, yaw, 0f));
        Vector3 local = basis.Inverse() * (at - CameraPosition(eye, yaw, pitch, distance, rise, minimumY));
        if (local.Z >= -0.2f) return false;
        float half = Mathf.Tan(Mathf.DegToRad(fovDegrees) * 0.5f) * -local.Z * margin;
        return MathF.Abs(local.Y) < half && MathF.Abs(local.X) < half * aspect;
    }

    public static bool Frame(Vector3 eye, Vector3 ball, Vector3 goal, Vector3 goalSide, float rise,
        float fovDegrees, float aspect, out SoccerViewFrame frame, float minimumY = float.NegativeInfinity)
    {
        Vector3 toGoal = goal - eye;
        float yaw = MobBrain.HeadingTo(new Vector2(toGoal.X, toGoal.Z), 0f) + Mathf.Pi;
        float pitch = Mathf.DegToRad(-20f);
        Vector3 post = goalSide * (GoalLayout.Width * 0.5f);
        Vector3 bar = Vector3.Up * GoalLayout.Height;
        for (float distance = 7f; distance <= 120f; distance += 1f)
        {
            if (Fits(ball, eye, yaw, pitch, distance, rise, fovDegrees, aspect, 0.65f, minimumY)
                && Fits(goal - post, eye, yaw, pitch, distance, rise, fovDegrees, aspect, minimumY: minimumY)
                && Fits(goal + post, eye, yaw, pitch, distance, rise, fovDegrees, aspect, minimumY: minimumY)
                && Fits(goal + bar, eye, yaw, pitch, distance, rise, fovDegrees, aspect, minimumY: minimumY))
            {
                frame = new(yaw, pitch, distance);
                return true;
            }
        }
        frame = default;
        return false;
    }
}
