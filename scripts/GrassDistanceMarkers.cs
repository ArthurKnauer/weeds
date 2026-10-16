using System.Collections.Generic;
using Godot;

namespace Meadow;

/// <summary>
/// Debug overlay (6, settings menu → Debug): a vertical line into the ground at every distance in
/// <see cref="GrassDistances"/> for the grass field, labelled
/// "name: N m". The lines fan out ahead of the view, nearest on the left, each
/// at its exact horizontal distance from the viewer; they follow the view's
/// heading and are rebuilt every frame, so tuning and detail presets show at once.
/// <c>-- --distances</c> shows them from the start.
///
/// Lines are drawn in 3D (depth tested, so they meet the ground); labels are
/// drawn on screen at the line tops, clear of fog, and stacked upwards with a
/// leader where they would overlap.
/// </summary>
public partial class GrassDistanceMarkers : Node3D
{
    [Export] public GrassField Grass { get; set; } = null!;
    /// <summary>Where the lines meet the ground, and the ground's own blend distances.</summary>
    [Export] public Terrain Terrain { get; set; } = null!;
    /// <summary>Horizontal angle (degrees) the fan of markers spans ahead of the view.</summary>
    [Export] public float FanDegrees { get; set; } = 70f;
    /// <summary>Line height as an angle above the ground seen from the viewer.</summary>
    [Export] public float LineDegrees { get; set; } = 5f;
    /// <summary>Shortest line (m), so near markers stand clear of the grass.</summary>
    [Export] public float MinLineHeight { get; set; } = 1.4f;
    [Export] public int FontSize { get; set; } = 15;

    private static readonly Dictionary<GrassDistanceKind, Color> Colors = new()
    {
        [GrassDistanceKind.Density] = new Color(1f, 0.85f, 0.3f),
        [GrassDistanceKind.Lod] = new Color(0.35f, 0.9f, 1f),
        [GrassDistanceKind.Shading] = new Color(1f, 0.45f, 0.95f),
        [GrassDistanceKind.Range] = new Color(1f, 0.4f, 0.35f),
        [GrassDistanceKind.Interaction] = new Color(0.6f, 1f, 0.5f),
        [GrassDistanceKind.Ground] = new Color(0.85f, 0.75f, 0.6f),
    };

    private readonly ImmediateMesh _lines = new();
    private readonly Control _canvas = new() { MouseFilter = Control.MouseFilterEnum.Ignore };
    private readonly List<(string Text, Color Color, Vector2 Anchor)> _labels = new();
    private readonly List<Rect2> _placed = new();

    public override void _Ready()
    {
        if (!NodeRefs.Validate(this))
            return;
        AddChild(new MeshInstance3D
        {
            Mesh = _lines,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                VertexColorUseAsAlbedo = true,
                DisableFog = true,
            },
        });
        var layer = new CanvasLayer();
        layer.AddChild(_canvas);
        AddChild(layer);
        _canvas.Draw += DrawLabels;
        Shown = CommandLine.Has("--distances");
    }

    public override void _Notification(int what)
    {
        // The canvas joins the tree in _Ready; free it too when that never ran
        // (an instance built off-tree, e.g. main.tscn in the unit tests).
        if (what == NotificationPredelete && _canvas.GetParent() == null)
            _canvas.Free();
    }

    public bool Shown
    {
        get => Visible;
        set
        {
            Visible = value;
            _canvas.Visible = value; // a CanvasLayer does not inherit a Node3D's visibility
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!@event.IsActionPressed(InputActions.ToggleDistanceMarkers))
            return;
        Shown = !Shown;
        Toasts.Post($"Grass distance markers: {Toasts.OnOff(Shown)}");
    }

    public override void _Process(double delta)
    {
        if (!Visible)
            return;
        using var _ = FrameProfiler.Measure("Distance markers");

        _lines.ClearSurfaces();
        _labels.Clear();
        Camera3D? camera = GetViewport().GetCamera3D();
        if (camera != null)
            Build(camera, GrassDistances.Of(Grass, Terrain.TerrainMaterial));
        _canvas.QueueRedraw();
    }

    private void Build(Camera3D camera, List<GrassDistance> distances)
    {
        if (distances.Count == 0)
            return;
        Vector3 eye = camera.GlobalPosition;
        Vector3 forward = -camera.GlobalBasis.Z with { Y = 0f };
        forward = forward.LengthSquared() > 1e-6f ? forward.Normalized() : Vector3.Forward;

        _lines.SurfaceBegin(Mesh.PrimitiveType.Lines);
        for (int i = 0; i < distances.Count; i++)
        {
            GrassDistance marker = distances[i];
            float u = distances.Count > 1 ? i / (float)(distances.Count - 1) - 0.5f : 0f;
            Vector3 dir = forward.Rotated(Vector3.Up, -Mathf.DegToRad(FanDegrees * u));
            Vector3 foot = eye + dir * marker.Meters;
            foot.Y = Terrain.TryGetHeight(foot, out float h) ? h : eye.Y - 1.7f;
            float height = Mathf.Max(marker.Meters * Mathf.Tan(Mathf.DegToRad(LineDegrees)), MinLineHeight);
            Vector3 top = foot + Vector3.Up * height;
            Color color = Colors[marker.Kind];

            _lines.SurfaceSetColor(color);
            _lines.SurfaceAddVertex(foot - Vector3.Up * 0.5f);
            _lines.SurfaceSetColor(color);
            _lines.SurfaceAddVertex(top);

            if (!camera.IsPositionBehind(top))
                _labels.Add(($"{marker.Name}: {marker.Meters:0.#} m", color, camera.UnprojectPosition(top)));
        }
        _lines.SurfaceEnd();
    }

    /// <summary>Labels nearest first, each lifted until it clears those already placed.</summary>
    private void DrawLabels()
    {
        Font font = ThemeDB.FallbackFont;
        float lineHeight = font.GetHeight(FontSize);
        _placed.Clear();
        foreach (var (text, color, anchor) in _labels)
        {
            Vector2 size = font.GetStringSize(text, HorizontalAlignment.Left, -1, FontSize);
            var rect = new Rect2(anchor.X - size.X * 0.5f, anchor.Y - lineHeight - 4f, size.X, lineHeight);
            for (int guard = 0; guard < _labels.Count && Overlaps(rect); guard++)
                rect.Position -= new Vector2(0f, lineHeight + 2f);
            _placed.Add(rect);

            if (rect.End.Y < anchor.Y - 6f)
                _canvas.DrawLine(anchor, new Vector2(anchor.X, rect.End.Y), color with { A = 0.6f });
            Vector2 baseline = rect.Position + new Vector2(0f, font.GetAscent(FontSize));
            _canvas.DrawStringOutline(font, baseline, text, HorizontalAlignment.Left, -1, FontSize, 5, new Color(0f, 0f, 0f, 0.75f));
            _canvas.DrawString(font, baseline, text, HorizontalAlignment.Left, -1, FontSize, color);
        }
    }

    private bool Overlaps(Rect2 rect)
    {
        foreach (Rect2 other in _placed)
        {
            if (rect.Grow(2f).Intersects(other))
                return true;
        }
        return false;
    }
}
