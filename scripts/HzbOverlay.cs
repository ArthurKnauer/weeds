using Godot;

namespace Meadow;

/// <summary>
/// The HZB view (Shift+H, needs `--hzb-probe`): one level of
/// <see cref="HzbEffect"/>'s depth pyramid in the bottom-left corner, light
/// near to dark far, the sky blue. Shift+H steps through
/// <see cref="Levels"/>, then off. With H (frozen culling) the pyramid
/// freezes too, so this shows what the frozen culling tests against.
/// </summary>
public partial class HzbOverlay : CanvasLayer
{
    /// <summary>The levels Shift+H steps through (0: half the render size, each next half again).</summary>
    public static readonly int[] Levels = { 0, 2, 4, 6 };

    private readonly HzbEffect _effect;

    /// <summary>The effect whose pyramid this shows.</summary>
    public HzbEffect Effect => _effect;
    private readonly Texture2Drd _texture = new();
    private readonly Label _label;
    private int _step = -1;

    public HzbOverlay(HzbEffect effect)
    {
        _effect = effect;
        Layer = 50;
        var image = new TextureRect
        {
            Texture = _texture,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            AnchorTop = 1f, AnchorBottom = 1f,
            OffsetLeft = 10f, OffsetRight = 10f + HzbEffect.ViewSize.X,
            OffsetTop = -60f - HzbEffect.ViewSize.Y, OffsetBottom = -60f,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        AddChild(image);
        _label = new Label { Position = new Vector2(6f, 4f) };
        _label.AddThemeColorOverride("font_outline_color", Colors.Black);
        _label.AddThemeConstantOverride("outline_size", 4);
        image.AddChild(_label);
        Visible = false;
    }

    /// <summary>Shows the next level, or hides after the last; returns what it shows, for a toast.</summary>
    public string Step()
    {
        _step = _step + 1 < Levels.Length ? _step + 1 : -1;
        Show(_step);
        return _step < 0 ? "HZB view: off" : $"HZB view: pyramid level {Levels[_step]}";
    }

    /// <summary>Shows the level at this index of <see cref="Levels"/>, or hides for -1.</summary>
    public void Show(int step)
    {
        _step = step;
        Visible = step >= 0;
        _effect.ViewLevel = step >= 0 ? Levels[step] : -1;
    }

    public override void _Process(double delta)
    {
        if (!Visible)
            return;
        // The view texture is made on the render thread: wrap it once it exists.
        Rid rid = _effect.ViewTexture;
        if (rid.IsValid && _texture.TextureRdRid != rid)
            _texture.TextureRdRid = rid;
        _label.Text = $"HZB level {Levels[_step]}{(_effect.Frozen ? " (frozen)" : "")}  ·  light near, dark far, blue sky";
    }

    public override void _ExitTree() => _effect.ViewLevel = -1;
}
