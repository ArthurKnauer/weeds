using System;
using Godot;

namespace Meadow;

/// <summary>
/// The placeholder mob: a capsule <see cref="Height"/> tall and
/// <see cref="Radius"/> wide in radius, with two eyes on the front at
/// <see cref="EyeHeight"/> (white sclera, dark pupils looking straight ahead,
/// so a glance shows the heading). The origin sits at the feet and the front
/// is +Z, the mob's walking direction (heading h is <c>new Basis(Vector3.Up, h)</c>
/// applied to +Z, see <see cref="MobBrain.Forward"/>). One surface with vertex
/// colours, so all the mobs are one MultiMesh draw.
/// <see cref="Build"/> is the plain geometry (testable without resources);
/// <see cref="CreateMesh"/> and <see cref="Material"/> make the Godot resources.
/// </summary>
public static class MobMesh
{
    /// <summary>Top of the head above the feet (m).</summary>
    public const float Height = 1.6f;

    /// <summary>Radius of the body (m): the collision radius. The eyes stand out up to <see cref="FrontReach"/> on the front only.</summary>
    public const float Radius = 0.35f;

    /// <summary>Height of the eye centres above the feet (m), 80 % of <see cref="Height"/>.</summary>
    public const float EyeHeight = 0.8f * Height;

    /// <summary>Radius of an eyeball (m): ~3 px across at 30 m in a 1600 × 900 frame.</summary>
    public const float EyeRadius = 0.08f;

    /// <summary>Distance of each eye centre from the body's centre line (m).</summary>
    public const float EyeSpacing = 0.13f;

    /// <summary>Angular radius of the pupil on the eyeball (degrees).</summary>
    public const float PupilDegrees = 34f;

    /// <summary>How deep an eyeball sinks into the body, as a fraction of <see cref="EyeRadius"/>.</summary>
    private const float EyeSink = 0.3f;

    /// <summary>Segments around the body and around each eye.</summary>
    private const int BodySegments = 16, EyeSegments = 8;

    /// <summary>Rings per hemisphere of the body, from pole to equator.</summary>
    private const int CapRings = 4;

    public static readonly Color BodyColor = new(0.62f, 0.3f, 0.2f);
    public static readonly Color FeetColor = new(0.36f, 0.18f, 0.12f);
    public static readonly Color ScleraColor = new(0.95f, 0.94f, 0.9f);
    public static readonly Color PupilColor = new(0.04f, 0.035f, 0.03f);

    /// <summary>Triangles of <see cref="Build"/>: body, two scleras, two pupils.</summary>
    public const int TriangleCount =
        2 * BodySegments + (2 * CapRings - 1) * 2 * BodySegments
        + 2 * (EyeSegments + 3 * 2 * EyeSegments + 2 * EyeSegments + EyeSegments);

    /// <summary>The plain mesh data: vertices with unit normals and colours, triangles wound clockwise seen from outside (Godot's front faces).</summary>
    public readonly record struct Geometry(Vector3[] Positions, Vector3[] Normals, Color[] Colors, int[] Indices);

    /// <summary>The front of the mob reaches this far along +Z (m): the tip of the eyes.</summary>
    public static float FrontReach => EyeCentre(1f).Z + EyeRadius;

    /// <summary>Where the eye on side <paramref name="side"/> (+1 = +X, the mob's left; −1 = −X) sits: on the front surface at <see cref="EyeHeight"/>, sunk in by <see cref="EyeSink"/>.</summary>
    public static Vector3 EyeCentre(float side)
    {
        float x = side * EyeSpacing, y = EyeHeight;
        // The closest point of the capsule's centre segment, then the front surface over (x, y).
        var axis = new Vector3(0f, Mathf.Clamp(y, Radius, Height - Radius), 0f);
        float dy = y - axis.Y;
        var surface = new Vector3(x, y, Mathf.Sqrt(Radius * Radius - x * x - dy * dy));
        // Sunk horizontally, so the centre stays at EyeHeight.
        Vector3 inward = new Vector3(surface.X, 0f, surface.Z).Normalized();
        return surface - inward * (EyeSink * EyeRadius);
    }

    public static Geometry Build()
    {
        var b = new Builder(TriangleCount);

        // Body: lower hemisphere, the cylinder between, upper hemisphere; darker towards the feet.
        Span<Ring> body = stackalloc Ring[2 * (CapRings + 1)];
        for (int k = 0; k <= CapRings; k++)
        {
            float t = -Mathf.Pi / 2f + k * (Mathf.Pi / 2f) / CapRings; // −90° … 0°
            float s = Mathf.Sin(t), c = Mathf.Cos(t);
            body[k] = new Ring(Radius + Radius * s, Radius * c, s, c);
            body[2 * CapRings + 1 - k] = new Ring(Height - Radius - Radius * s, Radius * c, -s, c);
        }
        int bodyStart = b.VertexCount;
        b.Lathe(Vector3.Zero, Vector3.Up, Vector3.Right, body, BodySegments);
        for (int v = bodyStart; v < b.VertexCount; v++)
            b.Colors[v] = FeetColor.Lerp(BodyColor, Mathf.SmoothStep(0f, 0.35f, b.Positions[v].Y / Height));

        // Eyes: spheres about +Z, so the pupil caps look straight ahead. The sclera runs
        // from the back pole to the pupil's edge, the pupil from there to the front pole,
        // on vertices of their own so the edge stays sharp.
        float pupil = Mathf.DegToRad(PupilDegrees);
        Span<Ring> sclera = stackalloc Ring[5];
        Span<Ring> iris = stackalloc Ring[3];
        float[] scleraAngles = [Mathf.Pi, Mathf.Pi * 0.75f, Mathf.Pi * 0.5f, Mathf.Pi * 0.3f, pupil];
        float[] pupilAngles = [pupil, pupil * 0.5f, 0f];
        for (int k = 0; k < sclera.Length; k++)
            sclera[k] = Ring.OnSphere(EyeRadius, scleraAngles[k]);
        for (int k = 0; k < iris.Length; k++)
            iris[k] = Ring.OnSphere(EyeRadius, pupilAngles[k]);
        for (int eye = 0; eye < 2; eye++)
        {
            Vector3 centre = EyeCentre(eye == 0 ? -1f : 1f);
            int start = b.VertexCount;
            b.Lathe(centre, Vector3.Back, Vector3.Right, sclera, EyeSegments);
            b.Fill(start, ScleraColor);
            start = b.VertexCount;
            b.Lathe(centre, Vector3.Back, Vector3.Right, iris, EyeSegments);
            b.Fill(start, PupilColor);
        }
        return b.Finish();
    }

    /// <summary>The mesh as one surface; its AABB is the vertices' bounds.</summary>
    public static ArrayMesh CreateMesh() => CreateMesh(Build());

    public static ArrayMesh CreateMesh(Geometry g)
    {
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = g.Positions;
        arrays[(int)Mesh.ArrayType.Normal] = g.Normals;
        arrays[(int)Mesh.ArrayType.Color] = g.Colors;
        arrays[(int)Mesh.ArrayType.Index] = g.Indices;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    /// <summary>
    /// Matte, coloured by the vertices (authored as sRGB). Shadows come from the
    /// instance's <c>CastShadow</c>, which is on by default.
    /// </summary>
    public static StandardMaterial3D Material() => new()
    {
        VertexColorUseAsAlbedo = true,
        VertexColorIsSrgb = true,
        Roughness = 0.75f,
    };

    /// <summary>One profile point of a lathe: how far along the axis, how far out, and the normal's along/out parts.</summary>
    private readonly record struct Ring(float Along, float Out, float NormalAlong, float NormalOut)
    {
        /// <summary>A point on a sphere of radius r, <paramref name="angle"/> from the pole at +axis.</summary>
        public static Ring OnSphere(float r, float angle) =>
            new(r * Mathf.Cos(angle), r * Mathf.Sin(angle), Mathf.Cos(angle), Mathf.Sin(angle));
    }

    private sealed class Builder(int triangles)
    {
        // Vertices: at most three per triangle; trimmed in Finish.
        public readonly Vector3[] Positions = new Vector3[triangles * 3];
        public readonly Color[] Colors = new Color[triangles * 3];
        private readonly Vector3[] _normals = new Vector3[triangles * 3];
        private readonly int[] _indices = new int[triangles * 3];
        private int _indexCount;

        public int VertexCount { get; private set; }

        public void Fill(int start, Color color) => Array.Fill(Colors, color, start, VertexCount - start);

        /// <summary>
        /// Revolves <paramref name="profile"/> (in increasing <see cref="Ring.Along"/>) about
        /// <paramref name="axis"/> through <paramref name="origin"/>. A ring with Out = 0 is a
        /// pole: one vertex and a fan; otherwise the ring is open there.
        /// </summary>
        public void Lathe(Vector3 origin, Vector3 axis, Vector3 reference, ReadOnlySpan<Ring> profile, int segments)
        {
            // u × axis = w, so (u, w, axis) turns the way that winds the quads below clockwise from outside.
            Vector3 u = reference, w = u.Cross(axis);
            Span<int> first = stackalloc int[profile.Length];
            for (int k = 0; k < profile.Length; k++)
            {
                Ring ring = profile[k];
                first[k] = VertexCount;
                int count = ring.Out <= 1e-6f ? 1 : segments;
                for (int j = 0; j < count; j++)
                {
                    float a = j * Mathf.Tau / segments;
                    Vector3 radial = u * Mathf.Cos(a) + w * Mathf.Sin(a);
                    Positions[VertexCount] = origin + axis * ring.Along + radial * ring.Out;
                    _normals[VertexCount] = (axis * ring.NormalAlong + radial * ring.NormalOut).Normalized();
                    VertexCount++;
                }
            }
            for (int k = 0; k + 1 < profile.Length; k++)
            {
                bool lowPole = profile[k].Out <= 1e-6f, highPole = profile[k + 1].Out <= 1e-6f;
                for (int j = 0; j < segments; j++)
                {
                    int jn = (j + 1) % segments;
                    int p00 = first[k] + (lowPole ? 0 : j), p01 = first[k] + (lowPole ? 0 : jn);
                    int p10 = first[k + 1] + (highPole ? 0 : j), p11 = first[k + 1] + (highPole ? 0 : jn);
                    if (!lowPole)
                        Triangle(p00, p01, p10);
                    if (!highPole)
                        Triangle(p01, p11, p10);
                }
            }
        }

        private void Triangle(int a, int b, int c)
        {
            _indices[_indexCount++] = a;
            _indices[_indexCount++] = b;
            _indices[_indexCount++] = c;
        }

        public Geometry Finish()
        {
            if (_indexCount != _indices.Length)
                throw new InvalidOperationException($"MobMesh built {_indexCount / 3} triangles, TriangleCount says {_indices.Length / 3}");
            return new Geometry(Positions[..VertexCount], _normals[..VertexCount], Colors[..VertexCount], _indices);
        }
    }
}
