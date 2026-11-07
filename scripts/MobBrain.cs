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
    /// The mummy's own rule about the pitch (<see cref="KeepOffPitch"/>; docs/soccer.md): within <see cref="PitchAvoid"/> m of the
    /// field's edge (or on it) it walks away until <see cref="PitchAvoidExtra"/> m farther out, and beyond
    /// <see cref="PitchRange"/> m outside the field it walks back until <see cref="PitchRangeInset"/> m inside that, so it
    /// stays in the band round the pitch (its spawn band, <see cref="MobSpawnSettings.FieldOutsideFrom"/>, lies between).
    /// A decision, not a wall: nothing blocks its steps and a push or a knock can still carry it across.
    /// </summary>
    public const float PitchAvoid = 2f, PitchAvoidExtra = 2f, PitchRange = 40f, PitchRangeInset = 5f;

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
    /// wandering) is chosen at the end of the step by the team brain (<see cref="SoccerTeams"/>); one that
    /// strayed beyond the field walks back first (<see cref="MobAction.Return"/>); a goalie keeps its box
    /// (<see cref="MobGoalie"/>); they never hop. The mummy
    /// walks long and turns little (its wander brain) and naps now and then (<see cref="MobAction.Nap"/>,
    /// <see cref="MobKindSettings.NapWeight"/>); the player within its <see cref="MobKindSettings.WakeRadius"/>
    /// wakes a napping mummy (<see cref="MobAction.Woken"/>: it jumps up and walks away from the
    /// player), which goes before the startle: a jump farther off doesn't stir it. Its bonk on a
    /// boulder comes from <see cref="Resolve(MobStore, int, Vector2, MobKindSettings)"/>; round the pitch it keeps to its band
    /// by its own rule (<see cref="KeepOffPitch"/>), no wall. Before all of these, the player's attack
    /// (<see cref="MobSenses.Attack"/>) stuns every mob of a kind with a
    /// <see cref="MobKindSettings.StunSeconds"/> (the skeleton and the zombie) whose body (<see cref="MobBody.Of"/>) it
    /// meets: <see cref="MobAction.Stunned"/>, on a timer, no turn or play, knocked
    /// back from the player and falling until it lands (<see cref="MobStore.Flight"/>,
    /// <see cref="MobKindSettings.StunKnockMinMeters"/>), then standing; a new hit starts the time again; then it draws
    /// a wander action. A hit never harms it. The skeletons' and zombies' field players
    /// (<see cref="MobStore.Role"/>) play as two teams: their team brain (<see cref="SoccerTeams.Step"/>)
    /// sends one per team after the ball to dribble, pass or shoot, and the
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
        if (kinds != null)
            SoccerCelebration.Step(store, dt); // the goal's clock, and the celebrations cut once the kick-off can be taken
        for (int i = 0; i < count; i++)
        {
            MobKindSettings? kindSettings = kinds?[(int)kind[i]];
            MobBrainSettings settings = single ?? kindSettings!.Brain;
            // Hit by the player: its body as it stood (lifted in a flight), before this step resets the lift.
            bool hit = attacked && kindSettings!.StunSeconds > 0f && store.Id[i] != store.Soccer.HumanId && senses.Attack.Hits(MobBody.Of(store, i, kindSettings, position[i]));
            float lifted = store.Lift[i]; // last step's: a struck one's flight, or a goalie's jump
            desired[i] = Vector2.Zero;
            store.Lift[i] = 0f;
            if (cooldown[i] > 0f)
                cooldown[i] = Mathf.Max(0f, cooldown[i] - dt);
            store.SlideCooldown[i] = MathF.Max(0f, store.SlideCooldown[i] - dt);
            if (action[i] != MobAction.Stunned)
                store.SlideImmune[i] = MathF.Max(0f, store.SlideImmune[i] - dt);
            // An action begun here starts now and advances from the next step, like any action that begins.
            float toPlayer = kindSettings != null ? position[i].DistanceSquaredTo(player) : float.PositiveInfinity;
            float hopRadius = kindSettings?.StartleRadius ?? 0f;
            if (hit)
            {
                // Stunned, whatever it did (a stun restarts), and knocked back from the player: from the
                // ground, or in the air (flying from a hit, a goalie's jump) from where it is.
                Begin(store, i, MobAction.Stunned, kindSettings!.StunSeconds);
                store.SlideImmune[i] = MathF.Max(0f, store.Soccer.Settings.SlideImmunitySeconds);
                Knock(store, i, kindSettings, senses.Player, senses.PlayerVelocity, lifted, dt);
                events?.Add(MobEvent.Of(store, i, MobEventKind.Stunned));
                continue;
            }
            if (kindSettings != null && action[i] is not (MobAction.Stunned or MobAction.Slide)
                && store.Id[i] == store.Soccer.HumanId)
            {
                SoccerHuman.Step(store, i, senses, dt, events);
                continue;
            }
            if (kindSettings != null && SoccerRestart.IsTaker(store, i) && store.Soccer.Restart.Kind != SoccerRestartKind.Centre
                && action[i] is not (MobAction.Stunned or MobAction.Slide))
            {
                SoccerRestart.DriveTaker(store, i, senses, dt, events);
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
                            if (action[i] is not (MobAction.Clear or MobAction.Stunned or MobAction.Guard))
                                Begin(store, i, MobAction.Guard, 0f);
                            // Holding the ball it caught: it stands, then punts (a stunned one drops it, Pumpkins).
                            if (action[i] != MobAction.Stunned && MobGoalie.Holds(store, i))
                            {
                                MobGoalie.Hold(store, i, senses, lifted, dt, events);
                                continue;
                            }
                        }
                        else if (ReturnToField(store, i, kindSettings, senses, lifted, dt))
                            continue;
                        hopRadius = 0f; // they never hop
                        break;
                    case MobKind.Mummy:
                        if (KeepOffPitch(store, i, kindSettings, senses, lifted, dt))
                            continue;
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
            // After a goal a player stands for its celebration (jumping jacks or its head hung, played by the rig), then plays on.
            if (kindSettings != null && action[i] is (MobAction.Play or MobAction.Guard or MobAction.Chase or MobAction.Dribble) && lifted == 0f && !Swinging(store, i)
                && SoccerCelebration.Holds(store, i))
            {
                target[i] = heading[i];
                continue;
            }
            if (jumped && toPlayer < hopRadius * hopRadius && CanStartle(store, i))
            {
                Begin(store, i, MobAction.Startled, Mathf.Max(0f, kindSettings!.HopSeconds));
                continue;
            }
            // A swing whose job ended before it played out (a restart's kick: the restart ends at the contact) plays out
            // here, or the player would stay mid-swing, unable to take a job, for good.
            if (Swinging(store, i) && action[i] is MobAction.Play or MobAction.Guard)
                SoccerKick.Step(store, i, -1, position[i], false, 0f, store.Soccer.Settings, dt, null);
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
                case MobAction.Clear:
                    done = kindSettings == null || !MobGoalie.Clear(store, i, kindSettings, senses, dt, events);
                    if (store.Goal[i] >= 0 && senses.Field is PlayingField goalField)
                        MobGoalie.Keep(store, i, goalField, senses.WorldOffset, MobGoalie.ZoneMargin);
                    break;
                case MobAction.Slide:
                    if (store.Left[i] == 0f)
                        events?.Add(MobEvent.Of(store, i, MobEventKind.Slid)); // its first step: the slide's sound
                    done = !SoccerSlide.Move(store, i, dt);
                    break;
                case MobAction.Chase:
                    done = !SoccerDribble.Chase(store, i, senses, dt);
                    break;
                case MobAction.Dribble:
                    done = !SoccerDribble.Dribble(store, i, senses, dt, events);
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
            MobGoalie.ChooseClearances(store, senses);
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
        if (!returning && (lifted > 0f || !Overridable(store, i)))
            return false;
        if (!returning)
            Begin(store, i, MobAction.Return, 0f);
        WalkToward(store, i, kind, field.Centre - world, dt);
        return true;
    }

    // Mob i, on a Return, turns toward `way` (XZ) and walks it, slowed while it is still turning.
    private static void WalkToward(MobStore store, int i, MobKindSettings kind, Vector2 way, float dt)
    {
        store.TargetHeading[i] = HeadingTo(way, store.Heading[i]);
        store.Heading[i] = TurnToward(store.Heading[i], store.TargetHeading[i], Mathf.DegToRad(kind.Brain.TurnRateDegrees) * dt);
        Vector2 forward = Forward(store.Heading[i]);
        float alignment = MathF.Max(0f, forward.Dot(way.Normalized()));
        store.Desired[i] = forward * (MathF.Max(0f, kind.Brain.WalkSpeed) * dt * alignment);
    }

    /// <summary>
    /// The mummy's rule about the pitch (<see cref="PitchAvoid"/>): too near the field, or on it, it walks away from it
    /// (<see cref="MobAction.Return"/>: from the centre while on the field, else from the nearest point of it); too far out, it
    /// walks back to the field's centre. Free to take a job only (<see cref="Overridable"/>, not mid-flight). Returns whether it
    /// walks for this step. Without a field it does nothing.
    /// </summary>
    private static bool KeepOffPitch(MobStore store, int i, MobKindSettings kind, in MobSenses senses, float lifted, float dt)
    {
        bool returning = store.Action[i] == MobAction.Return;
        if (senses.Field is not PlayingField field)
        {
            if (returning)
                DrawNext(store, i, kind);
            return false;
        }
        Vector2 world = store.Position[i] + senses.WorldOffset;
        bool near = field.Contains(world, -(PitchAvoid + (returning ? PitchAvoidExtra : 0f)));
        bool far = !field.Contains(world, -(PitchRange - (returning ? PitchRangeInset : 0f)));
        if (!near && !far)
        {
            if (returning)
                DrawNext(store, i, kind);
            return false;
        }
        if (!returning && (lifted > 0f || !Overridable(store, i)))
            return false;
        if (!returning)
            Begin(store, i, MobAction.Return, 0f);
        Vector2 way = far ? field.Centre - world : field.Contains(world) ? world - field.Centre : world - field.Nearest(world);
        if (way.LengthSquared() < 1e-8f)
            way = Vector2.Right;
        WalkToward(store, i, kind, way, dt);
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
    /// hit does (<see cref="MobAction.Stunned"/>): a pumpkin flying into it at
    /// <paramref name="velocity"/> (XZ, m/s) from <paramref name="from"/> (scene XZ) knocks it back away
    /// from there, farther by its speed towards it (<see cref="MobKindSettings.StunKnockPerSpeed"/>).
    /// The next <see cref="Decide(MobStore, MobKindSettings[], in MobSenses, float)"/> flies it. Not a kind
    /// without a stun (<see cref="MobKindSettings.StunSeconds"/> 0), already stunned or protected during
    /// recovery, nor a goalie (it blocks shots,
    /// <see cref="MobGoalie"/>): false.
    /// </summary>
    public static bool StunFrom(MobStore store, int i, MobKindSettings kind, Vector2 from, Vector2 velocity)
    {
        // The human's figure is never stunned (the user's call, 2026-11-05).
        if (!(kind.StunSeconds > 0f) || store.Goal[i] >= 0 || store.Action[i] == MobAction.Stunned || store.SlideImmune[i] > 0f
            || store.Id[i] == store.Soccer.HumanId)
            return false;
        Begin(store, i, MobAction.Stunned, kind.StunSeconds);
        store.SlideImmune[i] = MathF.Max(0f, store.Soccer.Settings.SlideImmunitySeconds);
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
        SoccerKick.Cancel(store, i);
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

    /// <summary>Free to take a new job: grounded, without a reaction or a swing in progress.</summary>
    public static bool Overridable(MobStore store, int i) =>
        store.Action[i] is not (MobAction.Stunned or MobAction.Startled or MobAction.Return or MobAction.Slide)
        && store.Lift[i] == 0f && store.Flight[i] == Vector3.Zero && !Swinging(store, i) && store.Jump[i] <= 0f;

    /// <summary>Whether mob <paramref name="i"/> swings its leg at its ball now (<see cref="MobAction.Clear"/>, <see cref="MobStore.SwingLeft"/>).</summary>
    public static bool Swinging(MobStore store, int i) => store.SwingLeft[i] > 0f;

    /// <summary>Seconds into mob <paramref name="i"/>'s swing (its whole length once it is over).</summary>
    public static float SwingTime(MobStore store, int i) => store.SwingLength[i] - store.SwingLeft[i];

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
        SoccerKick.Cancel(store, i);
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
