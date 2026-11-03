using System;
using Godot;

namespace Meadow;

/// <summary>
/// The slash in third person: a ribbon swept by the scythe's top end (from partway along the
/// staff out to the <c>Weapon.tip</c> bone, <see cref="PlayerAvatar"/>) while it sweeps, each part fading out
/// <see cref="Seconds"/> after the blade passed it. Drawn in the world (unshaded, transparent,
/// depth-tested), so the body hides it where it passes behind. The points are kept relative to
/// the feet, so the trail moves with the body (and a floating-origin shift doesn't tear it).
/// <see cref="PlayerAvatar"/> owns it and feeds it once per frame.
/// </summary>
public sealed class WeaponTrail : IDisposable
{
    /// <summary>How long a part of the trail shows after the blade passed it.</summary>
    public const float Seconds = 0.2f;
    private const int MaxSamples = 64;
    private static readonly Color HeadColor = new(1f, 1f, 1f), TailColor = new(0.75f, 0.85f, 1f);

    private readonly MeshInstance3D _instance;
    private readonly ImmediateMesh _mesh = new();
    private readonly (Vector3 inner, Vector3 outer, float age)[] _samples = new (Vector3, Vector3, float)[MaxSamples];
    private int _count;

    public WeaponTrail(Node parent)
    {
        var material = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            VertexColorUseAsAlbedo = true,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        };
        _instance = new MeshInstance3D
        {
            Name = "WeaponTrail", TopLevel = true, Mesh = _mesh, MaterialOverride = material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            // Rebuilt every frame around the body: never culled by stale bounds.
            ExtraCullMargin = 16384f,
        };
        parent.AddChild(_instance);
    }

    public void SetVisible(bool visible) => _instance.Visible = visible;

    /// <summary>
    /// Ages the trail by <paramref name="dt"/> s and, while <paramref name="sweeping"/>, adds the
    /// blade's span from <paramref name="inner"/> to <paramref name="outer"/> (scene space), then
    /// redraws it about <paramref name="feet"/>.
    /// </summary>
    public void Update(Vector3 feet, Vector3 inner, Vector3 outer, bool sweeping, float dt)
    {
        int kept = 0;
        for (int i = 0; i < _count; i++)
        {
            var s = _samples[i];
            s.age += dt;
            if (s.age < Seconds)
                _samples[kept++] = s;
        }
        _count = kept;
        if (sweeping)
        {
            if (_count == MaxSamples)
                Array.Copy(_samples, 1, _samples, 0, --_count);
            _samples[_count++] = (inner - feet, outer - feet, 0f);
        }

        _mesh.ClearSurfaces();
        _instance.GlobalTransform = new Transform3D(Basis.Identity, feet);
        if (_count < 2)
            return;
        _mesh.SurfaceBegin(Mesh.PrimitiveType.TriangleStrip);
        for (int i = 0; i < _count; i++)
        {
            var (a, b, age) = _samples[i];
            float strength = 1f - age / Seconds;
            // Brightest and widest at the head; the inner edge clear, so it reads as a swish.
            Color color = TailColor.Lerp(HeadColor, strength);
            _mesh.SurfaceSetColor(color with { A = 0f });
            _mesh.SurfaceAddVertex(b.Lerp(a, strength));
            _mesh.SurfaceSetColor(color with { A = 0.8f * strength * strength });
            _mesh.SurfaceAddVertex(b);
        }
        _mesh.SurfaceEnd();
    }

    public void Dispose()
    {
        if (GodotObject.IsInstanceValid(_instance))
            _instance.QueueFree();
    }
}
