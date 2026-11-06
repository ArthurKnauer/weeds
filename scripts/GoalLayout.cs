using System;
using Godot;

namespace Meadow;

/// <summary>
/// A goal (<see cref="Goals"/>): the middle of its line on the ground (world XZ, m) and which way it
/// faces (a mob heading, <see cref="MobBrain.Forward"/>: the line runs across it).
/// </summary>
public readonly record struct Goal(Vector2 Centre, float Yaw);

/// <summary>
/// Where the goals stand and when a ball scores (<see cref="Goals"/>): two goals at the ends of a field
/// (<see cref="Field"/>), facing each other across its middle. Each goal is two posts <see cref="Width"/>
/// apart and a crossbar <see cref="Height"/> up, cylinders <see cref="PostRadius"/> thick. Plain static functions.
/// </summary>
public static class GoalLayout
{
    /// <summary>
    /// The posts stand on the painted goal area's side lines (shaders/pitch.gdshaderinc: the real mouth's half,
    /// <see cref="MarkedMouthHalf"/>, plus <see cref="MarkedGoalArea"/>; a test checks they match the shader), larger
    /// than a real goal for the game (the user's call, 2026-11-06).
    /// </summary>
    public const float MarkedMouthHalf = 3.66f, MarkedGoalArea = 5.5f;
    /// <summary>
    /// The goal's mouth (m): the posts' inner sides this far apart (17.92 m: the posts' axes on the goal area's lines),
    /// the crossbar's underside this high, scaled with the width from the earlier 12 × 6 m goal.
    /// </summary>
    public const float PostRadius = 0.2f, Width = 2f * (MarkedMouthHalf + MarkedGoalArea - PostRadius), Height = 6f * Width / 12f;

    /// <summary>
    /// The rigid net behind the posts (<see cref="Goals"/>): <see cref="NetDepth"/> m deep, its top at the crossbar's axis, its
    /// sides and back reaching <see cref="NetDrop"/> m below the goal's foot (the foot is the higher post's ground, so the
    /// lower edge doesn't float over a lower ground), the four collision boxes <see cref="NetThickness"/> thick;
    /// <see cref="BraceLength"/> m short braces at 45 degrees hold its top corners from the posts' tops. The net's mesh is a
    /// grid of <see cref="NetCell"/> m squares.
    /// </summary>
    public const float NetDepth = 3f * Width / 12f, NetDrop = 1.5f, NetThickness = 0.1f, BraceLength = 1.5f * Width / 12f, NetCell = 0.3f;

    /// <summary>
    /// The two goals of a field <paramref name="length"/> m long (goal line to goal line) around
    /// <paramref name="centre"/>, its long side along <paramref name="heading"/> (a mob heading,
    /// <see cref="MobBrain.Forward"/>): the first that way, the second behind, both lines across the field.
    /// </summary>
    public static (Goal Ahead, Goal Behind) Field(Vector2 centre, float heading, float length)
    {
        Vector2 half = MobBrain.Forward(heading) * (0.5f * length);
        return (new Goal(centre + half, heading), new Goal(centre - half, MobBrain.WrapAngle(heading + Mathf.Pi)));
    }

    /// <summary>The direction along the goal's line (unit XZ): from the middle towards the post on its left (+).</summary>
    public static Vector2 Across(float yaw) => new(MathF.Cos(yaw), -MathF.Sin(yaw));

    /// <summary>
    /// Whether a ball whose centre moved from <paramref name="from"/> to <paramref name="to"/> (one frame;
    /// scene space, like <paramref name="centre"/>, the middle of the goal line, and <paramref name="baseHeight"/>,
    /// the goal's foot) crossed from the field into the goal's mouth: through its plane between the posts' inner
    /// sides and under the crossbar's underside, the ball's centre above the foot.
    /// </summary>
    public static bool Crosses(Vector2 centre, float yaw, float baseHeight, Vector3 from, Vector3 to)
    {
        Vector2 normal = MobBrain.Forward(yaw), across = Across(yaw);
        float z0 = (new Vector2(from.X, from.Z) - centre).Dot(normal), z1 = (new Vector2(to.X, to.Z) - centre).Dot(normal);
        if (!(z0 < 0f && z1 >= 0f))
            return false;
        float t = z0 / (z0 - z1);
        Vector3 at = from.Lerp(to, t);
        float side = (new Vector2(at.X, at.Z) - centre).Dot(across), up = at.Y - baseHeight;
        return MathF.Abs(side) < 0.5f * Width && up > 0f && up < Height;
    }
}
