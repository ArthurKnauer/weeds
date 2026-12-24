using System;
using System.Collections.Generic;
using System.IO;
using Godot;

namespace Meadow;

/// <summary>
/// `-- --cloud-prototype=PATH`: one cumulus from a volume of signed distances (tools/build_cumulus.py, whose HEADER this reads) in
/// place of the noise clouds, standing over the world's origin. A look test (docs/clouds-realism-todo.md, 2.3): short steps and many
/// sun samples, whatever they cost.
/// </summary>
public sealed class CloudPrototype
{
    /// <summary>Height of the volume's floor above the ground plane; the cloud's base is 60 m higher.</summary>
    private const float Floor = 1000f;
    /// <summary>The band the shader decodes with (PROTOTYPE_BAND in SunshineClouds3Raymarch.glsl).</summary>
    private const float Band = 24f;

    public required ImageTexture3D Texture { get; init; }
    public required float Voxel { get; init; }

    /// <summary>The volume, or null (with an error) when the file is missing or no such volume.</summary>
    public static CloudPrototype? Load(string path)
    {
        try
        {
            using var reader = new BinaryReader(File.OpenRead(path));
            if (!reader.ReadBytes(4).AsSpan().SequenceEqual("CUM1"u8))
                throw new InvalidDataException("no volume of tools/build_cumulus.py");
            int width = reader.ReadInt32(), height = reader.ReadInt32(), depth = reader.ReadInt32();
            float voxel = reader.ReadSingle(), band = reader.ReadSingle();
            if (band != Band)
                throw new InvalidDataException($"its band is {band} m, the shader's {Band} m");
            // One buffer, and the slices freed here: left to the garbage collector, half a gigabyte of them made it run while the game
            // quit, and Godot then reported other resources as leaked.
            var slices = new Godot.Collections.Array<Image>();
            byte[] slice = new byte[width * height];
            for (int z = 0; z < depth; z++)
            {
                reader.BaseStream.ReadExactly(slice);
                slices.Add(Image.CreateFromData(width, height, false, Image.Format.R8, slice));
            }
            var texture = new ImageTexture3D();
            Error created = texture.Create(Image.Format.R8, width, height, depth, false, slices);
            foreach (Image image in slices)
                image.Dispose();
            ((Godot.Collections.Array)slices).Dispose();
            if (created != Error.Ok)
                throw new InvalidDataException("the GPU takes no texture of this size");
            GD.Print($"CloudPrototype: {width} x {height} x {depth} voxels of {voxel} m, {(long)width * height * depth >> 20} MB");
            return new CloudPrototype { Texture = texture, Voxel = voxel };
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            GD.PushError($"--cloud-prototype={path}: {e.Message}");
            return null;
        }
    }

    /// <summary>The volume's low corner in the scene, for this floating origin.</summary>
    public Vector3 Corner(Vector2I origin) =>
        new(-0.5f * Texture.GetWidth() * Voxel - origin.X, 0f, -0.5f * Texture.GetDepth() * Voxel - origin.Y);

    /// <summary>The clouds' settings for the look test, by key (<see cref="VolumetricClouds3.Set"/>).</summary>
    public IEnumerable<(string Key, Variant Value)> Settings()
    {
        yield return ("layer.cloud_floor", Floor);
        yield return ("layer.cloud_ceiling", Floor + Texture.GetHeight() * Voxel);
        yield return ("layer.density", 0.05f);
        yield return ("meadow.drift_base", 0f);
        yield return ("meadow.morph_base", 0f);
        yield return ("cloud_step_size", 2f);
        yield return ("near_step_size", 5f);
        yield return ("far_step_size_offset", 0f);
        yield return ("step_footprints", 0f);
        yield return ("max_steps", 8000);
        yield return ("interlace", 1);
        yield return ("light.shadow_samples", 24);
        yield return ("light_step_growth", 1.2f);
    }
}
