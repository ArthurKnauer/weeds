namespace Meadow;

/// <summary>
/// <c>ProcessPriority</c> values, so the per-frame update order does not
/// depend on where nodes sit in the scene tree (lower runs first):
/// <list type="number">
/// <item><see cref="Player"/>: <c>PlayerController</c> moves the player and camera.</item>
/// <item><see cref="FloatingOrigin"/>: may shift the world; the shift moves the
/// player too, so everything after it sees this frame's post-shift position.</item>
/// <item><see cref="Wind"/>: <c>WindController</c> advances the gusts that
/// <c>WindAudio</c> samples.</item>
/// <item><see cref="CanopySim"/>: <c>CanopySim</c> steps the canopy near the
/// player with this frame's wind and player position.</item>
/// <item><see cref="Pumpkins"/>: <c>Pumpkins</c> sends the skeletons to kick them, before the
/// mobs' step (at the default 0) plays the kicks.</item>
/// <item>Everything else at the default 0, in tree order: followers of the
/// player or camera (terrain, world data, grass, flowers, clouds, wind audio,
/// distance markers, shading rate) and the HUD.</item>
/// <item><see cref="Plants"/>: <c>GrassField</c> streams its chunks and hands the
/// GPU-driven field this frame's camera and every shader value set before it.</item>
/// <item><see cref="Last"/>: <c>MotionBlur</c> records the final camera.</item>
/// </list>
/// </summary>
public static class ProcessOrder
{
    public const int Player = -300;
    public const int FloatingOrigin = -200;
    public const int Wind = -100;
    public const int CanopySim = -50;
    public const int Pumpkins = -10;
    public const int Plants = 900;
    public const int Last = 1000;
}
