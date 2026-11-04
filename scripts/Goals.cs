using System;
using System.Collections.Generic;
using Godot;

namespace Meadow;

/// <summary>
/// Goals for the pumpkins (<see cref="GoalLayout"/>: sparse, random, the same wherever the player comes
/// from): within <see cref="Radius"/> of <see cref="Target"/> each stands as two white posts and a
/// crossbar, cylinders a pumpkin bounces off (a <see cref="StaticBody3D"/>; no net), on
/// <see cref="Ground"/>: the crossbar level over the higher post's foot, each post reaching down to its
/// own. A pumpkin crossing a goal's mouth (<see cref="TryScore"/>, <see cref="GoalLayout.Crosses"/>) scores:
/// <see cref="Pumpkins"/> makes it glow and fade out and sets off a firework from it (<see cref="Celebrate"/>,
/// <see cref="Firework"/>). Goals
/// come and go as the player moves (checked every <see cref="StreamSeconds"/>) and move with
/// <see cref="WorldOrigin.Shifted"/>.
/// </summary>
public partial class Goals : Node3D
{
    [Export] public Node3D Target { get; set; } = null!;
    /// <summary>What the goals stand on: an <see cref="IGround"/> (the boulders' node: the terrain and the boulders' tops).</summary>
    [Export] public Node Ground { get; set; } = null!;
    [Export] public int Seed { get; set; } = 977;
    /// <summary>Goals stand within this distance (m) of the player; the ones beyond go.</summary>
    [Export(PropertyHint.Range, "20,500,5")] public float Radius { get; set; } = 160f;

    public const float StreamSeconds = 0.5f;

    /// <summary>How many goals stand now; how many have been scored since the start.</summary>
    public int Count => _standing.Count;
    public int Scored { get; private set; }

    private sealed class Standing
    {
        public Goal Goal;
        public StaticBody3D Body = null!;
        /// <summary>The goal's foot (scene Y, m): the higher post's ground.</summary>
        public float Base;
    }

    private readonly Dictionary<Vector2I, Standing> _standing = new();
    private readonly List<Vector2I> _gone = new();
    private readonly HashSet<Node> _bodies = new();
    /// <summary>The layout's answers so far (<see cref="GoalLayout.InCell"/>), emptied once it holds <see cref="LayoutCacheCells"/>.</summary>
    private readonly Dictionary<Vector2I, bool> _layout = new();
    private const int LayoutCacheCells = 20000;
    private IGround _ground = null!;
    private StandardMaterial3D? _white;
    private PhysicsMaterial? _material;
    private float _toStream;
    private uint _fireworks;
    private AudioStream? _bang;

    public override void _EnterTree() => WorldOrigin.Shifted += OnOriginShifted;
    public override void _ExitTree() => WorldOrigin.Shifted -= OnOriginShifted;

    public override void _Ready()
    {
        if (!NodeRefs.Validate(this))
            return;
        if (Ground is not IGround ground)
        {
            NodeRefs.Fail(this, $"Ground ({Ground.Name}) does not implement IGround");
            return;
        }
        _ground = ground;
        _white = new StandardMaterial3D { AlbedoColor = new Color(0.95f, 0.95f, 0.95f), Roughness = 0.5f };
        _material = new PhysicsMaterial { Friction = 0.5f, Bounce = 0f }; // the pumpkin's bounce counts
        _fireworks = MobRandom.Seed(Seed, -3);
        _bang = SoundFiles.Variants("fireworks", 1f);
    }

    private void OnOriginShifted(Vector3 shift)
    {
        foreach (Standing goal in _standing.Values)
        {
            goal.Body.GlobalPosition -= shift;
            goal.Base -= shift.Y;
        }
    }

    public override void _Process(double delta)
    {
        if (_white == null)
            return;
        _toStream -= (float)delta;
        if (_toStream > 0f && _standing.Count > 0)
            return;
        _toStream = StreamSeconds;
        Stream();
    }

    // Adds the goals of the cells within Radius of the player and removes the ones beyond.
    private void Stream()
    {
        if (_layout.Count > LayoutCacheCells)
            _layout.Clear(); // a long trip away: the answers are worked out again as needed
        Vector2 player = WorldOrigin.ToWorld(Target.GlobalPosition);
        Vector2I middle = GoalLayout.CellOf(player);
        int reach = Mathf.CeilToInt(Radius / GoalLayout.CellSize);
        float radiusSquared = Radius * Radius;
        for (int z = middle.Y - reach; z <= middle.Y + reach; z++)
        {
            for (int x = middle.X - reach; x <= middle.X + reach; x++)
            {
                var cell = new Vector2I(x, z);
                if (_standing.ContainsKey(cell) || !GoalLayout.InCell(x, z, Seed, out Goal goal, _layout)
                    || goal.Centre.DistanceSquaredTo(player) > radiusSquared)
                    continue;
                _standing[cell] = Build(goal);
            }
        }
        _gone.Clear();
        foreach ((Vector2I cell, Standing goal) in _standing)
            if (goal.Goal.Centre.DistanceSquaredTo(player) > (Radius + GoalLayout.CellSize) * (Radius + GoalLayout.CellSize))
                _gone.Add(cell);
        foreach (Vector2I cell in _gone)
        {
            _bodies.Remove(_standing[cell].Body);
            _standing[cell].Body.QueueFree();
            _standing.Remove(cell);
        }
    }

    private Standing Build(Goal goal)
    {
        Vector3 middle = WorldOrigin.ToScene(goal.Centre.X, 0f, goal.Centre.Y);
        Vector2 across = GoalLayout.Across(goal.Yaw);
        float half = 0.5f * GoalLayout.Width + GoalLayout.PostRadius, r = GoalLayout.PostRadius;
        Vector2 left = new Vector2(middle.X, middle.Z) + across * half, right = new Vector2(middle.X, middle.Z) - across * half;
        float leftGround = Height(left), rightGround = Height(right);
        float foot = MathF.Max(leftGround, rightGround), bar = foot + GoalLayout.Height + r;
        var body = new StaticBody3D { Name = "Goal", PhysicsMaterialOverride = _material };
        AddChild(body);
        _bodies.Add(body);
        body.GlobalTransform = new Transform3D(new Basis(Vector3.Up, goal.Yaw), new Vector3(middle.X, foot, middle.Z));
        // In the body's frame: +X along the line towards the left post (Across), Y up.
        AddCylinder(body, new Vector3(half, 0.5f * (bar + r + leftGround) - foot, 0f), bar + r - leftGround, Basis.Identity);
        AddCylinder(body, new Vector3(-half, 0.5f * (bar + r + rightGround) - foot, 0f), bar + r - rightGround, Basis.Identity);
        AddCylinder(body, new Vector3(0f, bar - foot, 0f), 2f * half + 2f * r, new Basis(Vector3.Back, Mathf.Pi / 2f));
        return new Standing { Goal = goal, Body = body, Base = foot };
    }

    private void AddCylinder(StaticBody3D body, Vector3 at, float length, Basis turn)
    {
        var transform = new Transform3D(turn, at);
        body.AddChild(new CollisionShape3D
        {
            Shape = new CylinderShape3D { Radius = GoalLayout.PostRadius, Height = length },
            Transform = transform,
        });
        body.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = GoalLayout.PostRadius, BottomRadius = GoalLayout.PostRadius, Height = length, RadialSegments = 12, Rings = 1, Material = _white },
            Transform = transform,
        });
    }

    private float Height(Vector2 sceneXz) =>
        _ground.TryGetHeight(new Vector3(sceneXz.X, 1e6f, sceneXz.Y), out float height) ? height : 0f;

    /// <summary>Whether <paramref name="body"/> is a standing goal's (its posts and crossbar).</summary>
    public bool IsGoal(Node body) => _bodies.Contains(body);

    /// <summary>
    /// A firework for a ball scored at <paramref name="ball"/> through a goal with its top corners at
    /// <paramref name="left"/> and <paramref name="right"/> (scene space; <see cref="TryScore"/>), with its sound.
    /// </summary>
    public void Celebrate(Vector3 ball, Vector3 left, Vector3 right) =>
        Firework.Launch(this, ball, left, right, _bang, MobRandom.Next(ref _fireworks));

    /// <summary>
    /// Whether a ball whose centre moved from <paramref name="from"/> to <paramref name="to"/> (scene space,
    /// one physics step) went through a standing goal's mouth (counted in <see cref="Scored"/>), and that
    /// goal's top corners (<paramref name="left"/>, <paramref name="right"/>: where its crossbar meets the
    /// posts, scene space).
    /// </summary>
    public bool TryScore(Vector3 from, Vector3 to, out Vector3 left, out Vector3 right)
    {
        left = right = default;
        foreach (Standing standing in _standing.Values)
        {
            Vector3 middle = WorldOrigin.ToScene(standing.Goal.Centre.X, 0f, standing.Goal.Centre.Y);
            var centre = new Vector2(middle.X, middle.Z);
            // Cheap first: both ends far from the goal can't cross it.
            float reach = 0.5f * GoalLayout.Width + 2f;
            if (new Vector2(from.X, from.Z).DistanceSquaredTo(centre) > reach * reach + from.DistanceSquaredTo(to)
                && new Vector2(to.X, to.Z).DistanceSquaredTo(centre) > reach * reach + from.DistanceSquaredTo(to))
                continue;
            if (!GoalLayout.Crosses(centre, standing.Goal.Yaw, standing.Base, from, to))
                continue;
            Scored++;
            Vector2 across = GoalLayout.Across(standing.Goal.Yaw) * (0.5f * GoalLayout.Width + GoalLayout.PostRadius);
            float top = standing.Base + GoalLayout.Height + GoalLayout.PostRadius;
            left = new Vector3(centre.X + across.X, top, centre.Y + across.Y);
            right = new Vector3(centre.X - across.X, top, centre.Y - across.Y);
            return true;
        }
        return false;
    }
}
