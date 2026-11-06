using System;
using System.Linq;
using Godot;

namespace Meadow;

/// <summary>
/// The kids' menu: the first thing Esc opens (<see cref="SettingsMenu"/>), three big picture buttons that need no
/// reading. Choose a team (the two heads, a skeleton's and a zombie's, rendered from the real models), Resume (a back
/// arrow) and Exit (a door); a cogwheel at the top right opens the full menu. It only reports what was pressed
/// (<see cref="TeamPicked"/>, <see cref="ResumePressed"/>, <see cref="ExitPressed"/>, <see cref="SettingsPressed"/>);
/// <see cref="SettingsMenu"/> acts on it. The team being played is framed in the accent colour and ticked
/// (<see cref="SetPlayed"/>). The heads are built the first time the menu is shown (<see cref="PrepareHeads"/>), so a
/// game that never opens it pays nothing.
/// </summary>
public partial class KidMenu : Control
{
    /// <summary>The team buttons' order and the full menu's "Play for" order: the skeletons are team 0, the zombies team 1.</summary>
    private static readonly MobKind[] TeamKinds = [MobKind.Skeleton, MobKind.Zombie];
    private static readonly string[] TeamNames = ["Skeletons", "Zombies"];

    /// <summary>A team was picked (0 skeletons, 1 zombies).</summary>
    public event Action<int>? TeamPicked;
    public event Action? ResumePressed, ExitPressed, SettingsPressed;

    private const int HeadPixels = 320;

    private readonly Button[] _teamButtons = new Button[TeamKinds.Length];
    private readonly TextureRect[] _ticks = new TextureRect[TeamKinds.Length];
    private Button _resume = null!;
    private bool _headsBuilt;
    private int _played = -1;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        var centre = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        centre.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(centre);
        var panel = new PanelContainer { ThemeTypeVariation = UiTheme.DialogPanel };
        centre.AddChild(panel);
        var column = new VBoxContainer { ThemeTypeVariation = UiTheme.Spaced };
        panel.AddChild(column);

        // The cogwheel, top right: the full menu.
        var top = new HBoxContainer();
        column.AddChild(top);
        top.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        Button cog = IconButton(Icons.Cogwheel, new Vector2(72f, 72f), 8f);
        cog.Name = "Cogwheel";
        cog.Pressed += () => SettingsPressed?.Invoke();
        top.AddChild(cog);

        var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        row.AddThemeConstantOverride("separation", 56);
        column.AddChild(row);

        // Choose team: two heads.
        var heads = new HBoxContainer();
        heads.AddThemeConstantOverride("separation", 28);
        row.AddChild(heads);
        for (int team = 0; team < TeamKinds.Length; team++)
        {
            int picked = team;
            Button button = new() { Name = "Team" + TeamNames[team], ThemeTypeVariation = UiTheme.KidButton, CustomMinimumSize = new Vector2(HeadPixels + 40f, HeadPixels + 40f) };
            button.Pressed += () => TeamPicked?.Invoke(picked);
            _teamButtons[team] = button;
            // The tick on the team being played, in the corner.
            var tick = new TextureRect
            {
                Texture = Icons.Make(Icons.Tick, 96), Visible = false, MouseFilter = MouseFilterEnum.Ignore,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                CustomMinimumSize = new Vector2(64f, 64f),
            };
            tick.AnchorLeft = tick.AnchorRight = 1f;
            tick.OffsetLeft = -72f;
            tick.OffsetRight = -8f;
            tick.OffsetTop = 8f;
            tick.OffsetBottom = 72f;
            button.AddChild(tick);
            _ticks[team] = tick;
            heads.AddChild(Captioned(button, TeamNames[team]));
        }

        row.AddChild(new VSeparator());

        _resume = IconButton(Icons.Back, new Vector2(240f, 240f), 24f);
        _resume.Name = "Resume";
        _resume.Pressed += () => ResumePressed?.Invoke();
        row.AddChild(Captioned(_resume, "Back to the game", 240f));

        Button exit = IconButton(Icons.Door, new Vector2(240f, 240f), 24f);
        exit.Name = "Exit";
        exit.Pressed += () => ExitPressed?.Invoke();
        row.AddChild(Captioned(exit, "Exit", 240f));
    }

    /// <summary>Called as the menu is shown: builds the heads once, marks the team played, and puts the keyboard focus on Resume.</summary>
    public void Present(int playedTeam)
    {
        PrepareHeads();
        SetPlayed(playedTeam);
        _resume.GrabFocus();
    }

    /// <summary>Frames and ticks team <paramref name="team"/>'s button, the one the human plays for (-1: none).</summary>
    public void SetPlayed(int team)
    {
        if (team == _played)
            return;
        _played = team;
        for (int i = 0; i < _teamButtons.Length; i++)
        {
            _teamButtons[i].ThemeTypeVariation = i == team ? UiTheme.KidButtonPlayed : UiTheme.KidButton;
            _ticks[i].Visible = i == team;
        }
    }

    private static Control Captioned(Control button, string text, float width = 0f)
    {
        var box = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        box.AddThemeConstantOverride("separation", 14);
        if (width > 0f)
            box.CustomMinimumSize = new Vector2(width, 0f);
        box.AddChild(button);
        box.AddChild(new Label { Text = text, ThemeTypeVariation = UiTheme.KidLabel, HorizontalAlignment = HorizontalAlignment.Center });
        return box;
    }

    private static Button IconButton(string svg, Vector2 size, float margin)
    {
        var button = new Button { ThemeTypeVariation = UiTheme.KidButton, CustomMinimumSize = size };
        var icon = new TextureRect
        {
            Texture = Icons.Make(svg, 256), MouseFilter = MouseFilterEnum.Ignore,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
        };
        icon.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect, LayoutPresetMode.Minsize, (int)margin);
        button.AddChild(icon);
        return button;
    }

    // --- The heads ------------------------------------------------------------------

    private void PrepareHeads()
    {
        if (_headsBuilt)
            return;
        _headsBuilt = true;
        for (int team = 0; team < TeamKinds.Length; team++)
        {
            var head = new SubViewportContainer { Stretch = true, MouseFilter = MouseFilterEnum.Ignore };
            head.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect, LayoutPresetMode.Minsize, 20);
            _teamButtons[team].AddChild(head); // in the tree first: the camera aims by global transforms
            _teamButtons[team].MoveChild(head, 0);
            BuildHead(head, TeamKinds[team]);
        }
    }

    /// <summary>
    /// The kind's real model in a viewport of its own (own world, lit, transparent), the camera on its head bone:
    /// the body below the neck is cut off by the frame. Drawn once.
    /// </summary>
    private static void BuildHead(SubViewportContainer container, MobKind kind)
    {
        var viewport = new SubViewport
        {
            OwnWorld3D = true, TransparentBg = true, Size = new Vector2I(HeadPixels, HeadPixels),
            RenderTargetUpdateMode = SubViewport.UpdateMode.Once, Msaa3D = Viewport.Msaa.Msaa4X,
        };
        container.AddChild(viewport);

        var environment = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color(0f, 0f, 0f, 0f),
            AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = new Color(0.8f, 0.82f, 0.9f), AmbientLightEnergy = 0.45f,
        };
        viewport.AddChild(new WorldEnvironment { Environment = environment });
        viewport.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-25f, 25f, 0f), LightEnergy = 1.3f, LightColor = new Color(1f, 0.95f, 0.85f) });

        var model = GD.Load<PackedScene>(MobMesh.Path(kind)).Instantiate<Node3D>();
        model.Scale = Vector3.One * MobMesh.Scale(kind);
        // The GLBs carry no materials: the mobs' atlas, lit by the viewport's own light.
        var skin = new StandardMaterial3D { AlbedoTexture = GD.Load<Texture2D>(MobMesh.AtlasPath), Roughness = 1f };
        foreach (Node node in model.FindChildren("*", nameof(MeshInstance3D), true, false))
            ((MeshInstance3D)node).MaterialOverride = skin;
        viewport.AddChild(model);
        Vector3 head = Vector3.Up * 1.4f;
        foreach (Node node in model.FindChildren("*", nameof(Skeleton3D), true, false))
        {
            var skeleton = (Skeleton3D)node;
            int bone = skeleton.FindBone(MobRig.BoneNames[(int)RigBone.Head]);
            if (bone >= 0)
                head = skeleton.GlobalTransform * skeleton.GetBoneGlobalRest(bone).Origin;
        }
        head += Vector3.Up * HeadCentreAbove * MobMesh.Scale(kind);
        var camera = new Camera3D { Fov = 24f, Current = true };
        viewport.AddChild(camera);
        camera.Position = head + new Vector3(0f, 0.03f, CameraDistance);
        camera.LookAt(head, Vector3.Up);
    }

    /// <summary>The head's middle above its bone's joint, and the camera's distance in front of it (m).</summary>
    private const float HeadCentreAbove = 0.16f, CameraDistance = 3.3f;
}

/// <summary>The kids' menu's pictures: simple vector shapes drawn from SVG text, in the <see cref="UiTheme"/> palette.</summary>
public static class Icons
{
    private static string Hex(Color c) => "#" + c.ToHtml(false);
    private static readonly string Gold = Hex(UiTheme.Accent), Cream = Hex(UiTheme.Bright);

    private static string Wrap(string body) => $"<svg xmlns='http://www.w3.org/2000/svg' width='100' height='100' viewBox='0 0 100 100'>{body}</svg>";

    /// <summary>A back arrow: a green disc with a white arrow pointing left.</summary>
    public static readonly string Back = Wrap(
        "<circle cx='50' cy='50' r='44' fill='#3fa34d'/>"
        + "<path d='M24 50 L50 24 L50 40 L77 40 L77 60 L50 60 L50 76 Z' fill='#fff' stroke='#fff' stroke-width='5' stroke-linejoin='round'/>");

    /// <summary>A door standing open on a dark doorway, with an arrow out of it.</summary>
    public static readonly string Door = Wrap(
        "<rect x='14' y='8' width='52' height='84' rx='3' fill='#2a1c10'/>"
        + "<path d='M14 8 L46 17 L46 83 L14 92 Z' fill='#b9763a' stroke='#7a4a1f' stroke-width='3' stroke-linejoin='round'/>"
        + "<path d='M20 22 L40 27 L40 46 L20 47 Z M20 56 L40 56 L40 73 L20 78 Z' fill='#9a6029'/>"
        + $"<circle cx='39' cy='52' r='3.2' fill='{Gold}'/>"
        + "<path d='M56 50 L84 50 M72 38 L86 50 L72 62' fill='none' stroke='#ff6b57' stroke-width='9' stroke-linecap='round' stroke-linejoin='round'/>");

    /// <summary>A cogwheel: eight teeth round a disc with a hole.</summary>
    public static readonly string Cogwheel = Wrap(
        "<g fill='" + Cream + "'>"
        + string.Concat(Enumerable.Range(0, 8).Select(i => $"<rect x='42' y='6' width='16' height='26' rx='3' transform='rotate({i * 45} 50 50)'/>"))
        + "<circle cx='50' cy='50' r='30'/></g><circle cx='50' cy='50' r='12' fill='#292f2c'/>");

    /// <summary>A white tick in a gold disc: the team being played.</summary>
    public static readonly string Tick = Wrap(
        $"<circle cx='50' cy='50' r='46' fill='{Gold}'/>"
        + "<path d='M27 52 L44 69 L74 33' fill='none' stroke='#1a1712' stroke-width='11' stroke-linecap='round' stroke-linejoin='round'/>");

    /// <summary>Renders <paramref name="svg"/> (100 x 100 units) at <paramref name="pixels"/> across.</summary>
    public static ImageTexture Make(string svg, int pixels)
    {
        var image = new Image();
        image.LoadSvgFromString(svg, pixels / 100f);
        return ImageTexture.CreateFromImage(image);
    }
}
