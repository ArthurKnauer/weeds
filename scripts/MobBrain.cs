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
/// and the mob turns next (a mummy bonks and gets dizzy first); a chase goes on (the boulders slide it along). What the mobs know of the player comes in as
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
    /// A hugging zombie lets go this far (m) beyond its <see cref="MobKindSettings.HugRadius"/>,
    /// so a player on the rim doesn't flip it between hugging and chasing every frame.
    /// </summary>
    public const float HugLetGo = 0.5f;

    /// <summary>
    /// A creeping tree lets go this far (m) beyond its <see cref="MobKindSettings.CreepRadius"/>,
    /// so a player on the rim doesn't flip it between creeping and wandering every frame.
    /// </summary>
    public const float CreepLetGo = 1f;

    /// <summary>
    /// Advances every mob's action by <paramref name="dt"/> seconds and writes
    /// each one's wanted step into <see cref="MobStore.Desired"/> (zero unless
    /// it walks), each mob by its kind's settings (<paramref name="kinds"/>,
    /// indexed by <see cref="MobKind"/>, e.g. <see cref="MobKindSettings.Defaults"/>)
    /// and what it senses of the player (<paramref name="senses"/>): a player
    /// jump within a kind's <see cref="MobKindSettings.StartleRadius"/> makes
    /// each mob that <see cref="CanStartle"/> hop once (<see cref="MobAction.Startled"/>),
    /// whatever it was doing; afterwards it draws its next action as usual.
    /// Kind rules (a <c>switch</c> on the kind): what the skeleton goes for (a ball, copying the
    /// player within its <see cref="MobKindSettings.MimicRadius"/>, wandering) is chosen at the end of
    /// the step by its utility (<see cref="MobUtility"/>); copying (<see cref="MobAction.Mimic"/>), it
    /// plays the player's moves late, a jump too, and doesn't hop at one. The zombie
    /// chases a player it sees (<see cref="SeesPlayer"/>, <see cref="MobAction.Chase"/>) slower
    /// than the player walks, gives up after a while (<see cref="MobAction.Confused"/>) and
    /// then ignores the player (<see cref="MobStore.Cooldown"/>); within its
    /// <see cref="MobKindSettings.HugRadius"/> it hugs (<see cref="MobAction.Hug"/>). These come
    /// after the startle, so a jump still makes a chasing or hugging zombie hop. The mummy
    /// walks long and turns little (its wander brain) and naps now and then (<see cref="MobAction.Nap"/>,
    /// <see cref="MobKindSettings.NapWeight"/>); the player within its <see cref="MobKindSettings.WakeRadius"/>
    /// wakes a napping mummy (<see cref="MobAction.Woken"/>: it jumps up and walks away from the
    /// player), which goes before the startle: a jump farther off doesn't stir it. Its bonk on a
    /// boulder comes from <see cref="Resolve(MobStore, int, Vector2, MobKindSettings)"/>. The tree
    /// freezes exactly while <see cref="Watched"/> (first, so no rule moves it, at any distance), and
    /// unwatched within its <see cref="MobKindSettings.CreepRadius"/> creeps towards the player
    /// (<see cref="MobAction.Creep"/>), stopping <see cref="MobKindSettings.CreepStopDistance"/> away;
    /// farther off it wanders. It never hops. Before all of these, the player's attack
    /// (<see cref="MobSenses.Attack"/>) stuns every mob of a kind with a
    /// <see cref="MobKindSettings.StunSeconds"/> (the skeleton) whose body (<see cref="MobBody.Of"/>) it
    /// meets: <see cref="MobAction.Stunned"/>, on a timer, no turn or copy and no hop at a jump, knocked
    /// back from the player and falling until it lands (<see cref="MobStore.Flight"/>,
    /// <see cref="MobKindSettings.StunKnockMinMeters"/>), then standing; a new hit starts the time again; then it draws
    /// a wander action (and copies again if the player is near). A hit never harms it. A skeleton the pumpkin planner
    /// sent (<see cref="MobAction.Kick"/>, <see cref="MobUtility.Choose(MobStore, MobKindSettings[], in MobSenses)"/>) runs behind its pumpkin and kicks
    /// it (<see cref="Kick"/>); the player near doesn't turn it to copying. Before the attack even, the player coming down on the skull of a mob of a
    /// kind with a <see cref="MobKindSettings.SquashedSeconds"/> (the skeleton; <see cref="Stomped"/>)
    /// squashes it, stunned or not: <see cref="MobAction.Squashed"/>, flat and deaf to everything until
    /// its time is up (<see cref="Gone"/>), when the spawner removes it. After the step, a mirroring
    /// skeleton standing still in front of the player plays short acts (<see cref="MobActs.Step"/>).
    /// Turns happen here, at most the turn rate · dt per step.
    /// dt ≤ 0 (time stopped) changes nothing but the wanted steps, all zero.
    /// Returns how many mobs the player squashed in this step (the player bounces off them).
    /// </summary>
    public static int Decide(MobStore store, MobKindSettings[] kinds, in MobSenses senses, float dt) => Decide(store, kinds, senses, dt, null);

    /// <summary>
    /// <see cref="Decide(MobStore, MobKindSettings[], in MobSenses, float)"/>, adding to
    /// <paramref name="events"/> (when given) each stun and squash it began
    /// (<see cref="MobEventKind.Stunned"/>, <see cref="MobEventKind.Squashed"/>).
    /// </summary>
    public static int Decide(MobStore store, MobKindSettings[] kinds, in MobSenses senses, float dt, List<MobEvent>? events)
    {
        if (kinds.Length < MobKinds.Count)
            throw new ArgumentException($"{kinds.Length} kind settings for {MobKinds.Count} kinds", nameof(kinds));
        return Decide(store, null, kinds, senses, dt, events);
    }

    /// <summary>
    /// Whether the player's landing squashes a mob with <paramref name="body"/> (<see cref="MobBody.Of"/>):
    /// its feet came down (<see cref="MobSenses.PlayerFall"/> above 0, in the air) from the body's top or
    /// above to below it, within the two radii (XZ, closer than <see cref="MobBody.Radius"/> +
    /// <see cref="MobSenses.PlayerRadius"/>). Walking into it, rising past its head or a jump that
    /// peaks below its top never crosses the top coming down.
    /// </summary>
    public static bool Stomped(in MobBody body, in MobSenses senses)
    {
        float fall = senses.PlayerFall, feet = senses.PlayerFeet;
        if (!(fall > 0f) || !(feet < body.Top) || feet + fall < body.Top)
            return false;
        float reach = body.Radius + senses.PlayerRadius;
        return senses.Player.DistanceSquaredTo(body.Centre) < reach * reach;
    }

    /// <summary>
    /// Whether mob <paramref name="i"/>'s time is up: squashed (<see cref="MobAction.Squashed"/>) for its
    /// kind's <see cref="MobKindSettings.SquashedSeconds"/>. The spawner removes it
    /// (<see cref="MobSpawning.Respawn"/>) and puts a new one out of sight.
    /// </summary>
    public static bool Gone(MobStore store, int i) => store.Action[i] == MobAction.Squashed && store.Left[i] <= 0f;

    /// <summary>
    /// <see cref="Decide(MobStore, MobKindSettings[], in MobSenses, float)"/> with one wander
    /// brain for every mob, whatever its kind, and no senses: the wander table only.
    /// </summary>
    public static void Decide(MobStore store, MobBrainSettings settings, float dt) => Decide(store, settings, null, default, dt, null);

    /// <summary>
    /// Whether mob <paramref name="i"/> can be startled now: not while it hops
    /// already (one hop per jump, the mummy's wake-up jump too) or naps (the mummy: it
    /// wakes only when the player comes within its
    /// <see cref="MobKindSettings.WakeRadius"/>, jumping or not). A chasing, hugging or confused
    /// zombie hops (a hop ends its chase; it may see the player and start a new one
    /// afterwards), and so does a dizzy mummy (the hop ends its dizziness).
    /// </summary>
    public static bool CanStartle(MobStore store, int i) => store.Action[i] switch
    {
        MobAction.Startled or MobAction.Nap or MobAction.Woken or MobAction.Stunned or MobAction.Squashed => false,
        _ => true,
    };

    // Each mob by `single`, or when that is null by its kind's settings in `kinds` (and only then with
    // senses). Returns how many mobs the player squashed; adds the stuns and squashes to `events` (when given).
    private static int Decide(MobStore store, MobBrainSettings? single, MobKindSettings[]? kinds, in MobSenses senses, float dt,
        List<MobEvent>? events)
    {
        int count = store.Count;
        Vector2[] desired = store.Desired;
        if (dt <= 0f)
        {
            Array.Clear(desired, 0, count);
            return 0;
        }
        float[] heading = store.Heading, left = store.Left, target = store.TargetHeading, cooldown = store.Cooldown;
        Vector2[] position = store.Position;
        MobAction[] action = store.Action;
        MobKind[] kind = store.Kind;
        bool jumped = kinds != null && senses.Jumped;
        bool attacked = kinds != null && senses.Attack.Radius > 0f;
        bool falling = kinds != null && senses.PlayerFall > 0f;
        Vector2 player = senses.Player;
        int squashed = 0;
        for (int i = 0; i < count; i++)
        {
            MobKindSettings? kindSettings = kinds?[(int)kind[i]];
            MobBrainSettings settings = single ?? kindSettings!.Brain;
            // Landed on or hit by the player: its body as it stood (lifted by a copied jump), before this
            // step resets the lift. A squashed one has no body and nothing reaches it.
            bool flat = action[i] == MobAction.Squashed;
            // (The XZ test first, so a jump doesn't build a body for every far skeleton.)
            bool squashable = !flat && falling && kindSettings!.SquashedSeconds > 0f
                && position[i].DistanceSquaredTo(player) < (kindSettings.Radius + senses.PlayerRadius) * (kindSettings.Radius + senses.PlayerRadius);
            bool stunnable = !flat && attacked && kindSettings!.StunSeconds > 0f;
            MobBody body = squashable || stunnable ? MobBody.Of(store, i, kindSettings!, position[i]) : default;
            bool stomped = squashable && Stomped(body, senses);
            bool hit = stunnable && senses.Attack.Hits(body);
            float lifted = store.Lift[i]; // last step's: a copied jump's, or a struck one's flight
            desired[i] = Vector2.Zero;
            store.Lift[i] = 0f;
            store.Anticipation[i] = 0f;
            if (cooldown[i] > 0f)
                cooldown[i] = Mathf.Max(0f, cooldown[i] - dt);
            if (flat)
            {
                // Flat on the ground until its time is up (Gone): no step, turn, lift or copy; never another action.
                left[i] = Mathf.Max(0f, left[i] - dt);
                continue;
            }
            // An action begun here starts now and advances from the next step, like any action that begins.
            if (stomped)
            {
                // Squashed, whatever it did (a stun too, in flight too): broken apart at once, from the ground.
                Begin(store, i, MobAction.Squashed, kindSettings!.SquashedSeconds);
                store.Flight[i] = Vector3.Zero;
                events?.Add(MobEvent.Of(store, i, MobEventKind.Squashed));
                squashed++;
                continue;
            }
            float toPlayer = kindSettings != null ? position[i].DistanceSquaredTo(player) : float.PositiveInfinity;
            float hopRadius = kindSettings?.StartleRadius ?? 0f;
            if (hit)
            {
                // Stunned, whatever it did (a stun restarts), copying nothing, and knocked back from the
                // player: from the ground, or in the air (a copied jump, or flying from a hit) from where it is.
                Begin(store, i, MobAction.Stunned, kindSettings!.StunSeconds);
                Knock(store, i, kindSettings, senses.Player, senses.PlayerVelocity, lifted, dt);
                events?.Add(MobEvent.Of(store, i, MobEventKind.Stunned));
                continue;
            }
            if (kindSettings != null)
            {
                switch (kind[i])
                {
                    case MobKind.Skeleton:
                        // It doesn't hop at a jump: a copying one plays the jump itself, late (Echo).
                        hopRadius = 0f;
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
                    case MobKind.Tree:
                        // Watched, it freezes exactly: whatever it does (a walk too) waits, and nothing changes.
                        if (Watched(store, i, kindSettings, senses))
                            continue;
                        if (action[i] != MobAction.Creep && toPlayer < kindSettings.CreepRadius * kindSettings.CreepRadius)
                        {
                            Begin(store, i, MobAction.Creep, 0f);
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
            if (kindSettings != null && kind[i] == MobKind.Zombie && ZombieNotices(store, i, kindSettings, senses, toPlayer))
                continue;
            bool done;
            switch (action[i])
            {
                case MobAction.Mimic:
                    // Faces the player (turning at the mimic turn rate) and plays its inputs late with its own
                    // body: a crouch as an eased squash (Left), sideways steps mirrored, jumps (Echo). Begun and
                    // ended by the choice (MobUtility.Choose), not here.
                    done = kindSettings == null;
                    if (done)
                        break;
                    target[i] = HeadingTo(player - position[i], heading[i]);
                    heading[i] = TurnToward(heading[i], target[i], Mathf.DegToRad(Mathf.Max(0f, kindSettings!.MimicTurnRateDegrees)) * dt);
                    bool crouching = senses.Crouching;
                    if (senses.Echo != null)
                        crouching = Echo(store, i, kindSettings, senses, lifted, dt);
                    float squash = crouching ? kindSettings.MimicSquash : 0f;
                    left[i] = Mathf.MoveToward(left[i], squash, Mathf.Max(0f, kindSettings.MimicSquashRate) * dt);
                    break;
                case MobAction.Chase:
                    // After the player, until it gives up: then confused, and deaf to the player for a while.
                    done = kindSettings == null;
                    if (done)
                        break;
                    left[i] -= dt;
                    if (left[i] <= 0f)
                    {
                        Begin(store, i, MobAction.Confused, RangeOf(ref store.Rng[i], kindSettings!.ConfusedMinSeconds, kindSettings.ConfusedMaxSeconds));
                        cooldown[i] = Mathf.Max(0f, kindSettings.IgnoreSeconds);
                        break;
                    }
                    Vector2 toward = player - position[i];
                    target[i] = HeadingTo(toward, heading[i]);
                    heading[i] = TurnToward(heading[i], target[i], Mathf.DegToRad(Mathf.Max(0f, kindSettings!.ChaseTurnRateDegrees)) * dt);
                    // Not into the player: it stops where the bodies touch (the hug starts before that).
                    float reach = Mathf.Max(0f, toward.Length() - kindSettings.Radius - senses.PlayerRadius);
                    desired[i] = Forward(heading[i]) * Mathf.Min(Mathf.Max(0f, kindSettings.ChaseSpeed) * dt, reach);
                    break;
                case MobAction.Creep:
                    // Unwatched (watched trees don't get here): face the player and move straight at it, up to the stop distance.
                    float creepLetGo = kindSettings == null ? -1f : kindSettings.CreepRadius + CreepLetGo;
                    done = toPlayer > creepLetGo * creepLetGo || kindSettings == null;
                    if (done)
                        break;
                    Vector2 toPlayerStep = player - position[i];
                    target[i] = HeadingTo(toPlayerStep, heading[i]);
                    heading[i] = TurnToward(heading[i], target[i], Mathf.DegToRad(Mathf.Max(0f, kindSettings!.CreepTurnRateDegrees)) * dt);
                    float distance = Mathf.Sqrt(toPlayer);
                    float gap = distance - Mathf.Max(0f, kindSettings.CreepStopDistance);
                    // Straight along the line to the player, so it never gets closer than the stop distance.
                    if (gap > 0f)
                        desired[i] = toPlayerStep / distance * Mathf.Min(Mathf.Max(0f, kindSettings.CreepSpeed) * dt, gap);
                    break;
                case MobAction.Hug:
                    // Stands facing the player, bumping (Left: the time into the bump), until the player leaves.
                    float release = kindSettings == null ? -1f : kindSettings.HugRadius + HugLetGo;
                    done = toPlayer > release * release || kindSettings == null;
                    if (done)
                        break;
                    target[i] = HeadingTo(player - position[i], heading[i]);
                    heading[i] = TurnToward(heading[i], target[i], Mathf.DegToRad(Mathf.Max(0f, kindSettings!.ChaseTurnRateDegrees)) * dt);
                    left[i] += dt;
                    if (kindSettings.HugBumpHz > 0f)
                        left[i] %= 1f / kindSettings.HugBumpHz; // keeps the phase, not a growing time
                    break;
                case MobAction.Confused:
                    // A slow spin of the heading itself (no snap back at the end); the wobble is the pose's.
                    heading[i] = WrapAngle(heading[i] + Mathf.DegToRad(kindSettings?.ConfusedSpinDegrees ?? 0f) * dt);
                    target[i] = heading[i];
                    left[i] -= dt;
                    done = left[i] <= 0f;
                    break;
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
                        // A new heading away from the boulder: the half-plane behind the heading it bonked on.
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
                    done = kindSettings == null || Kick(store, i, kindSettings, senses, dt, events);
                    break;
                case MobAction.Stunned:
                    // No turn or copy; knocked back it flies on until it lands, then it stands.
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
            if (done)
            {
                MobAction next = NextAction(ref store.Rng[i], settings, kindSettings?.NapWeight ?? 0f);
                if (next == MobAction.Nap)
                    BeginNap(store, i, kindSettings!);
                else
                    Begin(store, i, next, settings);
            }
        }
        // What each skeleton goes for next (a ball, the player, a wander), on what this step did: it
        // begins now and advances from the next step. Then the acts, on that (a copied move or a stun
        // cuts one off).
        if (kinds != null)
        {
            MobUtility.Choose(store, kinds, senses);
            MobActs.Step(store, kinds, senses, dt);
        }
        return squashed;
    }

    /// <summary>
    /// Stores where mob <paramref name="i"/> ended up (scene XZ) after the
    /// caller moved it by its wanted step. If it walks and got more than
    /// <see cref="BlockTolerance"/> short of that step (measured along it), its
    /// walk ends and it turns next. Other actions that move (a zombie's chase) go on.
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
            Begin(store, i, MobAction.Dizzy, 0f); // keeps the heading it bonked on as the target
            store.Cooldown[i] = Mathf.Max(0f, kind.BonkSeconds) + RangeOf(ref store.Rng[i], kind.DizzyMinSeconds, kind.DizzyMaxSeconds);
            store.Position[i] = actual;
            return;
        }
        Resolve(store, i, actual, kind.Brain);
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

    /// <summary>
    /// Whether a mob at <paramref name="position"/> facing <paramref name="heading"/> sees the player,
    /// by <paramref name="kind"/>'s sight: within <see cref="MobKindSettings.SightRadius"/>
    /// (<see cref="MobKindSettings.CrouchSightRadius"/> while the player crouches) and no more than
    /// <see cref="MobKindSettings.SightHalfAngleDegrees"/> off its front. Level, no occlusion; a
    /// player on the mob's spot counts as seen.
    /// </summary>
    public static bool SeesPlayer(in MobSenses senses, Vector2 position, float heading, MobKindSettings kind)
    {
        Vector2 to = senses.Player - position;
        float range = senses.Crouching ? kind.CrouchSightRadius : kind.SightRadius;
        float distanceSquared = to.LengthSquared();
        if (distanceSquared >= range * range)
            return false;
        if (distanceSquared == 0f)
            return true;
        float cosHalf = Mathf.Cos(Mathf.DegToRad(Math.Clamp(kind.SightHalfAngleDegrees, 0f, 180f)));
        return to.Dot(Forward(heading)) >= cosHalf * Mathf.Sqrt(distanceSquared);
    }

    /// <summary>
    /// Whether mob <paramref name="i"/> may be in view by <paramref name="kind"/>'s visual size, not its
    /// collision radius: the sphere of <see cref="MobKindSettings.WatchRadius"/> about the middle of its
    /// height above its ground (<see cref="MobStore.GroundHeight"/>), within
    /// <see cref="MobKindSettings.WatchDistance"/> of the camera
    /// (<see cref="MobSenses.IsWatched(in MobSenses, Vector3, float, float)"/>, pitch included).
    /// </summary>
    public static bool Watched(MobStore store, int i, MobKindSettings kind, in MobSenses senses)
    {
        Vector2 p = store.Position[i];
        var centre = new Vector3(p.X, store.GroundHeight[i] + kind.Height / 2f, p.Y);
        return MobSenses.IsWatched(senses, centre, kind.WatchRadius, kind.WatchDistance);
    }

    /// <summary>The heading that faces <paramref name="to"/> (XZ), or <paramref name="fallback"/> for a zero vector.</summary>
    public static float HeadingTo(Vector2 to, float fallback) => to == Vector2.Zero ? fallback : Mathf.Atan2(to.X, to.Y);

    /// <summary>The XZ direction heading <paramref name="heading"/> faces: (sin h, cos h).</summary>
    public static Vector2 Forward(float heading) => new(Mathf.Sin(heading), Mathf.Cos(heading));

    /// <summary>
    /// A copying skeleton plays the player's inputs (<see cref="MobSenses.Echo"/>) its own delay late
    /// (<see cref="MobStore.EchoDelay"/>) with its own body, as the player's inputs drive the player:
    /// the strafe input mirrored (the player's right is its left, so facing the player it moves like
    /// a mirror image), plus its own walk to keep its distance (<see cref="Approach"/>), eases its velocity (<see cref="MobStore.MimicVelocity"/>) toward a sideways step
    /// at <see cref="MobKindSettings.MimicWalkSpeed"/> (<see cref="MobKindSettings.MimicCrouchSpeed"/>
    /// while the player crouches), more slowly in the air. A jump press, played another
    /// <see cref="MobKindSettings.AnticipationSeconds"/> later after crouching for it over that time
    /// (<see cref="MobStore.Anticipation"/>, 0 … 1), takes it off at <see cref="MobKindSettings.MimicJumpVelocity"/>
    /// if it stands (<paramref name="lifted"/>, last step's lift, is 0); in the air it flies on
    /// (<see cref="MobStore.Flight"/>) until it lands, whatever the player does. Writes its wanted step
    /// and lift; returns whether the player held crouch at the delayed moment.
    /// </summary>
    public static bool Echo(MobStore store, int i, MobKindSettings kind, in MobSenses senses, float lifted, float dt)
    {
        PlayerEcho echo = senses.Echo!;
        double then = senses.Time - Mathf.Lerp(kind.EchoDelayMinSeconds, kind.EchoDelayMaxSeconds, store.EchoDelay[i]);
        EchoSample input = echo.At(then);
        bool airborne = lifted > 0f;

        float speed = Mathf.Max(0f, input.Crouching ? kind.MimicCrouchSpeed : kind.MimicWalkSpeed);
        Vector2 wish = Right(store.Heading[i]) * (-input.Strafe * speed) + Approach(store, i, kind, senses.Player);
        float acceleration = Mathf.Max(0f, airborne ? kind.MimicAirAcceleration : kind.MimicAcceleration);
        Vector2 velocity = store.MimicVelocity[i].Lerp(wish, 1f - Mathf.Exp(-acceleration * dt));
        store.MimicVelocity[i] = velocity;

        if (airborne)
            Fly(store, i, lifted, dt);
        else
        {
            // Pressed an anticipation before the delayed moment: it takes off in this step. Pressed since: it crouches for it.
            float anticipation = Mathf.Max(0f, kind.AnticipationSeconds);
            double jumpAt = then - anticipation;
            if (!double.IsPositiveInfinity(echo.NextJump(jumpAt - dt, jumpAt)))
            {
                store.Flight[i] = new Vector3(0f, Mathf.Max(0f, kind.MimicJumpVelocity), 0f);
                Fly(store, i, 0f, dt);
            }
            else if (anticipation > 0f)
            {
                double press = echo.NextJump(jumpAt, then);
                if (!double.IsPositiveInfinity(press))
                    store.Anticipation[i] = (float)((then - press) / anticipation);
            }
        }
        store.Desired[i] = velocity * dt; // its own step, not the flight's (which has none sideways)
        return input.Crouching;
    }

    /// <summary>
    /// A copying skeleton's own walk toward or away from the player (XZ, m/s), to keep between its
    /// nearest and farthest distance (<see cref="MobStore.MimicSpacing"/> in its kind's ranges): at
    /// <see cref="MobKindSettings.MimicWalkSpeed"/> a metre or more outside them, slowing to nothing
    /// at their edge; nothing between them.
    /// </summary>
    public static Vector2 Approach(MobStore store, int i, MobKindSettings kind, Vector2 player)
    {
        Vector2 to = player - store.Position[i];
        float distance = to.Length();
        if (distance < 1e-4f)
            return Vector2.Zero;
        Vector2 spacing = store.MimicSpacing[i];
        float near = Mathf.Lerp(kind.MimicNearMinMeters, kind.MimicNearMaxMeters, spacing.X);
        float far = Mathf.Max(near, Mathf.Lerp(kind.MimicFarMinMeters, kind.MimicFarMaxMeters, spacing.Y));
        float toward = Mathf.Clamp(distance - far, 0f, 1f) - Mathf.Clamp(near - distance, 0f, 1f);
        return to / distance * (toward * Mathf.Max(0f, kind.MimicWalkSpeed));
    }

    /// <summary>The XZ direction to the right of a body facing heading <paramref name="heading"/>: (−cos h, sin h).</summary>
    public static Vector2 Right(float heading) => new(-Mathf.Cos(heading), Mathf.Sin(heading));

    /// <summary>How fast (m/s²) a mob struck in the air falls: as the player did until its platformer jump (<see cref="PlayerJump"/>, 2026-11-03).</summary>
    public const float Gravity = 15f;

    /// <summary>
    /// One step of mob <paramref name="i"/>'s flight (<see cref="MobStore.Flight"/>) from
    /// <paramref name="lifted"/> m up: it falls at <see cref="Gravity"/> and steps by its flight; once it
    /// is down it lands (no lift, no flight, no step).
    /// </summary>
    /// <summary>
    /// Knocks struck mob <paramref name="i"/> back from the player (<see cref="MobStore.Flight"/>), from
    /// <paramref name="lifted"/> m up: up at <see cref="MobKindSettings.StunKnockLift"/>, and away fast
    /// enough to land <see cref="MobKindSettings.StunKnockMinMeters"/> … <see cref="MobKindSettings.StunKnockMaxMeters"/>
    /// (drawn from its stream) plus <see cref="MobKindSettings.StunKnockPerSpeed"/> times the player's
    /// velocity towards it from where it was hit, at least where it stood. No lift and on the ground: it stands.
    /// </summary>
    /// <summary>
    /// Stuns mob <paramref name="i"/> of <paramref name="kind"/> from outside the step, as the player's
    /// hit does (<see cref="MobAction.Stunned"/>, a stun restarts): a pumpkin flying into it at
    /// <paramref name="velocity"/> (XZ, m/s) from <paramref name="from"/> (scene XZ) knocks it back away
    /// from there, farther by its speed towards it (<see cref="MobKindSettings.StunKnockPerSpeed"/>).
    /// The next <see cref="Decide(MobStore, MobKindSettings[], in MobSenses, float)"/> flies it. Not a
    /// squashed one, nor a kind without a stun (<see cref="MobKindSettings.StunSeconds"/> 0): false.
    /// </summary>
    public static bool StunFrom(MobStore store, int i, MobKindSettings kind, Vector2 from, Vector2 velocity)
    {
        if (store.Action[i] == MobAction.Squashed || !(kind.StunSeconds > 0f))
            return false;
        Begin(store, i, MobAction.Stunned, kind.StunSeconds);
        Knock(store, i, kind, from, velocity, store.Lift[i], 0f);
        return true;
    }

    // Knocks mob i back from `origin` (scene XZ), farther by the pusher's `velocity` towards it.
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

    private static void Fly(MobStore store, int i, float lifted, float dt)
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
    /// there): standing on its heading.
    /// </summary>
    private static void Begin(MobStore store, int i, MobAction next, float left)
    {
        store.Action[i] = next;
        store.Left[i] = left;
        store.TargetHeading[i] = store.Heading[i];
    }

    /// <summary>
    /// The zombie's triggers, after the startle: a zombie that isn't ignoring the player
    /// (<see cref="MobStore.Cooldown"/>) and sees it, or one already chasing, hugs within
    /// <see cref="MobKindSettings.HugRadius"/>; one that sees it farther off starts a chase of
    /// a drawn length. Not while it hugs, is confused or hops. True when it began an action.
    /// </summary>
    private static bool ZombieNotices(MobStore store, int i, MobKindSettings zombie, in MobSenses senses, float toPlayer)
    {
        MobAction now = store.Action[i];
        if (now is MobAction.Hug or MobAction.Confused or MobAction.Startled or MobAction.Stunned)
            return false;
        bool chasing = now == MobAction.Chase;
        if (!chasing && (store.Cooldown[i] > 0f || !SeesPlayer(senses, store.Position[i], store.Heading[i], zombie)))
            return false;
        if (toPlayer < zombie.HugRadius * zombie.HugRadius)
        {
            Begin(store, i, MobAction.Hug, 0f);
            return true;
        }
        if (chasing)
            return false;
        Begin(store, i, MobAction.Chase, RangeOf(ref store.Rng[i], zombie.ChaseMinSeconds, zombie.ChaseMaxSeconds));
        return true;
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

    /// <summary>
    /// Starts mob <paramref name="i"/> copying the player at <paramref name="player"/> (scene XZ,
    /// <see cref="MobAction.Mimic"/>): no squash yet, its own sideways step at rest, turning to face it.
    /// </summary>
    public static void BeginMimic(MobStore store, int i, Vector2 player)
    {
        Begin(store, i, MobAction.Mimic, 0f);
        store.MimicVelocity[i] = Vector2.Zero;
        store.TargetHeading[i] = HeadingTo(player - store.Position[i], store.Heading[i]);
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
    public static Vector2 KickStand(Vector2 pumpkin, Vector2 aim, MobKindSettings kind, float heading, out Vector2 forward)
    {
        Vector2 toAim = aim - pumpkin;
        forward = toAim.LengthSquared() > 1e-8f ? toAim.Normalized() : Forward(heading);
        return pumpkin - forward * (kind.Radius + PumpkinKicks.Radius + KickGap);
    }

    // One step of mob i's kick: round to the far side of its pumpkin (KickSpot) at the kind's run speed,
    // going round it when near (so it doesn't walk through it), then facing the player it plays the kick
    // act, telling the contact, and goes after the ball again (a miss; the choice ends it once the ball is
    // thrown). True when it gives up (Cooldown run out before it got into place; the choice keeps that
    // from running out while the ball moves).
    private static bool Kick(MobStore store, int i, MobKindSettings kind, in MobSenses senses, float dt, List<MobEvent>? events)
    {
        Vector2 pumpkin = store.KickSpot[i], at = store.Position[i];
        Vector2 stand = KickStand(pumpkin, store.KickAim[i], kind, store.Heading[i], out Vector2 forward);
        float turn = Mathf.DegToRad(KickTurnRateDegrees) * dt;
        store.TargetHeading[i] = HeadingTo(forward, store.Heading[i]);
        if (store.Act[i] == MobAct.Kick)
        {
            // Playing the kick: facing the player still, the foot meeting the pumpkin at the contact share.
            store.Heading[i] = TurnToward(store.Heading[i], store.TargetHeading[i], turn);
            float contact = MobActs.KickContactShare * store.ActLength[i];
            bool before = MobActs.TimeIn(store, i) < contact;
            store.ActLeft[i] -= dt;
            if (before && MobActs.TimeIn(store, i) >= contact)
                events?.Add(MobEvent.Of(store, i, MobEventKind.Kicked) with
                {
                    Pumpkin = store.KickPumpkin[i], Mob = store.Id[i], Target = store.KickAimMob[i], Aim = store.KickAim[i],
                });
            if (store.ActLeft[i] <= 0f)
            {
                // Played out: it goes after the ball again. A kick that met it threw it, and the choice
                // ends this kick (MobUtility.Choose); a miss leaves it chasing until somebody kicks the ball.
                store.Act[i] = MobAct.None;
                store.ActLeft[i] = MobActs.NoGap;
            }
            return false;
        }
        if (store.Cooldown[i] <= 0f)
            return true;
        Vector2 to = KickWaypoint(at, pumpkin, stand, forward) - at;
        float distance = to.Length();
        if (distance > KickArrive)
        {
            store.Heading[i] = TurnToward(store.Heading[i], HeadingTo(to, store.Heading[i]), turn);
            store.Desired[i] = to / distance * Mathf.Min(Mathf.Max(0f, kind.KickRunSpeed) * dt, distance);
            return false;
        }
        // In place: turn to the player, then kick, once the ball will be low enough when the foot meets it.
        store.Heading[i] = TurnToward(store.Heading[i], store.TargetHeading[i], turn);
        if (store.Heading[i] == store.TargetHeading[i] && store.KickReady[i])
        {
            store.Act[i] = MobAct.Kick;
            store.ActLength[i] = Mathf.Max(0.1f, kind.KickSeconds);
            store.ActLeft[i] = store.ActLength[i];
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
