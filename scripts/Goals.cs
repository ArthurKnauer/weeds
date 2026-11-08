using System;
using System.Collections.Generic;
using Godot;

namespace Meadow;

/// <summary>
/// The two goals of the pumpkins' field (<see cref="GoalLayout.Field"/>): the player's spawn point is the
/// middle of the field, its long side along the way the player first faces, the goals
/// <see cref="FieldLength"/> apart, one ahead and one behind. They are placed once, on the
/// <see cref="PlaceFrame"/>th frame (the player stands and faces as the game put it by then). Each stands
/// as two white posts and a crossbar, cylinders a pumpkin bounces off (a <see cref="StaticBody3D"/>), and a rigid net behind
/// them (<see cref="AddNet"/>: four thin boxes, a grid mesh); a score pole stands at the halfway line outside each touchline (<see cref="ShowScore"/>), on <see cref="Ground"/>: the crossbar level over the higher post's foot, each post reaching down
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
    }

    /// <summary>A score pole beside the field: its body, its foot (scene Y) and the card's two faces (+Z, −Z of the body).</summary>
    private sealed class Pole
    {
        public StaticBody3D Body = null!;
        public float Base;
        public Label3D[] Faces = [];
    }

    private readonly List<Standing> _standing = new();
    private readonly List<Pole> _poles = new();
    private int[] _score = [0, 0];
    private readonly HashSet<Node> _bodies = new();
    private IGround _ground = null!;
    private StandardMaterial3D? _white;
    private PhysicsMaterial? _material;
    private Shader _netShader = GD.Load<Shader>("res://shaders/goal_net.gdshader");
    private int _frames;
    private uint _fireworks;
    private AudioStream? _bang;
    private readonly List<Firework> _celebrations = new();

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
        // Two slots allow overlapping goals without allocating effects during play.
        _celebrations.Add(Firework.Prepare(this, _bang));
        _celebrations.Add(Firework.Prepare(this, _bang));
    }

    private void OnOriginShifted(Vector3 shift)
    {
        foreach (Firework effect in _celebrations) effect.GlobalPosition -= shift;
        foreach (Standing goal in _standing)
        {
            goal.Body.GlobalPosition -= shift;
            goal.Base -= shift.Y;
        }
        foreach (Pole pole in _poles)
        {
            pole.Body.GlobalPosition -= shift;
            pole.Base -= shift.Y;
        }
    }

    public override void _Process(double delta)
    {
        if (_white == null || ++_frames != PlaceFrame)
            return;
        // The field around where the player stands, along the way it faces (its body looks along −Z).
        Vector3 look = -Target.GlobalBasis.Z;
        float heading = MobBrain.HeadingTo(new Vector2(look.X, look.Z), 0f);
        // `--field-yaw=DEG` turns the field that far from the way the player faces, e.g. to look across it at a score pole.
        if (float.TryParse(CommandLine.Value("--field-yaw"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float turn))
            heading = MobBrain.WrapAngle(heading + Mathf.DegToRad(turn));
        Vector2 centre = WorldOrigin.ToWorld(Target.GlobalPosition);
        // `--field-along=M` slides the field's middle that many metres back along its length, so the player stands M m nearer the goal ahead.
        if (float.TryParse(CommandLine.Value("--field-along"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float slide))
            centre -= MobBrain.Forward(heading) * slide;
        Field = new PlayingField(centre, heading, FieldLength, FieldWidth);
        PitchSurface.Configure(Field);
        (Goal ahead, Goal behind) = GoalLayout.Field(Field.Centre, heading, FieldLength);
        _standing.Add(Build(ahead));
        _standing.Add(Build(behind));
        for (int side = 0; side < 2; side++)
            _poles.Add(BuildPole(Field, side == 0 ? 1f : -1f));
        ShowScore(_score);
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
        AddNet(body, half, bar - foot);
        return new Standing { Goal = goal, Body = body, Base = foot };
    }

    // The rigid net behind the goal (+Z of the body is away from the field): top, back, two sides, each one thin collision box
    // and a grid panel, plus a visual 45 degree brace from each post's top to the side panel. The net has its own body, not in
    // _bodies: a pumpkin stopping in it plays no post sound. The sides and back start NetDrop below the foot.
    private void AddNet(StaticBody3D goal, float half, float top)
    {
        var body = new StaticBody3D { Name = "Net", PhysicsMaterialOverride = _material };
        goal.AddChild(body);
        float depth = GoalLayout.NetDepth, drop = GoalLayout.NetDrop, t = GoalLayout.NetThickness;
        float high = top + drop, mid = 0.5f * (top - drop); // wall height, its middle (body Y)
        // (size across X, Y, Z of the box; its centre)
        (Vector3 size, Vector3 at)[] boxes =
        [
            (new Vector3(2f * half, t, depth), new Vector3(0f, top, 0.5f * depth)),   // top
            (new Vector3(2f * half, high, t), new Vector3(0f, mid, depth)),           // back
            (new Vector3(t, high, depth), new Vector3(half, mid, 0.5f * depth)),      // left
            (new Vector3(t, high, depth), new Vector3(-half, mid, 0.5f * depth)),     // right
        ];
        foreach ((Vector3 size, Vector3 at) in boxes)
        {
            body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size }, Position = at });
            // The panel is the box's biggest face: a quad facing the box's thin axis.
            Vector2 panel; Basis face;
            if (size.Y <= size.X && size.Y <= size.Z) { panel = new Vector2(size.X, size.Z); face = new Basis(Vector3.Right, -Mathf.Pi / 2f); }
            else if (size.Z <= size.X) { panel = new Vector2(size.X, size.Y); face = Basis.Identity; }
            else { panel = new Vector2(size.Z, size.Y); face = new Basis(Vector3.Up, Mathf.Pi / 2f); }
            body.AddChild(new MeshInstance3D { Mesh = new QuadMesh { Size = panel, Material = NetMaterial(panel) }, Transform = new Transform3D(face, at), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        }
        // Braces: from each post's top, back and down at 45 degrees to the side panel.
        float run = GoalLayout.BraceLength, length = run * MathF.Sqrt(2f);
        foreach (float side in new[] { 1f, -1f })
            body.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.5f * GoalLayout.PostRadius, BottomRadius = 0.5f * GoalLayout.PostRadius, Height = length, RadialSegments = 8, Rings = 1, Material = _white },
                // A cylinder lies along Y: turn it 45 degrees about X so it runs from (top, z 0) to (top - run, z run).
                Transform = new Transform3D(new Basis(Vector3.Right, -Mathf.Pi / 4f), new Vector3(side * half, top - 0.5f * run, 0.5f * run)),
            });
    }

    private ShaderMaterial NetMaterial(Vector2 size)
    {
        var material = new ShaderMaterial { Shader = _netShader };
        material.SetShaderParameter("size", size);
        material.SetShaderParameter("cell", GoalLayout.NetCell);
        return material;
    }

    /// <summary>The score card: a black panel this wide, high and thick (m), at the top of a white pole <see cref="PoleHeight"/> m high standing <see cref="PoleOutside"/> m outside the touchline.</summary>
    public const float CardWidth = 6f, CardHeight = 2.4f, CardDepth = 0.2f, PoleHeight = 5f, PoleOutside = 3f;

    // One pole at the halfway line on a touchline (`side` +1: the field's +Across one, −1 the other), the card's flat faces
    // pointing across the field so both can be read from the field and from behind the pole.
    private Pole BuildPole(PlayingField field, float side)
    {
        Vector2 world = field.Centre + field.Across * (side * (0.5f * field.Width + PoleOutside));
        Vector3 at = WorldOrigin.ToScene(world.X, 0f, world.Y);
        float foot = Height(new Vector2(at.X, at.Z));
        float yaw = MathF.Atan2(field.Across.X, field.Across.Y); // turns the body's +Z to the field's Across
        var body = new StaticBody3D { Name = "ScorePole", PhysicsMaterialOverride = _material };
        AddChild(body);
        _bodies.Add(body);
        body.GlobalTransform = new Transform3D(new Basis(Vector3.Up, yaw), new Vector3(at.X, foot, at.Z));
        float cardY = PoleHeight + 0.5f * CardHeight;
        body.AddChild(new CollisionShape3D
        {
            Shape = new CylinderShape3D { Radius = GoalLayout.PostRadius, Height = PoleHeight + 1f },
            Position = new Vector3(0f, 0.5f * (PoleHeight - 1f), 0f), // 1 m below the foot for uneven ground
        });
        body.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = GoalLayout.PostRadius, BottomRadius = GoalLayout.PostRadius, Height = PoleHeight + 1f, RadialSegments = 12, Rings = 1, Material = _white },
            Position = new Vector3(0f, 0.5f * (PoleHeight - 1f), 0f),
        });
        var black = new StandardMaterial3D { AlbedoColor = Colors.Black, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, DisableFog = true }; // black at any distance
        body.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(CardWidth, CardHeight, CardDepth), Material = black },
            Position = new Vector3(0f, cardY, 0f),
        });
        var faces = new Label3D[2];
        for (int face = 0; face < 2; face++)
        {
            faces[face] = new Label3D
            {
                Text = "0 : 0", FontSize = 256, PixelSize = 0.0055f, OutlineSize = 0, Modulate = Colors.White,
                DoubleSided = false, Shaded = false,
                Position = new Vector3(0f, cardY, (0.5f * CardDepth + 0.01f) * (face == 0 ? 1f : -1f)),
                Rotation = new Vector3(0f, face == 0 ? 0f : Mathf.Pi, 0f),
            };
            body.AddChild(faces[face]);
        }
        return new Pole { Body = body, Base = foot, Faces = faces };
    }

    /// <summary>
    /// The two cards' text: each face reads "left : right", the left number the score of the team (index into
    /// <paramref name="score"/>: team t defends goal t, goal 0 being the one ahead along the field) whose half lies on
    /// the reader's left, so it lays out like the halves seen from there.
    /// </summary>
    public void ShowScore(int[] score)
    {
        _score = (int[])score.Clone();
        if (Field == null)
            return;
        Vector3 along = new(Field.Along.X, 0f, Field.Along.Y);
        foreach (Pole pole in _poles)
            for (int face = 0; face < 2; face++)
            {
                Vector3 normal = pole.Body.GlobalBasis * new Vector3(0f, 0f, face == 0 ? 1f : -1f);
                int team = LeftTeam(normal, along);
                pole.Faces[face].Text = FormatScore(score[team], score[1 - team]);
            }
    }

    /// <summary>The team whose half is on the left of a reader facing a card face whose normal is <paramref name="normal"/> (the reader looks against it): team 0's half lies ahead along <paramref name="along"/>.</summary>
    public static int LeftTeam(Vector3 normal, Vector3 along) => Vector3.Up.Cross(-normal).Dot(along) > 0f ? 0 : 1;

    /// <summary>"left : right".</summary>
    public static string FormatScore(int left, int right) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{left} : {right}");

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

    /// <summary>Whether <paramref name="body"/> is a standing goal's (its posts and crossbar) or a score pole.</summary>
    public bool IsGoal(Node body) => _bodies.Contains(body);

    /// <summary>
    /// A firework for a ball scored at <paramref name="ball"/> through a goal with its top corners at
    /// <paramref name="left"/> and <paramref name="right"/> (scene space; <see cref="TryScore"/>), with its sound.
    /// </summary>
    public void Celebrate(Vector3 ball, Vector3 left, Vector3 right)
    {
        Firework? prepared = _celebrations.Find(effect => !effect.Busy);
        if (prepared == null)
        {
            // More simultaneous celebrations than the pool: retain this extra slot too.
            prepared = Firework.Prepare(this, _bang);
            _celebrations.Add(prepared);
        }
        prepared.Play(ball, left, right, MobRandom.Next(ref _fireworks));
    }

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
