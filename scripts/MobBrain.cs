using System;
using System.Collections.Generic;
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
/// and the mob turns next (a mummy bonks and gets dizzy first); a kick's run goes on (the boulders slide it along).
/// What the mobs know of the player, the field and the balls comes in as <see cref="MobSenses"/>, made by the
/// caller (docs/spooky-mobs.md). What the skeletons and zombies did round the player (copying it, acts, the
/// stomp, the zombie's steal) and the tree went on 2026-11-05 for the soccer plan (docs/soccer.md).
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

    /// <summary>Skeletons and zombies return beyond this distance outside the field, until this far inside.</summary>
    public const float FieldReturnDistance = 10f, FieldReturnInset = 3f;

    /// <summary>
    /// Advances every mob's action by <paramref name="dt"/> seconds and writes
    /// each one's wanted step into <see cref="MobStore.Desired"/> (zero unless
    /// it walks), each mob by its kind's settings (<paramref name="kinds"/>,
    /// indexed by <see cref="MobKind"/>, e.g. <see cref="MobKindSettings.Defaults"/>)
    /// and what it senses (<paramref name="senses"/>): a player
    /// jump within a kind's <see cref="MobKindSettings.StartleRadius"/> makes
    /// each mob that <see cref="CanStartle"/> hop once (<see cref="MobAction.Startled"/>; the mummy),
    /// whatever it was doing; afterwards it draws its next action as usual.
    /// Kind rules (a <c>switch</c> on the kind): what a skeleton or zombie goes for (a ball, or
    /// wandering) is chosen at the end of the step by the utility (<see cref="MobUtility"/>); one that
    /// strayed beyond the field walks back first (<see cref="MobAction.Return"/>); a goalie keeps its box
    /// (<see cref="MobGoalie"/>); they never hop. The mummy
    /// walks long and turns little (its wander brain) and naps now and then (<see cref="MobAction.Nap"/>,
    /// <see cref="MobKindSettings.NapWeight"/>); the player within its <see cref="MobKindSettings.WakeRadius"/>
    /// wakes a napping mummy (<see cref="MobAction.Woken"/>: it jumps up and walks away from the
    /// player), which goes before the startle: a jump farther off doesn't stir it. Its bonk on a
    /// boulder or a wall round the pitch comes from <see cref="Resolve(MobStore, int, Vector2, MobKindSettings)"/>
    /// and <see cref="HitWall"/>. Before all of these, the player's attack
    /// (<see cref="MobSenses.Attack"/>) stuns every mob of a kind with a
    /// <see cref="MobKindSettings.StunSeconds"/> (the skeleton and the zombie) whose body (<see cref="MobBody.Of"/>) it
    /// meets: <see cref="MobAction.Stunned"/>, on a timer, no turn or play, knocked
    /// back from the player and falling until it lands (<see cref="MobStore.Flight"/>,
    /// <see cref="MobKindSettings.StunKnockMinMeters"/>), then standing; a new hit starts the time again; then it draws
    /// a wander action. A hit never harms it. A skeleton the pumpkin planner
    /// sent (<see cref="MobAction.Kick"/>, <see cref="MobUtility.Choose(MobStore, MobKindSettings[], in MobSenses)"/>) runs behind its pumpkin and kicks
    /// it (<see cref="Kick"/>). The skeletons' and zombies' field players (<see cref="MobStore.Role"/>) play as two teams:
    /// their team brain (<see cref="SoccerTeams.Step"/>, after the utility) sends one per team after the ball and the
    /// others to their spots (<see cref="MobAction.Play"/>).
    /// Turns happen here, at most the turn rate · dt per step.
    /// dt ≤ 0 (time stopped) changes nothing but the wanted steps, all zero.
    /// </summary>
    public static void Decide(MobStore store, MobKindSettings[] kinds, in MobSenses senses, float dt) => Decide(store, kinds, senses, dt, null);

    /// <summary>
    /// <see cref="Decide(MobStore, MobKindSettings[], in MobSenses, float)"/>, adding to
    /// <paramref name="events"/> (when given) each stun it began and each kick's contact
    /// (<see cref="MobEventKind.Stunned"/>, <see cref="MobEventKind.Kicked"/>).
    /// </summary>
    public static void Decide(MobStore store, MobKindSettings[] kinds, in MobSenses senses, float dt, List<MobEvent>? events)
    {
        if (kinds.Length < MobKinds.Count)
            throw new ArgumentException($"{kinds.Length} kind settings for {MobKinds.Count} kinds", nameof(kinds));
        Decide(store, null, kinds, senses, dt, events);
    }

    /// <summary>
    /// <see cref="Decide(MobStore, MobKindSettings[], in MobSenses, float)"/> with one wander
    /// brain for every mob, whatever its kind, and no senses: the wander table only.
    /// </summary>
    public static void Decide(MobStore store, MobBrainSettings settings, float dt) => Decide(store, settings, null, default, dt, null);

    /// <summary>
    /// Whether mob <paramref name="i"/> can be startled now: not while it hops
    /// already (one hop per jump, the mummy's wake-up jump too) or naps (the mummy: it
    /// wakes only when the player comes within its
    /// <see cref="MobKindSettings.WakeRadius"/>, jumping or not). A dizzy mummy hops (the hop ends
    /// its dizziness).
    /// </summary>
    public static bool CanStartle(MobStore store, int i) => store.Action[i] switch
    {
        MobAction.Startled or MobAction.Nap or MobAction.Woken or MobAction.Stunned => false,
        _ => true,
    };

    // Each mob by `single`, or when that is null by its kind's settings in `kinds` (and only then with
    // senses). Adds the stuns and the kicks' contacts to `events` (when given).
    private static void Decide(MobStore store, MobBrainSettings? single, MobKindSettings[]? kinds, in MobSenses senses, float dt,
        List<MobEvent>? events)
    {
        int count = store.Count;
        Vector2[] desired = store.Desired;
        if (dt <= 0f)
        {
            Array.Clear(desired, 0, count);
            return;
        }
        float[] heading = store.Heading, left = store.Left, target = store.TargetHeading, cooldown = store.Cooldown;
        Vector2[] position = store.Position;
        MobAction[] action = store.Action;
        MobKind[] kind = store.Kind;
        bool jumped = kinds != null && senses.Jumped;
        bool attacked = kinds != null && senses.Attack.Radius > 0f;
        Vector2 player = senses.Player;
        for (int i = 0; i < count; i++)
        {
            MobKindSettings? kindSettings = kinds?[(int)kind[i]];
            MobBrainSettings settings = single ?? kindSettings!.Brain;
            // Hit by the player: its body as it stood (lifted in a flight), before this step resets the lift.
            bool hit = attacked && kindSettings!.StunSeconds > 0f && senses.Attack.Hits(MobBody.Of(store, i, kindSettings, position[i]));
            float lifted = store.Lift[i]; // last step's: a struck one's flight, or a goalie's jump
            desired[i] = Vector2.Zero;
            store.Lift[i] = 0f;
            if (cooldown[i] > 0f)
                cooldown[i] = Mathf.Max(0f, cooldown[i] - dt);
            // An action begun here starts now and advances from the next step, like any action that begins.
            float toPlayer = kindSettings != null ? position[i].DistanceSquaredTo(player) : float.PositiveInfinity;
            float hopRadius = kindSettings?.StartleRadius ?? 0f;
            if (hit)
            {
                // Stunned, whatever it did (a stun restarts), and knocked back from the player: from the
                // ground, or in the air (flying from a hit, a goalie's jump) from where it is.
                Begin(store, i, MobAction.Stunned, kindSettings!.StunSeconds);
                Knock(store, i, kindSettings, senses.Player, senses.PlayerVelocity, lifted, dt);
                events?.Add(MobEvent.Of(store, i, MobEventKind.Stunned));
                continue;
            }
            if (kindSettings != null)
            {
                switch (kind[i])
                {
                    case MobKind.Skeleton or MobKind.Zombie:
                        // A goalie keeps its box instead (MobGoalie), guarding whenever it isn't kicking or stunned.
                        if (store.Goal[i] >= 0)
                        {
                            if (action[i] is not (MobAction.Kick or MobAction.Stunned or MobAction.Guard))
                                Begin(store, i, MobAction.Guard, 0f);
                        }
                        else if (ReturnToField(store, i, kindSettings, senses, lifted, dt))
                            continue;
                        hopRadius = 0f; // they never hop
                        break;
                    case MobKind.Mummy:
                        // Woken by the player close by, jumping or not: up, and away from the player.
                        if (action[i] == MobAction.Nap && toPlayer < kindSettings.WakeRadius * kindSettings.WakeRadius)
                        {
                            Begin(store, i, MobAction.Woken, Mathf.Max(0f, kindSettings.WakeSeconds));
                            target[i] = HeadingTo(position[i] - player, heading[i]);
                            continue;
                        }
                        break;
                }
            }
            if (jumped && toPlayer < hopRadius * hopRadius && CanStartle(store, i))
            {
                Begin(store, i, MobAction.Startled, Mathf.Max(0f, kindSettings!.HopSeconds));
                continue;
            }
            bool done;
            switch (action[i])
            {
                case MobAction.Dizzy:
                    // The bonk (standing, tilted back), then the spin; Left counts up, Cooldown down to the end.
                    done = kindSettings == null;
                    if (done)
                        break;
                    left[i] += dt;
                    if (left[i] > kindSettings!.BonkSeconds)
                        heading[i] = WrapAngle(heading[i] + Mathf.DegToRad(kindSettings.DizzySpinDegrees) * dt);
                    if (cooldown[i] <= 0f)
                    {
                        // A new heading away from what stopped it: the half-plane behind the heading it bonked on.
                        float away = WrapAngle(target[i] + Mathf.Pi + MobRandom.Range(ref store.Rng[i], -Mathf.Pi / 2f, Mathf.Pi / 2f));
                        Begin(store, i, MobAction.Turn, 0f);
                        target[i] = away;
                    }
                    break;
                case MobAction.Nap:
                    // Lying still; Left counts up, Cooldown down to the end (the pose lies down and gets up by them).
                    left[i] += dt;
                    done = cooldown[i] <= 0f;
                    break;
                case MobAction.Woken:
                    // Jumping up on the spot, turning away from the player; then off that way.
                    float wakeTurn = Mathf.DegToRad(Mathf.Max(0f, kindSettings?.WakeTurnRateDegrees ?? 0f)) * dt;
                    heading[i] = TurnToward(heading[i], target[i], wakeTurn);
                    left[i] -= dt;
                    done = false;
                    if (left[i] <= 0f)
                        Begin(store, i, MobAction.Walk, settings);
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
                case MobAction.Kick:
                    done = kindSettings == null || Kick(store, i, kindSettings, dt, events);
                    if (store.Goal[i] >= 0 && senses.Field is PlayingField goalField)
                        MobGoalie.Keep(store, i, goalField, senses.WorldOffset, MobGoalie.ZoneMargin);
                    break;
                case MobAction.Play:
                    // A field player in its team's shape (SoccerTeams): to its spot, facing the ball.
                    done = !SoccerTeams.Move(store, i, senses, dt);
                    break;
                case MobAction.Guard:
                    done = kindSettings == null;
                    if (!done)
                        MobGoalie.Guard(store, i, kindSettings!, senses, lifted, dt);
                    break;
                case MobAction.Stunned:
                    // No turn or play; knocked back it flies on until it lands, then it stands.
                    if (store.Flight[i] != Vector3.Zero)
                        Fly(store, i, lifted, dt);
                    left[i] -= dt;
                    done = left[i] <= 0f;
                    if (done)
                        store.Flight[i] = Vector3.Zero; // a stun shorter than the flight drops it
                    break;
                default: // Wait, Startled: standing, on a timer
                    left[i] -= dt;
                    done = left[i] <= 0f;
                    break;
            }
            if (done && store.Goal[i] >= 0)
                Begin(store, i, MobAction.Guard, 0f);
            else if (done && store.Role[i] >= 0 && senses.Field != null)
                BeginPlay(store, i);
            else if (done)
            {
                MobAction next = NextAction(ref store.Rng[i], settings, kindSettings?.NapWeight ?? 0f);
                if (next == MobAction.Nap)
                    BeginNap(store, i, kindSettings!);
                else
                    Begin(store, i, next, settings);
            }
        }
        // What each skeleton and zombie goes for next (a ball, or a wander), on what this step did: it
        // begins now and advances from the next step. The goalies and any mob in no team by the utility,
        // then the teams' field players by their team brain (it sees what the goalies took).
        if (kinds != null)
        {
            MobUtility.Choose(store, kinds, senses);
            SoccerTeams.Step(store, kinds, senses, dt);
        }
    }

    // Keep the field's teams near their pitch. Reactions and kicks already mid-swing finish first;
    // returning takes priority over the balls until the mob is safely back inside.
    private static bool ReturnToField(MobStore store, int i, MobKindSettings kind, in MobSenses senses, float lifted, float dt)
    {
        bool returning = store.Action[i] == MobAction.Return;
        if (senses.Field is not PlayingField field)
        {
            if (returning)
                DrawNext(store, i, kind);
            return false;
        }
        Vector2 world = store.Position[i] + senses.WorldOffset;
        float inset = MathF.Min(FieldReturnInset, 0.25f * MathF.Min(field.Length, field.Width));
        if (field.Contains(world, returning ? inset : -FieldReturnDistance))
        {
            if (returning)
                DrawNext(store, i, kind);
            return false;
        }
        if (!returning && (lifted > 0f || !MobUtility.Overridable(store, i)))
            return false;
        if (!returning)
            Begin(store, i, MobAction.Return, 0f);
        Vector2 home = field.Centre - world;
        store.TargetHeading[i] = HeadingTo(home, store.Heading[i]);
        store.Heading[i] = TurnToward(store.Heading[i], store.TargetHeading[i], Mathf.DegToRad(kind.Brain.TurnRateDegrees) * dt);
        Vector2 forward = Forward(store.Heading[i]);
        float alignment = MathF.Max(0f, forward.Dot(home.Normalized()));
        store.Desired[i] = forward * (MathF.Max(0f, kind.Brain.WalkSpeed) * dt * alignment);
        return true;
    }

    /// <summary>
    /// Stores where mob <paramref name="i"/> ended up (scene XZ) after the
    /// caller moved it by its wanted step. If it walks and got more than
    /// <see cref="BlockTolerance"/> short of that step (measured along it), its
    /// walk ends and it turns next. Other actions that move (a kick's run) go on.
    /// </summary>
    public static void Resolve(MobStore store, int i, Vector2 actual, MobBrainSettings settings)
    {
        if (WalkBlocked(store, i, actual))
            Begin(store, i, MobAction.Turn, settings);
        store.Position[i] = actual;
    }

    /// <summary>
    /// <see cref="Resolve(MobStore, int, Vector2, MobBrainSettings)"/> by the mob's kind's settings
    /// (<paramref name="kind"/>): a mummy's blocked walk is a bonk instead of a turn
    /// (<see cref="MobAction.Dizzy"/>: a backward tilt, a dizzy spin of a drawn length, then a
    /// turn to a new heading away from the boulder).
    /// </summary>
    public static void Resolve(MobStore store, int i, Vector2 actual, MobKindSettings kind)
    {
        if (kind.Kind == MobKind.Mummy && WalkBlocked(store, i, actual))
        {
            Bonk(store, i, kind, store.Heading[i]);
            store.Position[i] = actual;
            return;
        }
        Resolve(store, i, actual, kind.Brain);
    }

    /// <summary>
    /// Mob <paramref name="i"/> of <paramref name="kind"/> walked into a wall round the pitch
    /// (<see cref="MobMotion.PitchWall"/>): it stays where it is (<paramref name="at"/>, scene XZ), and its walk
    /// ends turning away from the wall, whose way in is <paramref name="into"/> (XZ): a mummy bonks and gets
    /// dizzy first (<see cref="MobAction.Dizzy"/>, as at a boulder), then turns to a new heading in the
    /// half-plane away from the wall; any other kind turns there at once. Either way the heading it ends
    /// up on leads away from the wall, so it never walks into it again from there.
    /// </summary>
    public static void HitWall(MobStore store, int i, MobKindSettings kind, Vector2 at, Vector2 into)
    {
        float wall = HeadingTo(into, store.Heading[i]);
        if (kind.Kind == MobKind.Mummy)
            Bonk(store, i, kind, wall);
        else
        {
            Begin(store, i, MobAction.Turn, 0f);
            store.TargetHeading[i] = WrapAngle(wall + Mathf.Pi + MobRandom.Range(ref store.Rng[i], -Mathf.Pi / 2f, Mathf.Pi / 2f));
        }
        store.Position[i] = at;
    }

    // A mummy's bonk: dizzy for its drawn time, then a turn away from `into` (a heading: what it bonked on).
    private static void Bonk(MobStore store, int i, MobKindSettings kind, float into)
    {
        Begin(store, i, MobAction.Dizzy, 0f);
        store.TargetHeading[i] = into; // the Dizzy step turns away from it at the end
        store.Cooldown[i] = Mathf.Max(0f, kind.BonkSeconds) + RangeOf(ref store.Rng[i], kind.DizzyMinSeconds, kind.DizzyMaxSeconds);
    }

    // Whether mob i walks and got more than BlockTolerance short of its wanted step, measured along it.
    private static bool WalkBlocked(MobStore store, int i, Vector2 actual)
    {
        Vector2 wanted = store.Desired[i];
        float length = wanted.Length();
        return store.Action[i] == MobAction.Walk && length > 0f && length - (actual - store.Position[i]).Dot(wanted) / length > BlockTolerance;
    }

    /// <summary>
    /// The next action from the weights, consuming one random number: walk, turn and wait from
    /// <paramref name="settings"/>, and a nap (the mummy's <see cref="MobKindSettings.NapWeight"/>)
    /// by <paramref name="napWeight"/>. A nap weight of 0 draws exactly what the three weights alone do.
    /// </summary>
    public static MobAction NextAction(ref uint rng, MobBrainSettings settings, float napWeight = 0f)
    {
        float walk = Mathf.Max(0f, settings.WalkWeight), turn = Mathf.Max(0f, settings.TurnWeight), wait = Mathf.Max(0f, settings.WaitWeight);
        float nap = Mathf.Max(0f, napWeight);
        float total = walk + turn + wait + nap;
        if (total <= 0f)
            return MobAction.Wait;
        // The checks for zero keep a pick rounded up to the total off an action whose weight is 0.
        float pick = MobRandom.Next01(ref rng) * total;
        if (walk > 0f && (pick < walk || turn + wait + nap == 0f))
            return MobAction.Walk;
        if (turn > 0f && (pick < walk + turn || wait + nap == 0f))
            return MobAction.Turn;
        if (wait > 0f && (pick < walk + turn + wait || nap == 0f))
            return MobAction.Wait;
        return nap > 0f ? MobAction.Nap : MobAction.Wait;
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

    /// <summary>The heading that faces <paramref name="to"/> (XZ), or <paramref name="fallback"/> for a zero vector.</summary>
    public static float HeadingTo(Vector2 to, float fallback) => to == Vector2.Zero ? fallback : Mathf.Atan2(to.X, to.Y);

    /// <summary>The XZ direction heading <paramref name="heading"/> faces: (sin h, cos h).</summary>
    public static Vector2 Forward(float heading) => new(Mathf.Sin(heading), Mathf.Cos(heading));

    /// <summary>How fast (m/s²) a mob struck in the air falls: as the player did until its platformer jump (<see cref="PlayerJump"/>, 2026-11-03).</summary>
    public const float Gravity = 15f;

    /// <summary>
    /// Stuns mob <paramref name="i"/> of <paramref name="kind"/> from outside the step, as the player's
    /// hit does (<see cref="MobAction.Stunned"/>, a stun restarts): a pumpkin flying into it at
    /// <paramref name="velocity"/> (XZ, m/s) from <paramref name="from"/> (scene XZ) knocks it back away
    /// from there, farther by its speed towards it (<see cref="MobKindSettings.StunKnockPerSpeed"/>).
    /// The next <see cref="Decide(MobStore, MobKindSettings[], in MobSenses, float)"/> flies it. Not a kind
    /// without a stun (<see cref="MobKindSettings.StunSeconds"/> 0), nor a goalie (it blocks shots,
    /// <see cref="MobGoalie"/>): false.
    /// </summary>
    public static bool StunFrom(MobStore store, int i, MobKindSettings kind, Vector2 from, Vector2 velocity)
    {
        if (!(kind.StunSeconds > 0f) || store.Goal[i] >= 0)
            return false;
        Begin(store, i, MobAction.Stunned, kind.StunSeconds);
        Knock(store, i, kind, from, velocity, store.Lift[i], 0f);
        return true;
    }

    // Knocks struck mob i back from `origin` (scene XZ; the player, or a ball), from `lifted` m up: up at
    // StunKnockLift, and away fast enough to land StunKnockMin … MaxMeters (drawn from its stream) plus
    // StunKnockPerSpeed times the pusher's `velocity` towards it, at least where it stood.
    private static void Knock(MobStore store, int i, MobKindSettings kind, Vector2 origin, Vector2 velocity, float lifted, float dt)
    {
        float up = Mathf.Max(0f, kind.StunKnockLift);
        // How long it flies: up at `up` from `lifted` m, falling at Gravity, until the feet are down.
        float airtime = (up + MathF.Sqrt(up * up + 2f * Gravity * Mathf.Max(0f, lifted))) / Gravity;
        if (!(airtime > 0f))
            return;
        Vector2 away = store.Position[i] - origin;
        away = away.LengthSquared() > 1e-8f ? away.Normalized() : -Forward(store.Heading[i]);
        float distance = MobRandom.Range(ref store.Rng[i], kind.StunKnockMinMeters, kind.StunKnockMaxMeters)
            + kind.StunKnockPerSpeed * velocity.Dot(away);
        Vector2 back = away * (Mathf.Max(0f, distance) / airtime);
        store.Flight[i] = new Vector3(back.X, up, back.Y);
        store.Lift[i] = lifted;
        store.Desired[i] = back * dt;
    }

    /// <summary>
    /// One step of mob <paramref name="i"/>'s flight (<see cref="MobStore.Flight"/>) from
    /// <paramref name="lifted"/> m up: it falls at <see cref="Gravity"/> and steps by its flight; once it
    /// is down it lands (no lift, no flight, no step).
    /// </summary>
    public static void Fly(MobStore store, int i, float lifted, float dt)
    {
        Vector3 flight = store.Flight[i];
        flight.Y -= Gravity * dt;
        float lift = lifted + flight.Y * dt;
        if (lift <= 0f)
        {
            store.Flight[i] = Vector3.Zero;
            return;
        }
        store.Flight[i] = flight;
        store.Lift[i] = lift;
        store.Desired[i] = new Vector2(flight.X, flight.Z) * dt;
    }

    /// <summary>
    /// Starts <paramref name="next"/>, an action the senses set off (not drawn from the table),
    /// for mob <paramref name="i"/> with <paramref name="left"/> (its time, or what the action keeps
    /// there): standing on its heading. A kick's swing ends (the rig fades it out).
    /// </summary>
    private static void Begin(MobStore store, int i, MobAction next, float left)
    {
        store.Action[i] = next;
        store.Left[i] = left;
        store.TargetHeading[i] = store.Heading[i];
        store.SwingLeft[i] = 0f;
    }

    /// <summary>
    /// Starts a nap for mob <paramref name="i"/> of a drawn length (<see cref="MobKindSettings.NapMinSeconds"/>
    /// … <see cref="MobKindSettings.NapMaxSeconds"/>): <see cref="MobStore.Left"/> counts the time lain
    /// from 0 and <see cref="MobStore.Cooldown"/> the time to go.
    /// </summary>
    private static void BeginNap(MobStore store, int i, MobKindSettings kind)
    {
        Begin(store, i, MobAction.Nap, 0f);
        store.Cooldown[i] = RangeOf(ref store.Rng[i], kind.NapMinSeconds, kind.NapMaxSeconds);
    }

    /// <summary>How close (m) a kicking skeleton gets to its spot behind the pumpkin before it turns to kick.</summary>
    public const float KickArrive = 0.12f;

    /// <summary>The gap (m) a kicking skeleton leaves between its body and the pumpkin.</summary>
    public const float KickGap = 0.15f;

    /// <summary>A kicking skeleton farther than this (m) from its pumpkin heads straight for its spot; nearer, it goes round.</summary>
    public const float KickCircleRadius = 2.5f;

    /// <summary>How fast (degrees per second) a kicking skeleton turns.</summary>
    public const float KickTurnRateDegrees = 540f;

    /// <summary>Ends what mob <paramref name="i"/> of <paramref name="kind"/> does: it draws its next wander action (the table), as when an action runs out.</summary>
    public static void DrawNext(MobStore store, int i, MobKindSettings kind)
    {
        MobAction next = NextAction(ref store.Rng[i], kind.Brain, kind.NapWeight);
        if (next == MobAction.Nap)
            BeginNap(store, i, kind);
        else
            Begin(store, i, next, kind.Brain);
    }

    /// <summary>Starts field player <paramref name="i"/> going to its spot (<see cref="MobAction.Play"/>, <see cref="SoccerTeams.Move"/>), not settled yet.</summary>
    public static void BeginPlay(MobStore store, int i) => Begin(store, i, MobAction.Play, 0f);

    /// <summary>
    /// Ends mob <paramref name="i"/>'s kick (<see cref="MobAction.Kick"/>), its pumpkin gone or taken:
    /// it waits a moment, then draws its next action.
    /// </summary>
    public static void EndKick(MobStore store, int i) => Begin(store, i, MobAction.Wait, 0.3f);

    /// <summary>
    /// Starts mob <paramref name="i"/>'s kick of pumpkin <paramref name="pumpkin"/> (its id) lying at
    /// <paramref name="spot"/> (scene XZ): it has <see cref="MobKindSettings.KickGiveUpSeconds"/> to get behind it.
    /// </summary>
    public static void BeginKick(MobStore store, int i, MobKindSettings kind, int pumpkin, Vector2 spot)
    {
        Begin(store, i, MobAction.Kick, 0f);
        store.Cooldown[i] = Mathf.Max(0f, kind.KickGiveUpSeconds);
        store.KickPumpkin[i] = pumpkin;
        store.KickSpot[i] = spot;
        store.KickReady[i] = true; // the utility says otherwise for a ball up in the air
        store.KickAimMob[i] = PumpkinKicks.NoHitter; // the utility picks whom it goes to
        store.KickAimIndex[i] = -1;
    }

    /// <summary>
    /// Where a skeleton of <paramref name="kind"/> stands to kick a pumpkin at <paramref name="pumpkin"/>
    /// towards <paramref name="aim"/> (scene XZ: where the kick goes, <see cref="MobStore.KickAim"/>): on the
    /// far side, its body <see cref="KickGap"/> off the pumpkin's. Also the kick's direction (<paramref name="forward"/>, unit).
    /// </summary>
    public static Vector2 KickStand(Vector2 pumpkin, Vector2 aim, MobKindSettings kind, float heading, out Vector2 forward, float size = 1f)
    {
        Vector2 toAim = aim - pumpkin;
        forward = toAim.LengthSquared() > 1e-8f ? toAim.Normalized() : Forward(heading);
        return pumpkin - forward * (kind.Radius * size + PumpkinKicks.Radius + KickGap);
    }

    /// <summary>Whether mob <paramref name="i"/> swings its leg at its ball now (<see cref="MobAction.Kick"/>, <see cref="MobStore.SwingLeft"/>).</summary>
    public static bool Swinging(MobStore store, int i) => store.SwingLeft[i] > 0f;

    /// <summary>Seconds into mob <paramref name="i"/>'s swing (its whole length once it is over).</summary>
    public static float SwingTime(MobStore store, int i) => store.SwingLength[i] - store.SwingLeft[i];

    // One step of mob i's kick: round to the far side of its pumpkin (KickSpot) at the kind's run speed,
    // going round it when near (so it doesn't walk through it), then facing where it aims it swings its
    // leg, telling the contact, and goes after the ball again (a miss; the choice ends it once the ball is
    // thrown). True when it gives up (Cooldown run out before it got into place; the choice keeps that
    // from running out while the ball moves).
    private static bool Kick(MobStore store, int i, MobKindSettings kind, float dt, List<MobEvent>? events)
    {
        Vector2 pumpkin = store.KickSpot[i], at = store.Position[i];
        Vector2 stand = KickStand(pumpkin, store.KickAim[i], kind, store.Heading[i], out Vector2 forward, store.Scale[i]);
        float turn = Mathf.DegToRad(KickTurnRateDegrees) * dt;
        store.TargetHeading[i] = HeadingTo(forward, store.Heading[i]);
        if (Swinging(store, i))
        {
            // Swinging: facing its aim still, the foot meeting the pumpkin at the contact share.
            store.Heading[i] = TurnToward(store.Heading[i], store.TargetHeading[i], turn);
            float contact = MobRig.KickContactShare * store.SwingLength[i];
            bool before = SwingTime(store, i) < contact;
            // Played out at 0: it goes after the ball again. A kick that met it threw it, and the choice
            // ends this kick (MobUtility.Choose); a miss leaves it chasing until somebody kicks the ball.
            store.SwingLeft[i] = Mathf.Max(0f, store.SwingLeft[i] - dt);
            if (before && SwingTime(store, i) >= contact)
                events?.Add(MobEvent.Of(store, i, MobEventKind.Kicked) with
                {
                    Pumpkin = store.KickPumpkin[i], Mob = store.Id[i], Target = store.KickAimMob[i], Aim = store.KickAim[i],
                });
            return false;
        }
        if (store.Cooldown[i] <= 0f)
            return true;
        Vector2 to = KickWaypoint(at, pumpkin, stand, forward) - at;
        float distance = to.Length();
        if (distance > KickArrive)
        {
            store.Heading[i] = TurnToward(store.Heading[i], HeadingTo(to, store.Heading[i]), turn);
            float run = Mathf.Max(0f, kind.KickRunSpeed) * (store.Goal[i] >= 0 ? MobGoalie.SpeedFactor : 1f);
            store.Desired[i] = to / distance * Mathf.Min(run * dt, distance);
            return false;
        }
        // In place: turn to its aim, then kick, once the ball will be low enough when the foot meets it.
        store.Heading[i] = TurnToward(store.Heading[i], store.TargetHeading[i], turn);
        if (store.Heading[i] == store.TargetHeading[i] && store.KickReady[i])
        {
            store.SwingLength[i] = Mathf.Max(0.1f, kind.KickSeconds);
            store.SwingLeft[i] = store.SwingLength[i];
        }
        return false;
    }

    // Where a kicking skeleton at `at` heads next for its stand behind the pumpkin: straight there from afar
    // or from behind; near and more than 45° round from behind, a point a step farther round the pumpkin.
    private static Vector2 KickWaypoint(Vector2 at, Vector2 pumpkin, Vector2 stand, Vector2 forward)
    {
        Vector2 offset = at - pumpkin;
        float distance = offset.Length();
        if (distance > KickCircleRadius || distance < 1e-4f)
            return stand;
        Vector2 behind = -forward;
        float angle = offset.AngleTo(behind); // signed, the short way round
        if (Mathf.Abs(angle) <= Mathf.Pi / 4f)
            return stand;
        float round = Mathf.Max(distance, (stand - pumpkin).Length() + 0.3f);
        return pumpkin + (offset / distance).Rotated(Mathf.Sign(angle) * Mathf.Min(Mathf.Abs(angle), Mathf.Pi / 3f)) * round;
    }

    // Uniform in [a, b] given either way round, one random number.
    private static float RangeOf(ref uint rng, float a, float b) => MobRandom.Range(ref rng, Mathf.Min(a, b), Mathf.Max(a, b));

    /// <summary>Starts <paramref name="next"/> for mob <paramref name="i"/>, drawing its distance, time or angle (a kick's swing ends).</summary>
    private static void Begin(MobStore store, int i, MobAction next, MobBrainSettings settings)
    {
        ref uint rng = ref store.Rng[i];
        float heading = store.Heading[i];
        store.Action[i] = next;
        store.TargetHeading[i] = heading;
        store.SwingLeft[i] = 0f;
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
