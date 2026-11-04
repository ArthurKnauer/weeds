using System;
using Godot;

namespace Meadow;

/// <summary>What a pumpkin is doing, for the kick planner (<see cref="PumpkinKicks.Plan"/>).</summary>
public enum PumpkinState : byte
{
    /// <summary>Thrown (kicked or hit) and not down yet: nobody goes for it.</summary>
    Flying,
    /// <summary>Bouncing or rolling, down at least once since its last throw: the nearest skeleton intercepts it.</summary>
    Loose,
    /// <summary>Lying still: a skeleton near it kicks it when the player is in range.</summary>
    Resting,
}

/// <summary>
/// A pumpkin as the kick planner sees it: its id (<see cref="Pumpkins"/>), where it is and how fast it
/// moves (scene XZ, m and m/s), what it does, who hit it last: a mob's <see cref="MobStore.Id"/>,
/// <see cref="PumpkinKicks.PlayerHitter"/> or <see cref="PumpkinKicks.NoHitter"/>, and whether a loose one
/// picks its chaser again now (<see cref="Pumpkins"/> says so once every <see cref="PumpkinKicks.RepickSeconds"/>).
/// </summary>
public readonly record struct KickablePumpkin(int Id, Vector2 Position, PumpkinState State, Vector2 Velocity = default,
    int LastHitter = PumpkinKicks.NoHitter, bool Repick = false)
{
    public bool Resting => State == PumpkinState.Resting;
}

/// <summary>
/// Which skeleton kicks which pumpkin (<see cref="Plan"/>), and the arcs the pumpkins fly
/// (<see cref="Launch"/>). Plain static functions over the <see cref="MobStore"/>, no
/// allocation; <see cref="Pumpkins"/> runs them before the mobs' step, the brain plays the
/// kick (<see cref="MobAction.Kick"/>).
/// </summary>
public static class PumpkinKicks
{
    /// <summary>A pumpkin's <see cref="KickablePumpkin.LastHitter"/>: nobody has hit it yet, or the player did.</summary>
    public const int NoHitter = -1, PlayerHitter = -2;

    /// <summary>The pumpkin mesh (0.3 m across as exported) is drawn this many times larger.</summary>
    public const float MeshScale = 4f;

    /// <summary>The pumpkin's radius (m): its sphere collider is 1.2 m across, the mesh's 0.3 m scaled by <see cref="MeshScale"/>.</summary>
    public const float Radius = 0.15f * MeshScale;

    /// <summary>
    /// Once per frame, before <see cref="MobBrain.Decide(MobStore, MobKindSettings[], in MobSenses, float)"/>:
    /// keeps each kicking mob's <see cref="MobStore.KickSpot"/> where its pumpkin will be when the foot
    /// meets it (<see cref="Lead"/>: a loose one rolls on meanwhile, slowing by
    /// <paramref name="rollDeceleration"/> m/s²), and ends its kick (<see cref="MobBrain.EndKick"/>) when
    /// the pumpkin is gone, another mob has it, or it was thrown before the kick began. Then:
    /// <list type="bullet">
    /// <item>each loose pumpkin (<see cref="PumpkinState.Loose"/>, bouncing or rolling) that someone hit
    /// (<see cref="KickablePumpkin.LastHitter"/>) draws the mob of a kicking kind nearest it, within its
    /// kind's <see cref="MobKindSettings.KickChaseReach"/>, wherever the player is, but never the one that
    /// hit it last: it intercepts it, whatever it did (copying, wandering, going for a resting pumpkin),
    /// unless it can't (<see cref="Overridable"/>) or chases another loose one. Nobody chasing it, it
    /// draws one at once; else once a second (<see cref="KickablePumpkin.Repick"/>) the nearest takes
    /// the chase over. One nobody hit draws nobody;</item>
    /// <item>each resting one, with the player (<paramref name="player"/>, scene XZ)
    /// <see cref="MobKindSettings.KickPlayerMinMeters"/> … <see cref="MobKindSettings.KickPlayerMaxMeters"/>
    /// from a mob of a kicking kind (<see cref="MobKindSettings.KickReach"/> above 0) within its reach of
    /// the pumpkin, draws the free one closest to it.</item>
    /// </list>
    /// The mob drawn starts a kick (<see cref="MobBrain.BeginKick"/>). Free: not kicking, stunned,
    /// squashed, hopping or in the air. A flying pumpkin draws nobody. <paramref name="chasers"/> is
    /// scratch, at least as long as <paramref name="pumpkins"/>. Returns how many kicks it started.
    /// </summary>
    public static int Plan(MobStore store, MobKindSettings[] kinds, ReadOnlySpan<KickablePumpkin> pumpkins, Vector2 player, Span<int> chasers,
        float rollDeceleration = 0f)
    {
        // Who goes for each pumpkin (a store index), -1 nobody.
        chasers = chasers[..pumpkins.Length];
        chasers.Fill(-1);
        int count = store.Count;
        for (int i = 0; i < count; i++)
        {
            if (store.Action[i] != MobAction.Kick)
                continue;
            int p = IndexOf(pumpkins, store.KickPumpkin[i]);
            bool kicking = store.Act[i] == MobAct.Kick;
            if (p < 0 || chasers[p] >= 0 || (pumpkins[p].State == PumpkinState.Flying && !kicking))
            {
                MobBrain.EndKick(store, i);
                continue;
            }
            chasers[p] = i;
            if (!kicking) // once the foot swings, the spot it aims for stays
                store.KickSpot[i] = Lead(store.Position[i], pumpkins[p], kinds[(int)store.Kind[i]], rollDeceleration);
        }

        int started = 0;
        for (int p = 0; p < pumpkins.Length; p++)
        {
            KickablePumpkin pumpkin = pumpkins[p];
            int current = chasers[p];
            if (pumpkin.State != PumpkinState.Loose || pumpkin.LastHitter == NoHitter || (current >= 0 && !pumpkin.Repick))
                continue;
            int best = -1;
            float bestSquared = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                MobKindSettings kind = kinds[(int)store.Kind[i]];
                if (!(kind.KickReach > 0f) || store.Id[i] == pumpkin.LastHitter)
                    continue;
                if (i != current && (!Overridable(store, i) || ChasesOther(store, i, pumpkins, p)))
                    continue;
                float squared = store.Position[i].DistanceSquaredTo(pumpkin.Position);
                if (squared < bestSquared && squared <= kind.KickChaseReach * kind.KickChaseReach)
                {
                    best = i;
                    bestSquared = squared;
                }
            }
            if (best < 0 || best == current)
                continue;
            if (current >= 0 && store.Act[current] == MobAct.Kick)
                continue; // mid-swing: its kick plays out
            if (current >= 0)
                MobBrain.EndKick(store, current);
            // Taken off a resting pumpkin it went for: that one is free again.
            if (store.Action[best] == MobAction.Kick && IndexOf(pumpkins, store.KickPumpkin[best]) is int other and >= 0)
                chasers[other] = -1;
            MobKindSettings chaser = kinds[(int)store.Kind[best]];
            MobBrain.BeginKick(store, best, chaser, pumpkin.Id, Lead(store.Position[best], pumpkin, chaser, rollDeceleration));
            chasers[p] = best;
            started++;
        }

        // The farthest a kick can start from: the reach plus the player's farthest, of any kind.
        float farthest = 0f;
        foreach (MobKindSettings kind in kinds)
            if (kind.KickReach > 0f)
                farthest = MathF.Max(farthest, kind.KickReach + MathF.Max(kind.KickPlayerMinMeters, kind.KickPlayerMaxMeters));
        if (!(farthest > 0f))
            return started;
        for (int p = 0; p < pumpkins.Length; p++)
        {
            KickablePumpkin pumpkin = pumpkins[p];
            if (chasers[p] >= 0 || !pumpkin.Resting || pumpkin.Position.DistanceSquaredTo(player) > farthest * farthest)
                continue;
            int best = -1;
            float bestSquared = float.PositiveInfinity;
            bool near = false;
            for (int i = 0; i < count; i++)
            {
                MobKindSettings kind = kinds[(int)store.Kind[i]];
                if (!(kind.KickReach > 0f) || store.Action[i] == MobAction.Squashed)
                    continue;
                float squared = store.Position[i].DistanceSquaredTo(pumpkin.Position);
                if (squared > kind.KickReach * kind.KickReach)
                    continue;
                float toPlayer = store.Position[i].DistanceTo(player);
                float min = MathF.Min(kind.KickPlayerMinMeters, kind.KickPlayerMaxMeters), max = MathF.Max(kind.KickPlayerMinMeters, kind.KickPlayerMaxMeters);
                near |= toPlayer >= min && toPlayer <= max;
                if (squared < bestSquared && Free(store, i))
                {
                    best = i;
                    bestSquared = squared;
                }
            }
            if (!near || best < 0)
                continue;
            MobBrain.BeginKick(store, best, kinds[(int)store.Kind[best]], pumpkin.Id, pumpkin.Position);
            chasers[p] = best;
            started++;
        }
        return started;
    }

    /// <summary>
    /// Where <paramref name="pumpkin"/> will be (scene XZ) when a mob of <paramref name="kind"/> at
    /// <paramref name="mob"/> can meet it with its foot: after the run there at
    /// <see cref="MobKindSettings.KickRunSpeed"/> and the kick up to its contact
    /// (<see cref="MobActs.KickContactShare"/> of <see cref="MobKindSettings.KickSeconds"/>), rolling on
    /// as <see cref="Predict"/> says. Two rounds: the run is measured to the first guess. A resting
    /// pumpkin is where it lies.
    /// </summary>
    public static Vector2 Lead(Vector2 mob, in KickablePumpkin pumpkin, MobKindSettings kind, float rollDeceleration)
    {
        if (pumpkin.Velocity == Vector2.Zero)
            return pumpkin.Position;
        float run = MathF.Max(0.1f, kind.KickRunSpeed), windup = MobActs.KickContactShare * MathF.Max(0.1f, kind.KickSeconds);
        Vector2 spot = pumpkin.Position;
        for (int round = 0; round < 2; round++)
            spot = Predict(pumpkin.Position, pumpkin.Velocity, rollDeceleration, mob.DistanceTo(spot) / run + windup);
        return spot;
    }

    /// <summary>
    /// Where a ball at <paramref name="position"/> moving at <paramref name="velocity"/> (XZ) is after
    /// <paramref name="seconds"/>, slowing by <paramref name="deceleration"/> (m/s²) until it stops.
    /// </summary>
    public static Vector2 Predict(Vector2 position, Vector2 velocity, float deceleration, float seconds)
    {
        float speed = velocity.Length();
        if (!(speed > 0f) || !(seconds > 0f))
            return position;
        float travelled = deceleration > 0f
            ? (seconds < speed / deceleration ? speed * seconds - 0.5f * deceleration * seconds * seconds : 0.5f * speed * speed / deceleration)
            : speed * seconds;
        return position + velocity / speed * travelled;
    }

    /// <summary>How often (s) a loose pumpkin someone chases picks its chaser again (<see cref="KickablePumpkin.Repick"/>).</summary>
    public const float RepickSeconds = 1f;

    /// <summary>
    /// Whether a loose pumpkin may draw mob <paramref name="i"/> off what it does: not stunned, squashed,
    /// hopping or in the air, and not swinging its foot at a pumpkin already.
    /// </summary>
    public static bool Overridable(MobStore store, int i) =>
        store.Action[i] is not (MobAction.Stunned or MobAction.Squashed or MobAction.Startled)
        && store.Lift[i] == 0f && store.Flight[i] == Vector3.Zero
        && !(store.Action[i] == MobAction.Kick && store.Act[i] == MobAct.Kick);

    // Whether mob i goes for a loose pumpkin other than pumpkins[p]: one loose pumpkin doesn't take another's chaser.
    private static bool ChasesOther(MobStore store, int i, ReadOnlySpan<KickablePumpkin> pumpkins, int p)
    {
        if (store.Action[i] != MobAction.Kick || store.KickPumpkin[i] == pumpkins[p].Id)
            return false;
        int other = IndexOf(pumpkins, store.KickPumpkin[i]);
        return other >= 0 && pumpkins[other].State == PumpkinState.Loose;
    }

    /// <summary>Whether mob <paramref name="i"/> may start a kick: not kicking, stunned, squashed or hopping, and on the ground.</summary>
    public static bool Free(MobStore store, int i) =>
        store.Action[i] is not (MobAction.Kick or MobAction.Stunned or MobAction.Squashed or MobAction.Startled)
        && store.Lift[i] == 0f && store.Flight[i] == Vector3.Zero;

    /// <summary>
    /// The velocity (m/s) that throws a body from <paramref name="from"/> to <paramref name="to"/> under
    /// <paramref name="gravity"/> (m/s², down), no drag, in <see cref="FlightSeconds"/> of the
    /// horizontal distance: a ballistic arc, higher the farther it goes.
    /// </summary>
    public static Vector3 Launch(Vector3 from, Vector3 to, float gravity, float baseSeconds, float secondsPerMetre)
    {
        Vector3 d = to - from;
        float t = FlightSeconds(new Vector2(d.X, d.Z).Length(), baseSeconds, secondsPerMetre);
        return new Vector3(d.X / t, d.Y / t + 0.5f * gravity * t, d.Z / t);
    }

    /// <summary>How long (s) an arc over <paramref name="metres"/> flies: <paramref name="baseSeconds"/> plus <paramref name="secondsPerMetre"/> a metre, at least 0.1 s.</summary>
    public static float FlightSeconds(float metres, float baseSeconds, float secondsPerMetre) =>
        MathF.Max(0.1f, baseSeconds + secondsPerMetre * metres);

    private static int IndexOf(ReadOnlySpan<KickablePumpkin> pumpkins, int id)
    {
        for (int p = 0; p < pumpkins.Length; p++)
            if (pumpkins[p].Id == id)
                return p;
        return -1;
    }
}
