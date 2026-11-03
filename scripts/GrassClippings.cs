using System;
using Godot;

namespace Meadow;

/// <summary>
/// The cut grass flying off the scythe: thin blade pieces thrown up and away, tumbling, falling
/// under gravity with some drag, lying on the ground a while, then sinking away. Simulated here
/// (a few hundred at most), drawn as one MultiMesh of a thin strip, vertex-coloured, unlit by
/// shadows of their own. Seeded, so runs repeat. <see cref="GrassCutting"/> owns and feeds it.
/// </summary>
public sealed class GrassClippings : IDisposable
{
    private const float Gravity = 9.8f, Drag = 1.6f, LieSeconds = 2.5f, SinkSeconds = 0.8f;
    private const float Width = 0.012f;

    private readonly int _capacity;
    private readonly Vector3[] _position, _velocity, _spinAxis;
    private readonly float[] _spin, _angle, _length, _age, _landedAt;
    private readonly Color[] _color;
    private readonly IGround? _ground;
    private readonly MultiMeshInstance3D _instance;
    private readonly MultiMesh _multiMesh;
    private int _count;
    private uint _rng = 0x5eed1234u;

    public GrassClippings(Node parent, IGround? ground, int capacity)
    {
        _capacity = Math.Max(1, capacity);
        _position = new Vector3[_capacity];
        _velocity = new Vector3[_capacity];
        _spinAxis = new Vector3[_capacity];
        _spin = new float[_capacity];
        _angle = new float[_capacity];
        _length = new float[_capacity];
        _age = new float[_capacity];
        _landedAt = new float[_capacity];
        _color = new Color[_capacity];
        _ground = ground;
        _multiMesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true,
            Mesh = StripMesh(), InstanceCount = _capacity, VisibleInstanceCount = 0,
        };
        _instance = new MultiMeshInstance3D
        {
            Name = "GrassClippings", TopLevel = true, Multimesh = _multiMesh,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = new StandardMaterial3D
            {
                VertexColorUseAsAlbedo = true, CullMode = BaseMaterial3D.CullModeEnum.Disabled, Roughness = 0.8f,
            },
            // Rebuilt every frame around the player: never culled by stale bounds.
            ExtraCullMargin = 16384f,
        };
        parent.AddChild(_instance);
        WorldOrigin.Shifted += OnShifted;
    }

    /// <summary>A unit strip along +Y (centred), <see cref="Width"/> wide: scaled to each piece's length.</summary>
    private static ArrayMesh StripMesh()
    {
        var mesh = new ArrayMesh();
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        float w = Width / 2f;
        arrays[(int)Mesh.ArrayType.Vertex] = new Vector3[] { new(-w, -0.5f, 0f), new(w, -0.5f, 0f), new(w, 0.5f, 0f), new(-w, 0.5f, 0f) };
        arrays[(int)Mesh.ArrayType.Normal] = new Vector3[] { Vector3.Back, Vector3.Back, Vector3.Back, Vector3.Back };
        arrays[(int)Mesh.ArrayType.Index] = new int[] { 0, 1, 2, 0, 2, 3 };
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    private void OnShifted(Vector3 delta)
    {
        for (int i = 0; i < _count; i++)
            _position[i] -= delta;
    }

    /// <summary>A random in [0, 1).</summary>
    public float Random01() => MobRandom.Next01(ref _rng);

    /// <summary>Throws a piece from <paramref name="position"/> (scene space) at <paramref name="velocity"/>;
    /// none while all <see cref="_capacity"/> are in use.</summary>
    public void Emit(Vector3 position, Vector3 velocity, float length, Color color)
    {
        if (_count == _capacity)
            return;
        int i = _count++;
        _position[i] = position;
        _velocity[i] = velocity;
        _spinAxis[i] = new Vector3(Random01() - 0.5f, Random01() - 0.5f, Random01() - 0.5f).Normalized();
        _spin[i] = Mathf.Lerp(6f, 18f, Random01());
        _angle[i] = Random01() * Mathf.Tau;
        _length[i] = length;
        _age[i] = 0f;
        _landedAt[i] = -1f;
        _color[i] = color;
    }

    public void Step(float dt)
    {
        int alive = 0;
        for (int i = 0; i < _count; i++)
        {
            _age[i] += dt;
            bool landed = _landedAt[i] >= 0f;
            if (landed && _age[i] - _landedAt[i] > LieSeconds + SinkSeconds)
                continue; // gone
            if (!landed)
            {
                _velocity[i].Y -= Gravity * dt;
                _velocity[i] *= MathF.Exp(-Drag * dt);
                _position[i] += _velocity[i] * dt;
                _angle[i] += _spin[i] * dt;
                if (_ground != null && _ground.TryGetHeight(_position[i] + Vector3.Up, out float ground) && _position[i].Y <= ground + 0.01f)
                {
                    _position[i].Y = ground + 0.01f;
                    _landedAt[i] = _age[i];
                    // Lying down: turned flat about its own axis.
                    _spinAxis[i] = Vector3.Right;
                    _angle[i] = Mathf.Pi / 2f;
                }
            }
            Copy(i, alive++);
        }
        _count = alive;

        _multiMesh.VisibleInstanceCount = _count;
        for (int i = 0; i < _count; i++)
        {
            float sink = _landedAt[i] >= 0f ? Math.Clamp((_age[i] - _landedAt[i] - LieSeconds) / SinkSeconds, 0f, 1f) : 0f;
            var basis = new Basis(_spinAxis[i], _angle[i]) * Basis.FromScale(new Vector3(1f, _length[i] * (1f - sink), 1f));
            _multiMesh.SetInstanceTransform(i, new Transform3D(basis, _position[i] - Vector3.Up * (0.03f * sink)));
            _multiMesh.SetInstanceColor(i, _color[i]);
        }
    }

    private void Copy(int from, int to)
    {
        if (from == to)
            return;
        _position[to] = _position[from];
        _velocity[to] = _velocity[from];
        _spinAxis[to] = _spinAxis[from];
        _spin[to] = _spin[from];
        _angle[to] = _angle[from];
        _length[to] = _length[from];
        _age[to] = _age[from];
        _landedAt[to] = _landedAt[from];
        _color[to] = _color[from];
    }

    public void Dispose()
    {
        WorldOrigin.Shifted -= OnShifted;
        if (GodotObject.IsInstanceValid(_instance))
            _instance.QueueFree();
    }
}
