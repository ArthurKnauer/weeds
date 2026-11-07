using System;
using System.Collections.Generic;
using Godot;

namespace Meadow;

/// <summary>
/// The ball debug view (B, <see cref="InputActions.ToggleBallDebug"/>): semi-transparent shapes for everything that
/// touches the ball, drawn as the zone the ball (its surface) has to touch, redrawn every frame from the live state:
/// cyan capsules, the field players' bodies the ball bounces off (the physical ones, near the ball); white, the ball's
/// collider; orange sectors, where a kick's foot meets the ball (<see cref="SoccerSettings.KickReach"/> less the ball's
/// radius, ±<see cref="SoccerSettings.ConeDegrees"/>, up to <see cref="PumpkinKicks.KickHeight"/>) for the human and
/// every dribbler, charger or swinger; green sectors, where a player takes or catches the ball into its dribble
/// (<see cref="SoccerSettings.ControlReach"/> less the radius, the front half, up to
/// <see cref="SoccerSettings.DribbleHeight"/>) for the human, the dribbler and the chasers; magenta spheres, a jumping
/// head (<see cref="SoccerHeader"/>); red spheres, a sliding foot (<see cref="SoccerSlide.Hits"/>) and a kicking foot at
/// its contact (<see cref="SoccerKick.Hits"/>), which knock the ball or stun a body; yellow, the dribble's spring (a line
/// from the ball to the point it is pulled to, <see cref="SoccerDribble.Assist"/>, and a marker there); pale blue capsules,
/// the goalies' hands (<see cref="MobGoalie.Hands"/>), where a ball in their zone may be caught.
/// Only players within <see cref="DebugRadius"/> of the ball are drawn, and the human always.
/// Each launch of the ball (<see cref="Launch"/>: a kick sets the ball's velocity outright, no impulse) shows for
/// <see cref="LaunchSeconds"/>: an arrow of that velocity (<see cref="ArrowSecondsPerMetre"/>: the metres it covers in that
/// many seconds), the flight it would take without bounces or roll (gravity only), the point aimed at (a cross with a
/// post), and a label with the speed and the angle up; kicks orange, headers magenta, tackles red, anything else white.
/// A kick whose swing met nothing shows a red cross at the kicker's feet with the reason (out of reach, too high,
/// outside the cone, a restart kick outward).
/// </summary>
public partial class Pumpkins
{
    /// <summary>The ball debug view is on.</summary>
    public bool DebugView { get; set; }
    /// <summary>Players farther than this (m) from the ball are left out of the debug view.</summary>
    public const float DebugRadius = 30f;

    private MeshInstance3D? _debugInstance;
    private ImmediateMesh? _debugMesh;
    private StandardMaterial3D? _debugFill, _debugLines;

    private static readonly Color DebugBody = new(0.2f, 0.85f, 1f, 0.3f), DebugBall = new(1f, 1f, 1f, 0.25f),
        DebugKick = new(1f, 0.55f, 0.1f, 0.22f), DebugControl = new(0.3f, 1f, 0.3f, 0.18f), DebugHead = new(1f, 0.2f, 1f, 0.35f),
        DebugHit = new(1f, 0.15f, 0.1f, 0.4f), DebugSpring = new(1f, 0.95f, 0.1f, 1f), DebugHands = new(0.55f, 0.6f, 1f, 0.15f);

    /// <summary>How long (s, real time) a launch or a miss stays in the debug view, and the arrow's length per m/s.</summary>
    public const float LaunchSeconds = 3f, ArrowSecondsPerMetre = 0.15f;

    private enum LaunchKind { Other, Kick, Header, Tackle }

    private readonly record struct LaunchRecord(Vector3 From, Vector3 Velocity, Vector3? Aim, LaunchKind Kind, ulong At);
    private readonly record struct MissRecord(Vector3 At, string Why, ulong When);

    private readonly List<LaunchRecord> _launches = new();
    private readonly List<MissRecord> _misses = new();
    private readonly List<Label3D> _debugLabels = new();
    private const int MaxRecords = 8;

    // Keeps a launch for the debug view (only while it is on).
    private void RecordLaunch(Vector3 from, Vector3 velocity, LaunchKind kind, Vector3? aim)
    {
        if (!DebugView)
            return;
        if (_launches.Count == MaxRecords)
            _launches.RemoveAt(0);
        _launches.Add(new LaunchRecord(from, velocity, aim, kind, Time.GetTicksMsec()));
    }

    // Keeps a kick that met nothing, at the kicker's feet (scene), and why.
    private void RecordMiss(Vector3 at, string why)
    {
        if (!DebugView)
            return;
        if (_misses.Count == MaxRecords)
            _misses.RemoveAt(0);
        _misses.Add(new MissRecord(at, why, Time.GetTicksMsec()));
    }

    // The floating origin moved: the records move with the world.
    private void ShiftDebug(Vector3 shift)
    {
        for (int k = 0; k < _launches.Count; k++)
            _launches[k] = _launches[k] with { From = _launches[k].From - shift, Aim = _launches[k].Aim - shift };
        for (int k = 0; k < _misses.Count; k++)
            _misses[k] = _misses[k] with { At = _misses[k].At - shift };
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!@event.IsActionPressed(InputActions.ToggleBallDebug))
            return;
        DebugView = !DebugView;
        Toasts.Post(DebugView ? "Ball debug view on (B)" : "Ball debug view off (B)");
        GetViewport().SetInputAsHandled();
    }

    // Redraws the debug shapes (or hides them) for this frame.
    private void DrawDebug()
    {
        if (!DebugView)
        {
            if (_debugInstance != null)
                _debugInstance.Visible = false;
            foreach (Label3D label in _debugLabels)
                label.Visible = false;
            _launches.Clear();
            _misses.Clear();
            return;
        }
        if (_debugInstance == null)
        {
            _debugMesh = new ImmediateMesh();
            _debugFill = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled, VertexColorUseAsAlbedo = true, DisableFog = true,
            };
            _debugLines = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, VertexColorUseAsAlbedo = true, NoDepthTest = true, DisableFog = true,
            };
            _debugInstance = new MeshInstance3D
            {
                Mesh = _debugMesh, TopLevel = true, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            AddChild(_debugInstance);
        }
        _debugInstance.Visible = true;
        _debugInstance.GlobalTransform = Transform3D.Identity;
        ImmediateMesh mesh = _debugMesh!;
        mesh.ClearSurfaces();
        if (_pumpkins.Count == 0)
            return;
        Vector3 ball = _pumpkins[0].Body.GlobalPosition;
        var ballXz = new Vector2(ball.X, ball.Z);

        mesh.SurfaceBegin(Mesh.PrimitiveType.Triangles, _debugFill);
        foreach (Pumpkin pumpkin in _pumpkins)
            DebugSphere(mesh, pumpkin.Body.GlobalPosition, PumpkinKicks.Radius, DebugBall);
        for (int b = 0; b < _mobBodyCount; b++)
            if (!_mobColliders[b].Disabled)
                DebugCapsule(mesh, _mobBodies[b].GlobalPosition, _mobShapes[b].Radius, _mobShapes[b].Height, DebugBody);
        MobStore? store = Mobs.Store;
        if (store != null)
        {
            SoccerMatch match = store.Soccer;
            SoccerSettings s = match.Settings;
            for (int i = 0; i < store.Count; i++)
            {
                bool human = store.Id[i] == match.HumanId;
                if ((store.Role[i] < 0 && store.Goal[i] < 0) || (!human && store.Position[i].DistanceSquaredTo(ballXz) > DebugRadius * DebugRadius))
                    continue;
                int team = SoccerTeams.TeamOf(store.Kind[i]);
                bool dribbler = store.Id[i] == match.Dribbler;
                bool kicking = store.KickKind[i] != SoccerKickKind.None || MobBrain.Swinging(store, i);
                bool chaser = team >= 0 && store.Id[i] == match.Chaser[team];
                Vector2 at = store.Position[i];
                float ground = store.GroundHeight[i] + store.Lift[i] + SoccerHeader.Lift(store, i), scale = store.Scale[i];
                Vector2 facing = MobBrain.Forward(store.Heading[i]);
                if (human || dribbler || kicking)
                    DebugSector(mesh, at, ground, facing, MathF.Max(0f, MathF.Max(s.ControlReach, s.KickReach) * scale - PumpkinKicks.Radius),
                        Mathf.DegToRad(s.ConeDegrees), PumpkinKicks.KickHeight, DebugKick);
                if (human || dribbler || chaser)
                    DebugSector(mesh, at, ground, facing, MathF.Max(0f, s.ControlReach * scale - PumpkinKicks.Radius),
                        MathF.PI / 2f, s.DribbleHeight, DebugControl);
                if (store.Goal[i] >= 0)
                {
                    // The goalie's hands: a ball touching this capsule in its zone may be caught.
                    MobBody body = MobBody.Of(store, i, Mobs.KindSettings(store.Kind[i]), at);
                    (float radius, float bottom, float top) = MobGoalie.Hands(body, scale);
                    DebugCapsule(mesh, new Vector3(at.X, 0.5f * (bottom + top), at.Y), radius, top - bottom + 2f * radius, DebugHands);
                }
                if (SoccerHeader.Jumping(store, i) && Mobs.KindSettings((MobKind)store.Kind[i]) is MobKindSettings kind)
                {
                    float head = MobBody.Of(store, i, kind, at).Top - SoccerHeader.HeadBelowTop * scale;
                    DebugSphere(mesh, new Vector3(at.X, head, at.Y), MathF.Max(0.05f, s.HeaderReach * scale), DebugHead);
                }
                if (store.Action[i] == MobAction.Slide && store.Left[i] < s.SlideSeconds)
                {
                    Vector2 foot = at + facing * (s.SlideFootAhead * scale);
                    DebugSphere(mesh, new Vector3(foot.X, store.GroundHeight[i] + 0.5f * s.SlideHeight * scale, foot.Y), s.SlideRadius * scale, DebugHit);
                }
                if (MobBrain.Swinging(store, i))
                {
                    Vector2 foot = at + facing * (SoccerKick.HitAhead * scale);
                    DebugSphere(mesh, new Vector3(foot.X, ground + 0.4f * scale, foot.Y), SoccerKick.HitRadius * scale, DebugHit);
                }
            }
        }
        mesh.SurfaceEnd();

        ulong now = Time.GetTicksMsec(), keep = (ulong)(LaunchSeconds * 1000f);
        _launches.RemoveAll(l => now - l.At > keep);
        _misses.RemoveAll(m => now - m.When > keep);
        int labels = 0;
        bool spring = store != null && SoccerDribble.IndexOf(store, store.Soccer.Dribbler) >= 0;
        if (spring || _launches.Count > 0 || _misses.Count > 0)
        {
            mesh.SurfaceBegin(Mesh.PrimitiveType.Lines, _debugLines);
            // The dribble's spring: from the ball to the point in front of the dribbler's feet it is pulled to.
            if (store != null && SoccerDribble.IndexOf(store, store.Soccer.Dribbler) is int d and >= 0
                && _pumpkins.Find(p => p.Id == store.Soccer.DribbleBall) is Pumpkin dribbled)
            {
                Vector2 target = store.Position[d] + store.Soccer.DribbleDir * SoccerDribble.Ahead(store.Soccer.Settings, SoccerHeader.Jumping(store, d));
                Vector3 from = dribbled.Body.GlobalPosition;
                var to = new Vector3(target.X, from.Y, target.Y);
                mesh.SurfaceSetColor(DebugSpring);
                DebugLine(mesh, from, to);
                DebugCross(mesh, to, 0.25f);
            }
            float gravity = (float)ProjectSettings.GetSetting("physics/3d/default_gravity");
            foreach (LaunchRecord launch in _launches)
            {
                Color color = launch.Kind switch
                {
                    LaunchKind.Kick => new Color(1f, 0.55f, 0.1f), LaunchKind.Header => new Color(1f, 0.3f, 1f),
                    LaunchKind.Tackle => new Color(1f, 0.2f, 0.15f), _ => Colors.White,
                };
                mesh.SurfaceSetColor(color);
                // The velocity it left with, as an arrow.
                Vector3 tip = launch.From + launch.Velocity * ArrowSecondsPerMetre;
                DebugLine(mesh, launch.From, tip);
                if (launch.Velocity.LengthSquared() > 1e-4f)
                {
                    Vector3 back = -launch.Velocity.Normalized() * 0.5f;
                    Vector3 side = launch.Velocity.Cross(Vector3.Up).LengthSquared() > 1e-6f ? launch.Velocity.Cross(Vector3.Up).Normalized() * 0.25f : Vector3.Right * 0.25f;
                    DebugLine(mesh, tip, tip + back + side);
                    DebugLine(mesh, tip, tip + back - side);
                }
                // Its flight under gravity alone, until it falls back to where it started (or 4 s).
                Vector3 last = launch.From;
                for (float t = 0.05f; t <= 4f; t += 0.05f)
                {
                    Vector3 next = launch.From + launch.Velocity * t + 0.5f * gravity * t * t * Vector3.Down;
                    DebugLine(mesh, last, next);
                    last = next;
                    if (next.Y < launch.From.Y - 0.05f && t > 0.1f)
                        break;
                }
                if (launch.Aim is Vector3 aim)
                {
                    DebugCross(mesh, aim, 0.6f);
                    DebugLine(mesh, aim, aim + Vector3.Up * 2f);
                }
                Vector3 v = launch.Velocity;
                float up = Mathf.RadToDeg(MathF.Atan2(v.Y, new Vector2(v.X, v.Z).Length()));
                DebugLabel(ref labels, launch.From + Vector3.Up * 1.2f, $"{launch.Kind}: {v.Length():0.0} m/s, {up:0}° up", color);
            }
            foreach (MissRecord miss in _misses)
            {
                mesh.SurfaceSetColor(new Color(1f, 0.15f, 0.1f));
                DebugCross(mesh, miss.At + Vector3.Up * 0.1f, 0.8f);
                DebugLabel(ref labels, miss.At + Vector3.Up * 2.2f, miss.Why, new Color(1f, 0.4f, 0.35f));
            }
            mesh.SurfaceEnd();
        }
        for (int k = labels; k < _debugLabels.Count; k++)
            _debugLabels[k].Visible = false;
    }

    private static void DebugLine(ImmediateMesh mesh, Vector3 a, Vector3 b)
    {
        mesh.SurfaceAddVertex(a);
        mesh.SurfaceAddVertex(b);
    }

    // A flat cross on the ground and a short upright, `size` m across, at `at` (scene).
    private static void DebugCross(ImmediateMesh mesh, Vector3 at, float size)
    {
        DebugLine(mesh, at - new Vector3(size, 0f, size), at + new Vector3(size, 0f, size));
        DebugLine(mesh, at - new Vector3(size, 0f, -size), at + new Vector3(size, 0f, -size));
        DebugLine(mesh, at - Vector3.Up * size * 0.5f, at + Vector3.Up * size * 0.5f);
    }

    // The next debug label from the pool, at `at` (scene), facing the camera, drawn over everything.
    private void DebugLabel(ref int used, Vector3 at, string text, Color color)
    {
        if (used == _debugLabels.Count)
        {
            var label = new Label3D
            {
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, NoDepthTest = true, FixedSize = true, PixelSize = 0.0012f,
                FontSize = 28, OutlineSize = 8, TopLevel = true, Shaded = false,
            };
            AddChild(label);
            _debugLabels.Add(label);
        }
        Label3D next = _debugLabels[used++];
        next.Visible = true;
        next.GlobalPosition = at;
        next.Text = text;
        next.Modulate = color;
    }

    private const int DebugRings = 8, DebugSegments = 16;

    // A sphere of `radius` round `centre` (scene), as triangles in the open surface.
    private static void DebugSphere(ImmediateMesh mesh, Vector3 centre, float radius, Color color) =>
        DebugCapsule(mesh, centre, radius, 2f * radius, color);

    // An upright capsule round `centre` (scene), `height` tall in all (at least twice the radius).
    private static void DebugCapsule(ImmediateMesh mesh, Vector3 centre, float radius, float height, Color color)
    {
        float half = MathF.Max(0f, 0.5f * height - radius);
        mesh.SurfaceSetColor(color);
        // Latitude rings from the bottom pole to the top one; the equator twice, at -half and +half: the cylinder between.
        Span<float> lat = stackalloc float[DebugRings + 2];
        Span<float> lift = stackalloc float[DebugRings + 2];
        int n = 0;
        for (int r = 0; r <= DebugRings; r++)
        {
            float phi = -MathF.PI / 2f + MathF.PI * r / DebugRings;
            if (r * 2 == DebugRings)
            {
                lat[n] = 0f; lift[n++] = -half;
                lat[n] = 0f; lift[n++] = half;
            }
            else
            {
                lat[n] = phi; lift[n++] = phi < 0f ? -half : half;
            }
        }
        for (int r = 0; r + 1 < n; r++)
            for (int k = 0; k < DebugSegments; k++)
            {
                Vector3 a = Ring(lat[r], lift[r], k), b = Ring(lat[r], lift[r], k + 1), c = Ring(lat[r + 1], lift[r + 1], k), e = Ring(lat[r + 1], lift[r + 1], k + 1);
                mesh.SurfaceAddVertex(a); mesh.SurfaceAddVertex(b); mesh.SurfaceAddVertex(e);
                mesh.SurfaceAddVertex(a); mesh.SurfaceAddVertex(e); mesh.SurfaceAddVertex(c);
            }

        Vector3 Ring(float phi, float y, int k)
        {
            float theta = 2f * MathF.PI * k / DebugSegments;
            (float sinPhi, float cosPhi) = MathF.SinCos(phi);
            (float sinTheta, float cosTheta) = MathF.SinCos(theta);
            return centre + new Vector3(radius * cosPhi * cosTheta, radius * sinPhi + y, radius * cosPhi * sinTheta);
        }
    }

    // An upright sector at `feet` (scene XZ, from `ground` up `height`), `radius` out along `facing` ± `half` (radians).
    private static void DebugSector(ImmediateMesh mesh, Vector2 feet, float ground, Vector2 facing, float radius, float half, float height, Color color)
    {
        if (!(radius > 0f))
            return;
        mesh.SurfaceSetColor(color);
        var bottom = new Vector3(feet.X, ground, feet.Y);
        Vector3 up = Vector3.Up * height;
        const int steps = 12;
        for (int k = 0; k < steps; k++)
        {
            Vector2 a = facing.Rotated(-half + 2f * half * k / steps) * radius, b = facing.Rotated(-half + 2f * half * (k + 1) / steps) * radius;
            Vector3 pa = bottom + new Vector3(a.X, 0f, a.Y), pb = bottom + new Vector3(b.X, 0f, b.Y);
            // Floor and roof fans, and the outer wall.
            mesh.SurfaceAddVertex(bottom); mesh.SurfaceAddVertex(pa); mesh.SurfaceAddVertex(pb);
            mesh.SurfaceAddVertex(bottom + up); mesh.SurfaceAddVertex(pb + up); mesh.SurfaceAddVertex(pa + up);
            mesh.SurfaceAddVertex(pa); mesh.SurfaceAddVertex(pb); mesh.SurfaceAddVertex(pb + up);
            mesh.SurfaceAddVertex(pa); mesh.SurfaceAddVertex(pb + up); mesh.SurfaceAddVertex(pa + up);
        }
        if (half >= MathF.PI - 1e-3f)
            return;
        foreach (float edge in new[] { -half, half })
        {
            Vector2 e = facing.Rotated(edge) * radius;
            Vector3 pe = bottom + new Vector3(e.X, 0f, e.Y);
            mesh.SurfaceAddVertex(bottom); mesh.SurfaceAddVertex(pe); mesh.SurfaceAddVertex(pe + up);
            mesh.SurfaceAddVertex(bottom); mesh.SurfaceAddVertex(pe + up); mesh.SurfaceAddVertex(bottom + up);
        }
    }
}
