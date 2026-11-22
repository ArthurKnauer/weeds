using Godot;

namespace TuningKit.Demo;

/// <summary>
/// The tuning panel's demo (F7 opens it): a spinning ball whose mesh, material,
/// light, fog and spin are tuned through tuning_demo.json. Shows the path forms:
/// node properties ("Sun:light_energy"), properties of resources a node holds
/// ("Ball:mesh:radius"), shader uniforms ("Ball:material_override:shader_parameter/…"),
/// a property of this script (".:SpinDegreesPerSecond") and a value bound in code ("time:scale").
/// </summary>
public partial class TuningDemo : Node3D
{
    [Export(PropertyHint.Range, "0,360,1")] public float SpinDegreesPerSecond { get; set; } = 30f;

    public override void _EnterTree()
    {
        // Configure the panel before it is ready (children are ready before their parent,
        // but enter the tree after it).
        var panel = GetNode<TuningPanel>("UI/TuningPanel");
        panel.AddScheme("time", key => key == "scale"
            ? new TuningBinding(() => Engine.TimeScale, v => Engine.TimeScale = v.AsDouble())
            {
                Default = () => 1.0,
                Type = Variant.Type.Float,
                Hint = PropertyHint.Range,
                HintString = "0,4,0.05",
                CopyHeading = "; project.godot [application]",
                CopyKey = "time_scale",
            }
            : null);
    }

    public override void _Process(double delta) =>
        GetNode<Node3D>("Ball").RotateY(Mathf.DegToRad(SpinDegreesPerSecond) * (float)delta);
}
