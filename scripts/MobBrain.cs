using System;
using Godot;

namespace Meadow;

/// <summary>
/// Tunables of the wander brain (<see cref="MobBrain"/>). Out-of-range values
/// are tolerated: negative weights count as 0, a range given backwards is
/// read the right way round, Beta parameters below 1 count as 1.
/// </summary>
public sealed class MobBrainSettings
{
    /// <summary>Relative odds of each action when the previous one ends; they need not sum to 1.</summary>
    public float WalkWeight { get; set; } = 0.5f;
    public float TurnWeight { get; set; } = 0.3f;
    public float WaitWeight { get; set; } = 0.2f;
    /// <summary>A walk covers a uniform distance in [<see cref="WalkMin"/>, <see cref="WalkMax"/>] (m).</summary>
    public float WalkMin { get; set; } = 3f;
    public float WalkMax { get; set; } = 15f;
    /// <summary>A wait lasts a uniform time in [<see cref="WaitMin"/>, <see cref="WaitMax"/>] (s).</summary>
    public float WaitMin { get; set; } = 1f;
    public float WaitMax { get; set; } = 5f;
    /// <summary>
    /// A turn is by 180° · x, x ~ Beta(<see cref="TurnBetaA"/>, <see cref="TurnBetaB"/>),
    /// left or right alike. Beta(2, 6) has its mode at 30° and its mean at
    /// 45°, and makes turns near 0° and 180° rare.
    /// </summary>
    public int TurnBetaA { get; set; } = 2;
    public int TurnBetaB { get; set; } = 6;
    /// <summary>The fastest a mob turns (degrees per second).</summary>
    public float TurnRateDegrees { get; set; } = 90f;
    /// <summary>Walking speed (m/s).</summary>
    public float WalkSpeed { get; set; } = 1.2f;
}

/// <summary>
/// The mobs' decisions (docs/mobs.md, *Decisions*): a weighted-random table
/// picks each mob's next action (<see cref="MobAction"/>) when the current
/// one ends, and <see cref="Decide"/> runs the actions. This is the decision
/// layer only. The world's say (ground, boulders) is the caller's: each frame
/// it calls <see cref="Decide"/>, moves every mob by its wanted step
/// (<see cref="MobStore.Desired"/>) as far as the world lets it, and hands the
/// result to <see cref="Resolve"/>. A walk the world cuts short ends there,
/// and the mob turns next. What the mobs know of the player comes in as
/// <see cref="MobSenses"/>, made by the caller (docs/spooky-mobs.md).
///
/// Plain static functions over the <see cref="MobStore"/> arrays: no object
/// or delegate per mob and no allocation, so the loop scales to herds.
/// Each step changes at most one action per mob: one that ends draws its
/// successor at once, which starts advancing on the next step, so a frame
/// loses at most its own length at the end of an action.
/// </summary>
public static class MobBrain
{
    /// <summary>A walk ends when the mob gets less than this far (m) of its wanted step (<see cref="Resolve"/>).</summary>
    public const float BlockTolerance = 1e-3f;

    /// <summary>
    /// A mimicking skeleton lets go this far (m) beyond its <see cref="MobKindSettings.MimicRadius"/>,
    /// so a player on the rim doesn't flip it between copying and wandering every frame.
    /// </summary>
    public const float MimicLetGo = 1f;

    /// <summary>
    /// Advances every mob's action by <paramref name="dt"/> seconds and writes
    /// each one's wanted step into <see cref="MobStore.Desired"/> (zero unless
    /// it walks), each mob by its kind's settings (<paramref name="kinds"/>,
    /// indexed by <see cref="MobKind"/>, e.g. <see cref="MobKindSettings.Defaults"/>)
    /// and what it senses of the player (<paramref name="senses"/>): a player
    /// jump within a kind's <see cref="MobKindSettings.StartleRadius"/> makes
    /// each mob that <see cref="CanStartle"/> hop once (<see cref="MobAction.Startled"/>),
    /// whatever it was doing; afterwards it draws its next action as usual.
    /// Kind rules (a <c>switch</c> on the kind): the skeleton copies the player
    /// within its <see cref="MobKindSettings.MimicRadius"/> (<see cref="MobAction.Mimic"/>;
    /// a jump that near is its hop) and collapses when the moving player runs into it
    /// (<see cref="MobAction.Collapsed"/>), which goes before everything else.
    /// Turns happen here, at most the turn rate · dt per step.
    /// dt ≤ 0 (time stopped) changes nothing but the wanted steps, all zero.
    /// </summary>
    public static void Decide(MobStore store, MobKindSettings[] kinds, in MobSenses senses, float dt)
    {
        if (kinds.Length < MobKinds.Count)
            throw new ArgumentException($"{kinds.Length} kind settings for {MobKinds.Count} kinds", nameof(kinds));
        Decide(store, null, kinds, senses, dt);
    }

    /// <summary>
    /// <see cref="Decide(MobStore, MobKindSettings[], in MobSenses, float)"/> with one wander
    /// brain for every mob, whatever its kind, and no senses: the wander table only.
    /// </summary>
    public static void Decide(MobStore store, MobBrainSettings settings, float dt) => Decide(store, settings, null, default, dt);

    /// <summary>
    /// Whether mob <paramref name="i"/> can be startled now: not while it hops
    /// already (one hop per jump). The hook for actions that ignore a jump
    /// (spooky-mobs task 7: a napping mummy wakes only when the player comes close)
    /// and lying collapsed (the skeleton).
    /// </summary>
    public static bool CanStartle(MobStore store, int i) => store.Action[i] switch
    {
        MobAction.Startled or MobAction.Collapsed => false,
        _ => true,
    };

    // Each mob by `single`, or when that is null by its kind's settings in `kinds` (and only then with senses).
    private static void Decide(MobStore store, MobBrainSettings? single, MobKindSettings[]? kinds, in MobSenses senses, float dt)
    {
        int count = store.Count;
        Vector2[] desired = store.Desired;
        if (dt <= 0f)
        {
            Array.Clear(desired, 0, count);
            return;
        }
        float[] heading = store.Heading, left = store.Left, target = store.TargetHeading;
        Vector2[] position = store.Position;
        MobAction[] action = store.Action;
        MobKind[] kind = store.Kind;
        bool jumped = kinds != null && senses.Jumped;
        Vector2 player = senses.Player;
        for (int i = 0; i < count; i++)
        {
            MobKindSettings? kindSettings = kinds?[(int)kind[i]];
            MobBrainSettings settings = single ?? kindSettings!.Brain;
            desired[i] = Vector2.Zero;
            // An action begun here starts now and advances from the next step, like any action that begins.
            float toPlayer = kindSettings != null ? position[i].DistanceSquaredTo(player) : float.PositiveInfinity;
            float hopRadius = kindSettings?.StartleRadius ?? 0f;
            if (kindSettings != null)
            {
                switch (kind[i])
                {
                    case MobKind.Skeleton:
                        float bump = kindSettings.Radius + senses.PlayerRadius;
                        if (action[i] != MobAction.Collapsed && senses.Speed > kindSettings.CollapseMinSpeed && toPlayer < bump * bump)
                        {
                            Begin(store, i, MobAction.Collapsed, Mathf.Max(0f, kindSettings.CollapseSeconds));
                            continue;
                        }
                        // The copied jump is the startle hop, from as far as it copies.
                        hopRadius = Mathf.Max(hopRadius, kindSettings.MimicRadius);
                        break;
                }
            }
            if (jumped && toPlayer < hopRadius * hopRadius && CanStartle(store, i))
            {
                Begin(store, i, MobAction.Startled, Mathf.Max(0f, kindSettings!.HopSeconds));
                continue;
            }
            if (kindSettings != null && kind[i] == MobKind.Skeleton && action[i] is not (MobAction.Mimic or MobAction.Collapsed or MobAction.Startled)
                && toPlayer < kindSettings.MimicRadius * kindSettings.MimicRadius)
            {
                Begin(store, i, MobAction.Mimic, 0f); // no squash yet
                target[i] = senses.Heading;
                continue;
            }
            bool done;
            switch (action[i])
            {
                case MobAction.Mimic:
                    // Copies the player standing: its heading at the mimic turn rate, its crouch as an eased squash (Left).
                    float letGo = kindSettings == null ? -1f : kindSettings.MimicRadius + MimicLetGo;
                    done = toPlayer > letGo * letGo || kindSettings == null;
                    if (done)
                        break;
                    target[i] = senses.Heading;
                    heading[i] = TurnToward(heading[i], target[i], Mathf.DegToRad(Mathf.Max(0f, kindSettings!.MimicTurnRateDegrees)) * dt);
                    float squash = senses.Crouching ? kindSettings.MimicSquash : 0f;
                    left[i] = Mathf.MoveToward(left[i], squash, Mathf.Max(0f, kindSettings.MimicSquashRate) * dt);
                    break;
                case MobAction.Walk:
                    float step = Mathf.Min(Mathf.Max(0f, settings.WalkSpeed) * dt, left[i]);
                    desired[i] = Forward(heading[i]) * step;
                    left[i] -= step;
                    done = left[i] <= 0f;
                    break;
                case MobAction.Turn:
                    heading[i] = TurnToward(heading[i], target[i], Mathf.DegToRad(Mathf.Max(0f, settings.TurnRateDegrees)) * dt);
                    done = heading[i] == target[i];
                    break;
                default: // Wait, Startled, Collapsed: standing, on a timer
                    left[i] -= dt;
                    done = left[i] <= 0f;
                    break;
            }
            if (done)
                Begin(store, i, NextAction(ref store.Rng[i], settings), settings);
        }
    }

    /// <summary>
    /// Stores where mob <paramref name="i"/> ended up (scene XZ) after the
    /// caller moved it by its wanted step. If it got more than
    /// <see cref="BlockTolerance"/> short of that step (measured along it), its
    /// walk ends and it turns next.
    /// </summary>
    public static void Resolve(MobStore store, int i, Vector2 actual, MobBrainSettings settings)
    {
        Vector2 wanted = store.Desired[i];
        float length = wanted.Length();
        if (length > 0f && length - (actual - store.Position[i]).Dot(wanted) / length > BlockTolerance)
            Begin(store, i, MobAction.Turn, settings);
        store.Position[i] = actual;
    }

    /// <summary>The next action from the weights, consuming one random number.</summary>
    public static MobAction NextAction(ref uint rng, MobBrainSettings settings)
    {
        float walk = Mathf.Max(0f, settings.WalkWeight), turn = Mathf.Max(0f, settings.TurnWeight), wait = Mathf.Max(0f, settings.WaitWeight);
        float total = walk + turn + wait;
        if (total <= 0f)
            return MobAction.Wait;
        // The checks for zero keep a pick rounded up to the total off an action whose weight is 0.
        float pick = MobRandom.Next01(ref rng) * total;
        if (walk > 0f && (pick < walk || turn + wait == 0f))
            return MobAction.Walk;
        if (turn > 0f && (pick < walk + turn || wait == 0f))
            return MobAction.Turn;
        return MobAction.Wait;
    }

    /// <summary>
    /// A signed turn (radians, positive is left, toward +X from +Z):
    /// 180° · x with x ~ Beta(a, b), drawn as the ratio of Gamma samples
    /// g_a / (g_a + g_b), where Gamma(k) for integer k is −ln(u₁ · … · u_k).
    /// </summary>
    public static float TurnAngle(ref uint rng, MobBrainSettings settings)
    {
        float ga = Gamma(ref rng, Math.Max(1, settings.TurnBetaA));
        float gb = Gamma(ref rng, Math.Max(1, settings.TurnBetaB));
        float angle = Mathf.Pi * ga / (ga + gb);
        return (MobRandom.Next(ref rng) & 1u) == 0u ? angle : -angle;
    }

    /// <summary>
    /// <paramref name="heading"/> turned toward <paramref name="target"/> the short way
    /// by at most <paramref name="maxTurn"/> (radians); exactly <paramref name="target"/> once within reach.
    /// </summary>
    public static float TurnToward(float heading, float target, float maxTurn)
    {
        float turn = WrapAngle(target - heading);
        return Mathf.Abs(turn) <= maxTurn ? target : WrapAngle(heading + Mathf.Sign(turn) * maxTurn);
    }

    /// <summary><paramref name="angle"/> wrapped into (−π, π].</summary>
    public static float WrapAngle(float angle) => angle - Mathf.Tau * Mathf.Ceil((angle - Mathf.Pi) / Mathf.Tau);

    /// <summary>The XZ direction heading <paramref name="heading"/> faces: (sin h, cos h).</summary>
    public static Vector2 Forward(float heading) => new(Mathf.Sin(heading), Mathf.Cos(heading));

    /// <summary>
    /// Starts <paramref name="next"/>, an action the senses set off (not drawn from the table),
    /// for mob <paramref name="i"/> with <paramref name="left"/> (its time, or what the action keeps
    /// there): standing on its heading.
    /// </summary>
    private static void Begin(MobStore store, int i, MobAction next, float left)
    {
        store.Action[i] = next;
        store.Left[i] = left;
        store.TargetHeading[i] = store.Heading[i];
    }

    /// <summary>Starts <paramref name="next"/> for mob <paramref name="i"/>, drawing its distance, time or angle.</summary>
    private static void Begin(MobStore store, int i, MobAction next, MobBrainSettings settings)
    {
        ref uint rng = ref store.Rng[i];
        float heading = store.Heading[i];
        store.Action[i] = next;
        store.TargetHeading[i] = heading;
        switch (next)
        {
            case MobAction.Walk:
                store.Left[i] = MobRandom.Range(ref rng, Mathf.Min(settings.WalkMin, settings.WalkMax), Mathf.Max(settings.WalkMin, settings.WalkMax));
                break;
            case MobAction.Turn:
                store.Left[i] = 0f;
                store.TargetHeading[i] = WrapAngle(heading + TurnAngle(ref rng, settings));
                break;
            default:
                store.Left[i] = MobRandom.Range(ref rng, Mathf.Min(settings.WaitMin, settings.WaitMax), Mathf.Max(settings.WaitMin, settings.WaitMax));
                break;
        }
    }

    // Gamma(k, 1) for integer k: the sum of k exponential samples, −ln of a uniform in (0, 1] each.
    private static float Gamma(ref uint rng, int k)
    {
        float sum = 0f;
        for (int n = 0; n < k; n++)
            sum -= Mathf.Log(1f - MobRandom.Next01(ref rng));
        return sum;
    }
}
