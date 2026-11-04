using Godot;

namespace Meadow;

/// <summary>
/// The playing field's markings (shaders/pitch.gdshaderinc): once the goals place the field
/// (<see cref="Goals.Field"/>), its frame and size go to the grass's material (the compute pass whitens the
/// blades on the lines) and the terrain's (the ground under them), with the lines <see cref="LineWidth"/> wide.
/// </summary>
public partial class PitchMarkings : Node
{
    [Export] public Goals Goals { get; set; } = null!;
    [Export] public GrassField Grass { get; set; } = null!;
    [Export] public Terrain Terrain { get; set; } = null!;
    /// <summary>How wide the white lines are (m).</summary>
    [Export(PropertyHint.Range, "0,2,0.05")] public float LineWidth { get; set; } = 0.5f;

    private const string FrameParam = "pitch_frame", SizeParam = "pitch_size";

    /// <summary>The grass and terrain uniforms this node sets (the tuning panel leaves them out).</summary>
    public static readonly string[] DrivenShaderParameters = [FrameParam, SizeParam];

    public override void _Ready()
    {
        if (!NodeRefs.Validate(this))
            return;
        if (Goals.Field is PlayingField field)
            Mark(field);
        else
            Goals.FieldPlaced += Mark;
    }

    public override void _ExitTree()
    {
        if (GodotObject.IsInstanceValid(Goals))
            Goals.FieldPlaced -= Mark;
    }

    private void Mark(PlayingField field)
    {
        var frame = new Vector4(field.Centre.X, field.Centre.Y, field.Along.X, field.Along.Y);
        var size = new Vector3(0.5f * field.Length, 0.5f * field.Width, LineWidth);
        foreach (ShaderMaterial? material in new[] { Grass.GrassMaterial, Terrain.TerrainMaterial })
        {
            material?.SetShaderParameter(FrameParam, frame);
            material?.SetShaderParameter(SizeParam, size);
        }
    }
}
