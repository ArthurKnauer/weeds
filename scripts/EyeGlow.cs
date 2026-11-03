using System;
using System.Collections.Generic;
using Godot;

namespace Meadow;

/// <summary>
/// Death's glowing eyes as a horizontal streak each (shaders/eye_flare.gdshader): the engine's
/// glow spreads evenly, this one sideways. The eyes are found in the mesh, not placed by hand:
/// the vertices where the material's emission map glows (death_emissive.png), split left and
/// right, each eye at their glow-weighted middle, carried by the bone that weighs most on them;
/// the streak takes the glow's colour. <see cref="PlayerAvatar"/> owns it and moves it each frame.
/// </summary>
public sealed class EyeGlow : IDisposable
{
    public const string ShaderPath = "res://shaders/eye_flare.gdshader";
    /// <summary>A vertex glows from this emission (the map's luminance, 0 … 1).</summary>
    private const float GlowFrom = 0.2f;

    private readonly (Vector3 position, int bone, MeshInstance3D flare)[] _eyes;

    public EyeGlow(Node parent, MeshInstance3D body)
    {
        var material = new ShaderMaterial { Shader = GD.Load<Shader>(ShaderPath) };
        var eyes = new List<(Vector3, int, MeshInstance3D)>();
        if (Find(body) is var (vertices, uvs, bones, weights, emission) && vertices.Length > 0)
        {
            int per = bones.Length / vertices.Length;
            Vector3 colour = Vector3.Zero;
            float colourWeight = 0f;
            foreach (float side in new[] { -1f, 1f })
            {
                Vector3 sum = Vector3.Zero;
                float total = 0f;
                var boneWeight = new Dictionary<int, float>();
                for (int v = 0; v < vertices.Length; v++)
                {
                    if (MathF.Sign(vertices[v].X) != side)
                        continue;
                    Color c = Sample(emission, uvs[v]);
                    float glow = c.Luminance;
                    if (glow < GlowFrom)
                        continue;
                    sum += vertices[v] * glow;
                    total += glow;
                    colour += new Vector3(c.R, c.G, c.B) * glow;
                    colourWeight += glow;
                    for (int k = 0; k < per; k++)
                        boneWeight[bones[v * per + k]] = boneWeight.GetValueOrDefault(bones[v * per + k]) + weights[v * per + k] * glow;
                }
                if (total <= 0f)
                    continue;
                int bone = -1;
                float most = -1f;
                foreach (var (b, w) in boneWeight)
                    if (w > most)
                        (bone, most) = (b, w);
                var flare = new MeshInstance3D
                {
                    Name = side < 0f ? "EyeGlowRight" : "EyeGlowLeft", TopLevel = true,
                    Mesh = new QuadMesh { Size = Vector2.One }, MaterialOverride = material,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                    ExtraCullMargin = 2f, // the streak reaches past the quad's bounds
                };
                parent.AddChild(flare);
                eyes.Add((sum / total, bone, flare));
            }
            if (colourWeight > 0f)
            {
                Vector3 c = colour / colourWeight;
                // The streak's colour at full brightness: the glow's hue, its brightest channel 1.
                material.SetShaderParameter("color", new Color(c.X, c.Y, c.Z) / MathF.Max(1e-3f, MathF.Max(c.X, MathF.Max(c.Y, c.Z))));
            }
        }
        if (eyes.Count == 0)
            GD.PushWarning("EyeGlow: no glowing vertices (no emission map on the body?): the eyes get no streak.");
        _eyes = eyes.ToArray();
    }

    /// <summary>Places the streaks on the eyes: the skeleton's global transform, and each bone's move
    /// from its rest (model space; a rest-pose vertex v is posed at moved[bone] * v).</summary>
    public void Update(Transform3D skeleton, ReadOnlySpan<Transform3D> moved)
    {
        foreach (var (position, bone, flare) in _eyes)
            flare.GlobalTransform = new Transform3D(Basis.Identity, skeleton * (moved[bone] * position));
    }

    private static Color Sample(Image image, Vector2 uv)
    {
        int x = Math.Clamp((int)(uv.X * image.GetWidth()), 0, image.GetWidth() - 1);
        int y = Math.Clamp((int)(uv.Y * image.GetHeight()), 0, image.GetHeight() - 1);
        return image.GetPixel(x, y);
    }

    /// <summary>The body's first surface (rest pose, model space) and its emission map, if it has one.</summary>
    private static (Vector3[], Vector2[], int[], float[], Image)? Find(MeshInstance3D body)
    {
        if (body.Mesh is not { } mesh || mesh.GetSurfaceCount() == 0)
            return null;
        if ((body.GetActiveMaterial(0) as BaseMaterial3D)?.EmissionTexture?.GetImage() is not { } image)
            return null;
        if (image.IsCompressed())
            image.Decompress();
        var arrays = mesh.SurfaceGetArrays(0);
        return (arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array(), arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array(),
            arrays[(int)Mesh.ArrayType.Bones].AsInt32Array(), arrays[(int)Mesh.ArrayType.Weights].AsFloat32Array(), image);
    }

    public void Dispose()
    {
        foreach (var (_, _, flare) in _eyes)
            if (GodotObject.IsInstanceValid(flare))
                flare.QueueFree();
    }
}
