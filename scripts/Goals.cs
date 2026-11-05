using System;
using System.Collections.Generic;
using Godot;

namespace Meadow;

/// <summary>
/// The two goals of the pumpkins' field (<see cref="GoalLayout.Field"/>): the player's spawn point is the
/// middle of the field, its long side along the way the player first faces, the goals
/// <see cref="FieldLength"/> apart, one ahead and one behind. They are placed once, on the
/// <see cref="PlaceFrame"/>th frame (the player stands and faces as the game put it by then). Each stands
/// as two white posts and a crossbar, cylinders a pumpkin bounces off (a <see cref="StaticBody3D"/>; no
/// net), on <see cref="Ground"/>: the crossbar level over the higher post's foot, each post reaching down
/// to its own. A pumpkin crossing a goal's mouth (<see cref="TryScore"/>, <see cref="GoalLayout.Crosses"/>)
/// scores: <see cref="Pumpkins"/> makes it glow and fade out and sets off a firework from it
/// (<see cref="Celebrate"/>, <see cref="Firework"/>). They move with <see cref="WorldOrigin.Shifted"/>.
/// </summary>
public partial class Goals : Node3D
{
    [Export] public Node3D Target { get; set; } = null!;
    /// <summary>What the goals stand on: an <see cref="IGround"/> (the boulders' node: the terrain and the boulders' tops).</summary>
    [Export] public Node Ground { get; set; } = null!;
    /// <summary>Seeds the fireworks' colours.</summary>
    [Export] public int Seed { get; set; } = 977;
    /// <summary>How long the field is (m, goal line to goal line), its middle the player's spawn point, and how wide: a real pitch's 105 × 68 m.</summary>
    [Export(PropertyHint.Range, "20,500,5")] public float FieldLength { get; set; } = 105f;
    [Export(PropertyHint.Range, "10,500,1")] public float FieldWidth { get; set; } = 68f;

    /// <summary>The field (null until <see cref="PlaceFrame"/>): the mobs spawn in it, the balls lie in it.</summary>
    public PlayingField? Field { get; private set; }

    /// <summary>The field was placed (once): <see cref="Mobs"/> and <see cref="Pumpkins"/> fill it.</summary>
    public event Action<PlayingField>? FieldPlaced;

    /// <summary>The frame the goals are placed on: after the player's deferred turn to face the start.</summary>
    public const int PlaceFrame = 2;

    /// <summary>How many goals stand (0 before <see cref="PlaceFrame"/>, then 2); how many have been scored since the start.</summary>
    public int Count => _standing.Count;
    public int Scored { get; private set; }

    private sealed class Standing
    {
        public Goal Goal;
        public StaticBody3D Body = null!;
        /// <summary>The goal's foot (scene Y, m): the higher post's ground.</summary>
        public float Base;
        /// <summary>The score card above the crossbar: its number, front and back.</summary>
        public Label3D[] Card = [];
    }

    private readonly List<Standing> _standing = new();
    private readonly HashSet<Node> _bodies = new();
    private IGround _ground = null!;
    private StandardMaterial3D? _white;
    private PhysicsMaterial? _material;
    private int _frames;
    private uint _fireworks;
    private AudioStream? _bang;

    public override void _EnterTree() => WorldOrigin.Shifted += OnOriginShifted;
    public override void _ExitTree()
    {
        WorldOrigin.Shifted -= OnOriginShifted;
        if (ReferenceEquals(PitchSurface.Current?.Field, Field)) PitchSurface.Reset();
    }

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
        foreach (Standing goal in _standing)
        {
            goal.Body.GlobalPosition -= shift;
            goal.Base -= shift.Y;
        }
    }

    public override void _Process(double delta)
    {
        if (_white == null || ++_frames != PlaceFrame)
            return;
        // The field around where the player stands, along the way it faces (its body looks along −Z).
        Vector3 look = -Target.GlobalBasis.Z;
        float heading = MobBrain.HeadingTo(new Vector2(look.X, look.Z), 0f);
        Field = new PlayingField(WorldOrigin.ToWorld(Target.GlobalPosition), heading, FieldLength, FieldWidth);
        PitchSurface.Configure(Field);
        (Goal ahead, Goal behind) = GoalLayout.Field(Field.Centre, heading, FieldLength);
        _standing.Add(Build(ahead));
        _standing.Add(Build(behind));
        FieldPlaced?.Invoke(Field);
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
        return new Standing { Goal = goal, Body = body, Base = foot, Card = AddCard(body, bar - foot + CardGap + 0.5f * CardHeight) };
    }

    /// <summary>The score card: a black panel this wide, high and thick (m), this far above the crossbar, its number white.</summary>
    public const float CardWidth = 4f, CardHeight = 3f, CardDepth = 0.2f, CardGap = 0.6f;

    // A black panel on a white post above the crossbar's middle, at `up` m over the goal's foot, with a white number on each face.
    private Label3D[] AddCard(StaticBody3D body, float up)
    {
        var black = new StandardMaterial3D { AlbedoColor = Colors.Black, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, DisableFog = true }; // black at any distance
        body.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(CardWidth, CardHeight, CardDepth), Material = black },
            Position = new Vector3(0f, up, 0f),
        });
        body.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = GoalLayout.PostRadius, BottomRadius = GoalLayout.PostRadius, Height = CardGap, RadialSegments = 12, Rings = 1, Material = _white },
            Position = new Vector3(0f, up - 0.5f * CardHeight - 0.5f * CardGap, 0f),
        });
        var faces = new Label3D[2];
        for (int side = 0; side < 2; side++)
        {
            faces[side] = new Label3D
            {
                Text = "0", FontSize = 256, PixelSize = 0.009f, OutlineSize = 0, Modulate = Colors.White,
                DoubleSided = false, Shaded = false,
                Position = new Vector3(0f, up, (0.5f * CardDepth + 0.01f) * (side == 0 ? 1f : -1f)),
                Rotation = new Vector3(0f, side == 0 ? 0f : Mathf.Pi, 0f),
            };
            body.AddChild(faces[side]);
        }
        return faces;
    }

    /// <summary>Shows <paramref name="score"/> on the card of the goal whose line's middle is nearest <paramref name="line"/> (world XZ).</summary>
    public void ShowScore(Vector2 line, int score)
    {
        Standing? nearest = null;
        foreach (Standing standing in _standing)
            if (nearest == null || standing.Goal.Centre.DistanceSquaredTo(line) < nearest.Goal.Centre.DistanceSquaredTo(line))
                nearest = standing;
        if (nearest == null)
            return;
        string text = score.ToString(System.Globalization.CultureInfo.InvariantCulture);
        foreach (Label3D face in nearest.Card)
            face.Text = text;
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
        foreach (Standing standing in _standing)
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
