using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace Meadow;

/// <summary>
/// What a mob is (docs/spooky-mobs.md): each kind has its own mesh, settings
/// (<see cref="MobKindSettings"/>) and, from spooky-mobs task 4 on, its own
/// behaviour, a <c>switch</c> on <see cref="MobStore.Kind"/> in <see cref="MobBrain"/>.
/// The values index arrays per kind (<see cref="MobKindSettings.Defaults"/>,
/// <see cref="MobSpawnSettings.KindWeights"/>): keep them dense from 0.
/// </summary>
public enum MobKind : byte
{
    /// <summary>The copycat.</summary>
    Skeleton,
    /// <summary>The brain-seeker who never gets anywhere.</summary>
    Zombie,
    /// <summary>The sleepy one who walks in straight lines.</summary>
    Mummy,
    /// <summary>It only moves when you're not looking.</summary>
    Tree,
}

/// <summary>The kinds' count and names, as <c>--mob-kind=NAME</c> takes them.</summary>
public static class MobKinds
{
    /// <summary>How many kinds there are: the length of every array indexed by kind.</summary>
    public const int Count = 4;

    private static readonly string[] Names = ["skeleton", "zombie", "mummy", "tree"];

    /// <summary>The kind's name in lower case (<c>--mob-kind</c>, logs).</summary>
    public static string Name(MobKind kind) => Names[(int)kind];

    /// <summary>The kind called <paramref name="name"/>, ignoring case; false for anything else.</summary>
    public static bool TryParse(string name, out MobKind kind)
    {
        int k = Array.FindIndex(Names, n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));
        kind = (MobKind)Math.Max(0, k);
        return k >= 0;
    }
}

/// <summary>
/// The settings of one mob kind: its wander brain (walk speed, weights,
/// lengths, turns), its collision radius, its height and its startle hop. A class with
/// settable properties, like <see cref="MobBrainSettings"/>, so the tuning
/// panel can bind them; the brain and the node read them every step.
/// </summary>
public sealed class MobKindSettings
{
    public MobKind Kind { get; }
    /// <summary>The kind's wander brain; its <see cref="MobBrainSettings.WalkSpeed"/> is the kind's speed.</summary>
    public MobBrainSettings Brain { get; } = new();
    /// <summary>
    /// Collision radius (m) against the boulders (<see cref="IObstacles.Slide"/>), and, for a kind
    /// that <see cref="Collides"/>, against the other mobs and the player:
    /// the body or trunk, not the T-posed arms or the tree's overhanging branches.
    /// </summary>
    public float Radius { get; set; }
    /// <summary>
    /// Whether the kind's near mobs keep their bodies apart (from each other and from the
    /// player, <see cref="MobCollision"/>), each a capsule of <see cref="Radius"/> and
    /// <see cref="Height"/>; the player can't walk into them. Only the skeleton for now
    /// (docs/spooky-mobs.md, task 18): the others pass through each other and the player.
    /// </summary>
    public bool Collides { get; set; }
    /// <summary>Top of the head (the tree's crown) above the feet (m): the model's native height.</summary>
    public float Height { get; set; }
    /// <summary>
    /// A player jump closer than this (m) startles the mob into one hop
    /// (<see cref="MobAction.Startled"/>); 0 never (the tree).
    /// </summary>
    public float StartleRadius { get; set; } = 6f;
    /// <summary>How long the hop lasts (s) and how high it lifts the feet (m), at its middle (<see cref="MobPose.Of"/>).</summary>
    public float HopSeconds { get; set; } = 0.4f;
    public float HopHeight { get; set; } = 0.35f;

    // The skeleton's copycat (docs/spooky-mobs.md, *Behaviours*); the other kinds don't read these.
    /// <summary>
    /// Within this distance (m) of the player the skeleton copies it (<see cref="MobAction.Mimic"/>):
    /// it hops when the player jumps, squashes while the player crouches and turns to face
    /// the player. It lets go beyond <see cref="MimicRadius"/> + <see cref="MobBrain.MimicLetGo"/>.
    /// </summary>
    public float MimicRadius { get; set; } = 15f;
    /// <summary>How much of its height a mimicking skeleton loses while the player crouches (0.4 → 0.6 tall).</summary>
    public float MimicSquash { get; set; } = 0.4f;
    /// <summary>How fast (per second) the mimic squash follows a crouch: 0.4 at 4/s takes 0.1 s.</summary>
    public float MimicSquashRate { get; set; } = 4f;
    /// <summary>How fast a mimicking skeleton turns to face the player (degrees per second).</summary>
    public float MimicTurnRateDegrees { get; set; } = 240f;
    /// <summary>
    /// The acts (<see cref="MobActs"/>): a mirroring skeleton standing still in front of the player
    /// plays one after a gap drawn uniform in [<see cref="ActGapMinSeconds"/>, <see cref="ActGapMaxSeconds"/>]
    /// (s), each act picked by its weight (relative odds, they need not sum to 1). All weights 0: no
    /// acts (every kind but the skeleton).
    /// </summary>
    public float ActGapMinSeconds { get; set; } = 1f;
    public float ActGapMaxSeconds { get; set; } = 4f;
    public float HeadBobWeight { get; set; }
    public float WaddleWeight { get; set; }
    public float HeadSpinWeight { get; set; }
    /// <summary>
    /// How long (s) the player's attack stuns the mob (<see cref="MobAction.Stunned"/>; a new hit
    /// starts it again). 0: the attack doesn't touch it (every kind but the skeleton).
    /// </summary>
    public float StunSeconds { get; set; }
    /// <summary>
    /// The stunned skeleton's shock, as if hit by electricity: strongest at the hit and easing
    /// out over the stun (<see cref="MobPose.ShockStrength"/>). Its rig's bones each jitter by up
    /// to <see cref="ShockDegrees"/> at about <see cref="ShockHz"/>, out of phase, the body flickers
    /// between squashes and stretches of <see cref="ShockSquash"/> of its height and the arms jerk
    /// out from the sides by up to <see cref="ShockArmDegrees"/> (<see cref="MobRig"/>); the whole
    /// body shakes on its feet, a roll of <see cref="ShockRollDegrees"/> at <see cref="ShockHz"/>
    /// (<see cref="MobPose.ShockAt"/>, what was the collapse's rattle until spooky-mobs task 20).
    /// </summary>
    public float ShockDegrees { get; set; } = 5f;
    public float ShockHz { get; set; } = 25f;
    public float ShockSquash { get; set; } = 0.08f;
    public float ShockArmDegrees { get; set; } = 35f;
    public float ShockRollDegrees { get; set; } = 3f;
    /// <summary>
    /// A hit knocks the mob back from the player, stunned throughout: up at <see cref="StunKnockLift"/>
    /// (m/s), falling at <see cref="MobBrain.Gravity"/> until it lands (struck in the air, a copied
    /// jump, from where it was), so that it lands a distance drawn in [<see cref="StunKnockMinMeters"/>,
    /// <see cref="StunKnockMaxMeters"/>] plus <see cref="StunKnockPerSpeed"/> (s) times the player's
    /// velocity towards it (m/s; moving away it lands nearer, never behind where it stood).
    /// </summary>
    public float StunKnockMinMeters { get; set; } = 2f;
    public float StunKnockMaxMeters { get; set; } = 3f;
    public float StunKnockPerSpeed { get; set; } = 1f;
    public float StunKnockLift { get; set; } = 3f;
    /// <summary>
    /// The pumpkin kick (<see cref="MobUtility"/>, <see cref="MobAction.Kick"/>): the mob of the kind closest
    /// to a resting pumpkin within <see cref="KickReach"/> runs round behind it at <see cref="KickRunSpeed"/>
    /// (m/s) and kicks it at its opponent: the player within <see cref="KickPlayerPrecedence"/> of the ball
    /// or when the player hit it last, else the nearest other mob of a kicking kind
    /// <see cref="KickOpponentMinMeters"/> … <see cref="KickOpponentMaxMeters"/> from the ball (a pass landing
    /// <see cref="KickPassShort"/> m in front of it), else a punt <see cref="KickPuntMeters"/> m on. The kick takes <see cref="KickSeconds"/>
    /// (the foot meets it at <see cref="MobActs.KickContactShare"/> of that). It gives up after
    /// <see cref="KickGiveUpSeconds"/> without getting there. A bouncing or rolling pumpkin draws the free one
    /// nearest it within <see cref="KickChaseReach"/>, wherever the player is: it runs to where the pumpkin
    /// will be, gets behind it and kicks it at the player. <see cref="KickReach"/> 0: the kind doesn't kick.
    /// </summary>
    public float KickReach { get; set; }
    public float KickPlayerPrecedence { get; set; } = 100f;
    public float KickOpponentMinMeters { get; set; } = 6f;
    public float KickOpponentMaxMeters { get; set; } = 30f;
    public float KickPassShort { get; set; } = 1.5f;
    public float KickPuntMeters { get; set; } = 12f;
    public float KickRunSpeed { get; set; } = 9f;
    public float KickSeconds { get; set; } = 0.8f;
    public float KickGiveUpSeconds { get; set; } = 8f;
    public float KickChaseReach { get; set; } = 30f;
    /// <summary>
    /// The stomp (docs/spooky-mobs.md, task 21): the player coming down on the mob's skull breaks it
    /// apart (<see cref="MobAction.Squashed"/>), and this long (s) later it is gone (the spawner puts a new
    /// one out of sight). 0: it can't be stomped (every kind but the skeleton).
    /// </summary>
    public float SquashedSeconds { get; set; }
    /// <summary>
    /// The stomp breaks it apart (<see cref="MobRig.Shatter"/>): head, torso, arms and legs fly off
    /// whole, each in its own random direction at up to <see cref="ShatterSpeed"/> (m/s) sideways and
    /// <see cref="ShatterLift"/> (m/s) up, tumbling at up to <see cref="ShatterSpinDegrees"/> (°/s),
    /// and come to rest where they land.
    /// </summary>
    public float ShatterSpeed { get; set; } = 3f;
    public float ShatterLift { get; set; } = 4.5f;
    public float ShatterSpinDegrees { get; set; } = 540f;
    /// <summary>The player bounces off the stomped mob this share of its own jump's height (<see cref="PlayerController.Bounce"/>).</summary>
    public float StompBounce { get; set; } = 1.1f;
    /// <summary>
    /// A copying skeleton plays the player's inputs (<see cref="PlayerEcho"/>: sideways steps
    /// mirrored, jump presses, crouches) this late (s): each skeleton draws its own delay once,
    /// uniform between the two (<see cref="MobStore.EchoDelay"/>).
    /// </summary>
    public float EchoDelayMinSeconds { get; set; } = 0.01f;
    public float EchoDelayMaxSeconds { get; set; } = 0.2f;
    /// <summary>
    /// How long (s) a copying skeleton crouches for a jump before it takes off
    /// (anticipation): its copied jump comes this much later than its other moves.
    /// </summary>
    public float AnticipationSeconds { get; set; } = 0.12f;
    /// <summary>
    /// A copying skeleton's own body, which the player's inputs drive (<see cref="MobBrain.Echo"/>), as
    /// the player's drive the player: a sideways step at <see cref="MimicWalkSpeed"/> (m/s;
    /// <see cref="MimicCrouchSpeed"/> crouching), eased toward at <see cref="MimicAcceleration"/> (1/s;
    /// <see cref="MimicAirAcceleration"/> in the air), and a jump taking off at <see cref="MimicJumpVelocity"/>
    /// (m/s) under <see cref="MobBrain.Gravity"/>. The defaults were the player's until its jump and air control
    /// turned platformer-like (2026-11-03, <see cref="PlayerJump"/>): the skeleton's jump is as high, but slower and even.
    /// </summary>
    public float MimicWalkSpeed { get; set; } = 4.2f;
    public float MimicCrouchSpeed { get; set; } = 2f;
    public float MimicAcceleration { get; set; } = 10f;
    public float MimicAirAcceleration { get; set; } = 2f;
    public float MimicJumpVelocity { get; set; } = 10f;
    /// <summary>
    /// How far (m) a copying skeleton keeps from the player: each draws its own nearest distance
    /// uniform in [<see cref="MimicNearMinMeters"/>, <see cref="MimicNearMaxMeters"/>] and farthest in
    /// [<see cref="MimicFarMinMeters"/>, <see cref="MimicFarMaxMeters"/>] (<see cref="MobStore.MimicSpacing"/>),
    /// and walks toward or away from the player at <see cref="MimicWalkSpeed"/> to stay between them.
    /// </summary>
    public float MimicNearMinMeters { get; set; } = 3f;
    public float MimicNearMaxMeters { get; set; } = 4f;
    public float MimicFarMinMeters { get; set; } = 4f;
    public float MimicFarMaxMeters { get; set; } = 5f;

    // The skeleton's procedural rig (scripts/MobRig.cs); the unrigged kinds don't read these.
    /// <summary>Walk cycle: the length (m) of one step; the legs swing once per step.</summary>
    public float StrideLength { get; set; } = 0.55f;
    /// <summary>Walk cycle: how far the body rolls left and right (degrees, about the feet) and bobs up (m), per step.</summary>
    public float SwayDegrees { get; set; } = 7f;
    public float BobHeight { get; set; } = 0.07f;
    /// <summary>Walk cycle: how far the legs and the arms swing (degrees, to each side).</summary>
    public float LegSwingDegrees { get; set; } = 32f;
    public float ArmSwingDegrees { get; set; } = 35f;
    /// <summary>How far the torso leans into its motion (degrees per m/s), on a springy lag that overshoots when it stops.</summary>
    public float LeanDegreesPerSpeed { get; set; } = 6f;
    /// <summary>The head's lag (secondary action): a spring of this rate (Hz) and damping (1: no overshoot; lower wobbles).</summary>
    public float HeadSpringHz { get; set; } = 2.2f;
    public float HeadDamping { get; set; } = 0.3f;
    /// <summary>
    /// Squash and stretch: scales the crouch before a jump, the stretch in the air and
    /// the squash on landing (1 as designed, 0 none).
    /// </summary>
    public float SquashStretch { get; set; } = 1f;

    // The zombie's chase, give-up and hug (docs/spooky-mobs.md, *Behaviours*); the other kinds don't read these.
    /// <summary>
    /// The zombie sees the player within this distance (m) and <see cref="SightHalfAngleDegrees"/>
    /// of its front (<see cref="MobBrain.SeesPlayer"/>); a crouching player only within
    /// <see cref="CrouchSightRadius"/> (in the same cone).
    /// </summary>
    public float SightRadius { get; set; } = 25f;
    public float SightHalfAngleDegrees { get; set; } = 60f;
    public float CrouchSightRadius { get; set; } = 6f;
    /// <summary>How fast the zombie chases (m/s): 0.8 × the player's walk (4.2 m/s), so it never catches a walking player.</summary>
    public float ChaseSpeed { get; set; } = 3.4f;
    /// <summary>How fast a chasing or hugging zombie turns to the player (degrees per second).</summary>
    public float ChaseTurnRateDegrees { get; set; } = 180f;
    /// <summary>A chase lasts a uniform time in [<see cref="ChaseMinSeconds"/>, <see cref="ChaseMaxSeconds"/>] (s), then it gives up.</summary>
    public float ChaseMinSeconds { get; set; } = 5f;
    public float ChaseMaxSeconds { get; set; } = 8f;
    /// <summary>After giving up it stands confused (<see cref="MobAction.Confused"/>) a uniform time in this range (s).</summary>
    public float ConfusedMinSeconds { get; set; } = 1f;
    public float ConfusedMaxSeconds { get; set; } = 2f;
    /// <summary>How long (s), from the give-up on, the zombie ignores the player (confusion included).</summary>
    public float IgnoreSeconds { get; set; } = 10f;
    /// <summary>The confused zombie's slow spin (degrees per second, a real turn of its heading).</summary>
    public float ConfusedSpinDegrees { get; set; } = 90f;
    /// <summary>The confused zombie's (and the dizzy mummy's) wobble: a roll of this amplitude (degrees) and rate (Hz).</summary>
    public float WobbleDegrees { get; set; } = 8f;
    public float WobbleHz { get; set; } = 1.5f;
    /// <summary>
    /// Within this distance (m, feet to feet) of a player it chases or sees, the zombie hugs
    /// (<see cref="MobAction.Hug"/>) until the player is farther than this plus <see cref="MobBrain.HugLetGo"/>.
    /// </summary>
    public float HugRadius { get; set; } = 1f;
    /// <summary>The hug's bumps: a forward pitch up to this (degrees), repeating at <see cref="HugBumpHz"/>.</summary>
    public float HugPitchDegrees { get; set; } = 12f;
    public float HugBumpHz { get; set; } = 1.5f;

    // The mummy's naps, wake-up, bonk and dizziness (docs/spooky-mobs.md, *Behaviours*); the other kinds don't read these.
    /// <summary>
    /// The odds of a nap (<see cref="MobAction.Nap"/>) when an action ends, a fourth weight beside the
    /// wander brain's walk, turn and wait (<see cref="MobBrain.NextAction"/>); 0 never naps.
    /// </summary>
    public float NapWeight { get; set; }
    /// <summary>A nap lasts a uniform time in [<see cref="NapMinSeconds"/>, <see cref="NapMaxSeconds"/>] (s), unless the player wakes it.</summary>
    public float NapMinSeconds { get; set; } = 8f;
    public float NapMaxSeconds { get; set; } = 20f;
    /// <summary>How long (s) lying down takes at the start of a nap, and getting up at its end.</summary>
    public float NapTipSeconds { get; set; } = 0.6f;
    /// <summary>The napping pitch (degrees, <see cref="MobPose.Pitch"/>): −90 lies it flat on its back, face up.</summary>
    public float NapPitchDegrees { get; set; } = -90f;
    /// <summary>
    /// The depth (m) of the body behind the feet (the mummy's back, 0.358 m in its OBJ): the poses
    /// pivot about the feet, so a figure tilted back by an angle a (the nap, the bonk) is lifted by
    /// this · |sin a| to lie on the ground rather than half in it (<see cref="MobPose.BackTilt"/>).
    /// </summary>
    public float BackDepth { get; set; } = 0.36f;
    /// <summary>The player coming closer than this (m) to a napping mummy wakes it (<see cref="MobAction.Woken"/>).</summary>
    public float WakeRadius { get; set; } = 4f;
    /// <summary>How long (s) the wake-up jump takes: it stands up, hops <see cref="HopHeight"/> and turns away from the player.</summary>
    public float WakeSeconds { get; set; } = 0.6f;
    /// <summary>How fast the woken mummy turns away from the player (degrees per second).</summary>
    public float WakeTurnRateDegrees { get; set; } = 540f;
    /// <summary>The bonk: a backward tilt up to <see cref="BonkPitchDegrees"/> and back over <see cref="BonkSeconds"/>, before the dizziness.</summary>
    public float BonkSeconds { get; set; } = 0.35f;
    public float BonkPitchDegrees { get; set; } = 20f;
    /// <summary>After the bonk it spins dizzily a uniform time in this range (s), then turns to a new heading.</summary>
    public float DizzyMinSeconds { get; set; } = 2f;
    public float DizzyMaxSeconds { get; set; } = 3f;
    /// <summary>The dizzy spin (degrees per second, a real turn of its heading); it wobbles by <see cref="WobbleDegrees"/> at <see cref="WobbleHz"/>.</summary>
    public float DizzySpinDegrees { get; set; } = 180f;

    // The tree's creep (docs/spooky-mobs.md, *Behaviours*); the other kinds don't read these.
    /// <summary>
    /// Watched (<see cref="MobBrain.Watched"/>), the tree freezes: it counts as in view when the
    /// sphere of this radius (m) about the middle of its height (<see cref="Height"/> / 2 above
    /// its feet) is, within <see cref="WatchDistance"/> of the camera. The tree's 2.35 m holds its
    /// whole mesh (2.29 m at most from the middle), so a branch poking into view counts; its
    /// collision <see cref="Radius"/> is only the trunk. 0 for the other kinds (not read).
    /// </summary>
    public float WatchRadius { get; set; }
    /// <summary>
    /// The farthest (m) from the camera a tree counts as watched: beyond the mobs' despawn
    /// radius (210 m), so every tree that is drawn freezes in view, the far wanderers too.
    /// </summary>
    public float WatchDistance { get; set; } = 250f;
    /// <summary>
    /// Unwatched within this distance (m) of the player, the tree creeps towards it
    /// (<see cref="MobAction.Creep"/>); farther off it wanders. It lets go beyond this plus
    /// <see cref="MobBrain.CreepLetGo"/>.
    /// </summary>
    public float CreepRadius { get; set; } = 60f;
    /// <summary>How fast the unwatched tree creeps (m/s).</summary>
    public float CreepSpeed { get; set; } = 2f;
    /// <summary>The creeping tree stops this far (m, feet to feet) from the player, never closer.</summary>
    public float CreepStopDistance { get; set; } = 6f;
    /// <summary>How fast the creeping tree turns to face the player (degrees per second; nobody sees it).</summary>
    public float CreepTurnRateDegrees { get; set; } = 360f;

    public MobKindSettings(MobKind kind) => Kind = kind;

    /// <summary>
    /// What is wrong with these settings, one message each (empty: fine), like
    /// <see cref="GrassField.ValidateSettings"/>. Distances, speeds, times, rates and
    /// weights must not be negative, the wander brain's turn rate must be positive
    /// (a turn at 0 °/s never ends), the squashes lie in [0, <see cref="MobPose.MaxSquash"/>],
    /// the view cone in [0°, 180°], Beta's a and b are at least 1, and every value is
    /// finite. Angles that only set a direction or a tilt (spins, wobbles, pitches)
    /// may have either sign. A minimum above its maximum is fine: the brain draws
    /// from the range either way round. The tuning panel keeps a value only when it
    /// passes (spooky-mobs task 9); <see cref="Mobs"/> reports the defaults' errors.
    /// </summary>
    public List<string> Validate()
    {
        var errors = new List<string>();
        MobBrainSettings brain = Brain;
        foreach ((float value, string name) in new[]
        {
            (Radius, nameof(Radius)), (Height, nameof(Height)), (StartleRadius, nameof(StartleRadius)),
            (HopSeconds, nameof(HopSeconds)), (HopHeight, nameof(HopHeight)),
            (MimicRadius, nameof(MimicRadius)), (MimicSquashRate, nameof(MimicSquashRate)), (MimicTurnRateDegrees, nameof(MimicTurnRateDegrees)),
            (ActGapMinSeconds, nameof(ActGapMinSeconds)), (ActGapMaxSeconds, nameof(ActGapMaxSeconds)),
            (HeadBobWeight, nameof(HeadBobWeight)), (WaddleWeight, nameof(WaddleWeight)), (HeadSpinWeight, nameof(HeadSpinWeight)),
            (StunSeconds, nameof(StunSeconds)), (ShockHz, nameof(ShockHz)),
            (SquashedSeconds, nameof(SquashedSeconds)), (ShatterSpeed, nameof(ShatterSpeed)), (ShatterLift, nameof(ShatterLift)),
            (StompBounce, nameof(StompBounce)), (StunKnockLift, nameof(StunKnockLift)),
            (StunKnockMinMeters, nameof(StunKnockMinMeters)), (StunKnockMaxMeters, nameof(StunKnockMaxMeters)),
            (StunKnockPerSpeed, nameof(StunKnockPerSpeed)),
            (KickReach, nameof(KickReach)), (KickPlayerPrecedence, nameof(KickPlayerPrecedence)),
            (KickOpponentMinMeters, nameof(KickOpponentMinMeters)), (KickOpponentMaxMeters, nameof(KickOpponentMaxMeters)),
            (KickPassShort, nameof(KickPassShort)), (KickPuntMeters, nameof(KickPuntMeters)),
            (KickRunSpeed, nameof(KickRunSpeed)), (KickSeconds, nameof(KickSeconds)), (KickGiveUpSeconds, nameof(KickGiveUpSeconds)),
            (KickChaseReach, nameof(KickChaseReach)),
            (EchoDelayMinSeconds, nameof(EchoDelayMinSeconds)), (EchoDelayMaxSeconds, nameof(EchoDelayMaxSeconds)),
            (AnticipationSeconds, nameof(AnticipationSeconds)), (BobHeight, nameof(BobHeight)),
            (MimicWalkSpeed, nameof(MimicWalkSpeed)), (MimicCrouchSpeed, nameof(MimicCrouchSpeed)),
            (MimicAcceleration, nameof(MimicAcceleration)), (MimicAirAcceleration, nameof(MimicAirAcceleration)),
            (MimicJumpVelocity, nameof(MimicJumpVelocity)),
            (MimicNearMinMeters, nameof(MimicNearMinMeters)), (MimicNearMaxMeters, nameof(MimicNearMaxMeters)),
            (MimicFarMinMeters, nameof(MimicFarMinMeters)), (MimicFarMaxMeters, nameof(MimicFarMaxMeters)),
            (LeanDegreesPerSpeed, nameof(LeanDegreesPerSpeed)), (HeadDamping, nameof(HeadDamping)), (SquashStretch, nameof(SquashStretch)),
            (SightRadius, nameof(SightRadius)), (CrouchSightRadius, nameof(CrouchSightRadius)),
            (ChaseSpeed, nameof(ChaseSpeed)), (ChaseTurnRateDegrees, nameof(ChaseTurnRateDegrees)),
            (ChaseMinSeconds, nameof(ChaseMinSeconds)), (ChaseMaxSeconds, nameof(ChaseMaxSeconds)),
            (ConfusedMinSeconds, nameof(ConfusedMinSeconds)), (ConfusedMaxSeconds, nameof(ConfusedMaxSeconds)),
            (IgnoreSeconds, nameof(IgnoreSeconds)), (WobbleHz, nameof(WobbleHz)),
            (HugRadius, nameof(HugRadius)), (HugBumpHz, nameof(HugBumpHz)),
            (NapWeight, nameof(NapWeight)), (NapMinSeconds, nameof(NapMinSeconds)), (NapMaxSeconds, nameof(NapMaxSeconds)),
            (NapTipSeconds, nameof(NapTipSeconds)), (BackDepth, nameof(BackDepth)),
            (WakeRadius, nameof(WakeRadius)), (WakeSeconds, nameof(WakeSeconds)), (WakeTurnRateDegrees, nameof(WakeTurnRateDegrees)),
            (BonkSeconds, nameof(BonkSeconds)), (DizzyMinSeconds, nameof(DizzyMinSeconds)), (DizzyMaxSeconds, nameof(DizzyMaxSeconds)),
            (WatchRadius, nameof(WatchRadius)), (WatchDistance, nameof(WatchDistance)),
            (CreepRadius, nameof(CreepRadius)), (CreepSpeed, nameof(CreepSpeed)),
            (CreepStopDistance, nameof(CreepStopDistance)), (CreepTurnRateDegrees, nameof(CreepTurnRateDegrees)),
            (brain.WalkSpeed, "Brain." + nameof(brain.WalkSpeed)),
            (brain.WalkWeight, "Brain." + nameof(brain.WalkWeight)), (brain.TurnWeight, "Brain." + nameof(brain.TurnWeight)),
            (brain.WaitWeight, "Brain." + nameof(brain.WaitWeight)),
            (brain.WalkMin, "Brain." + nameof(brain.WalkMin)), (brain.WalkMax, "Brain." + nameof(brain.WalkMax)),
            (brain.WaitMin, "Brain." + nameof(brain.WaitMin)), (brain.WaitMax, "Brain." + nameof(brain.WaitMax)),
        })
        {
            if (!(value >= 0f && float.IsFinite(value)))
                errors.Add($"{Name}: {name} must be a number of at least 0 (is {value}).");
        }
        foreach ((float value, string name) in new[]
        {
            (ShockDegrees, nameof(ShockDegrees)), (ShockArmDegrees, nameof(ShockArmDegrees)), (ShockRollDegrees, nameof(ShockRollDegrees)),
            (ConfusedSpinDegrees, nameof(ConfusedSpinDegrees)),
            (SwayDegrees, nameof(SwayDegrees)), (LegSwingDegrees, nameof(LegSwingDegrees)), (ArmSwingDegrees, nameof(ArmSwingDegrees)),
            (WobbleDegrees, nameof(WobbleDegrees)), (HugPitchDegrees, nameof(HugPitchDegrees)),
            (NapPitchDegrees, nameof(NapPitchDegrees)), (BonkPitchDegrees, nameof(BonkPitchDegrees)),
            (DizzySpinDegrees, nameof(DizzySpinDegrees)), (ShatterSpinDegrees, nameof(ShatterSpinDegrees)),
        })
        {
            if (!float.IsFinite(value))
                errors.Add($"{Name}: {name} must be a finite number (is {value}).");
        }
        InRange(errors, MimicSquash, 0f, MobPose.MaxSquash);
        InRange(errors, ShockSquash, 0f, MaxShockSquash);
        InRange(errors, SightHalfAngleDegrees, 0f, 180f);
        // The echo must still hold the moment a copying skeleton plays.
        float echoed = MathF.Max(EchoDelayMinSeconds, EchoDelayMaxSeconds) + AnticipationSeconds;
        if (!(echoed < PlayerEcho.Span))
            errors.Add($"{Name}: the longest echo delay plus AnticipationSeconds must stay under {PlayerEcho.Span} s (is {echoed}).");
        if (!(StrideLength > 0f && float.IsFinite(StrideLength)))
            errors.Add($"{Name}: StrideLength must be above 0 (is {StrideLength}).");
        if (!(HeadSpringHz > 0f && float.IsFinite(HeadSpringHz)))
            errors.Add($"{Name}: HeadSpringHz must be above 0 (is {HeadSpringHz}).");
        if (!(brain.TurnRateDegrees > 0f && float.IsFinite(brain.TurnRateDegrees)))
            errors.Add($"{Name}: Brain.TurnRateDegrees must be above 0, or a turn never ends (is {brain.TurnRateDegrees}).");
        if (brain.TurnBetaA < 1 || brain.TurnBetaB < 1)
            errors.Add($"{Name}: Brain.TurnBetaA and TurnBetaB must be at least 1 (are {brain.TurnBetaA}, {brain.TurnBetaB}).");
        return errors;
    }

    private string Name => MobKinds.Name(Kind);

    /// <summary>The most <see cref="ShockSquash"/> takes: the flicker stays a flicker, not a collapse.</summary>
    public const float MaxShockSquash = 0.5f;

    private void InRange(List<string> errors, float value, float min, float max, [CallerArgumentExpression(nameof(value))] string name = "")
    {
        if (!(value >= min && value <= max))
            errors.Add($"{Name}: {name} must lie in [{min}, {max}] (is {value}).");
    }

    /// <summary>
    /// New settings for every kind, indexed by kind, with the defaults of
    /// docs/spooky-mobs.md (*Behaviours*): new objects on each call, so two
    /// nodes don't share their tuning. The heights are the OBJs' (spooky-mobs
    /// task 1) times <see cref="MobMesh.Scale"/>, which scales the radius too. Every kind but the tree hops when the player jumps within 6 m.
    /// The wander brain differs per kind: the zombie shambles, the mummy walks
    /// long and turns little, the tree barely moves (it creeps from task 8 on).
    /// </summary>
    public static MobKindSettings[] Defaults()
    {
        var kinds = new MobKindSettings[MobKinds.Count];
        for (int k = 0; k < kinds.Length; k++)
            kinds[k] = new MobKindSettings((MobKind)k);

        MobKindSettings skeleton = kinds[(int)MobKind.Skeleton];
        float skeletonScale = MobMesh.Scale(MobKind.Skeleton);
        skeleton.Radius = 0.3f * skeletonScale;
        skeleton.Height = 1.432f * skeletonScale;
        skeleton.Collides = true;
        skeleton.Brain.WalkSpeed = 2.4f; // twice the wander brain's default
        skeleton.StunSeconds = 2f; // only the skeleton is stunned by the player's attack
        skeleton.KickReach = 10f; // only the skeleton kicks pumpkins
        skeleton.SquashedSeconds = 2f; // only the skeleton is stomped (broken apart) by a landing on it
        skeleton.HeadBobWeight = 1f; // only the skeleton acts in front of the player
        skeleton.WaddleWeight = 1f;
        skeleton.HeadSpinWeight = 1f;

        MobKindSettings zombie = kinds[(int)MobKind.Zombie];
        zombie.Radius = 0.3f;
        zombie.Height = 1.439f;
        zombie.Brain.WalkSpeed = 0.9f;

        MobKindSettings mummy = kinds[(int)MobKind.Mummy];
        mummy.Radius = 0.3f;
        mummy.Height = 1.435f;
        mummy.Brain.WalkSpeed = 0.8f;
        mummy.Brain.WalkMin = 15f;
        mummy.Brain.WalkMax = 40f;
        mummy.Brain.WalkWeight = 0.7f;
        mummy.Brain.TurnWeight = 0.1f;
        mummy.Brain.WaitWeight = 0.2f;
        mummy.NapWeight = 0.2f;
        mummy.WobbleDegrees = 10f;
        mummy.WobbleHz = 2f;

        MobKindSettings tree = kinds[(int)MobKind.Tree];
        tree.Radius = 0.6f;
        tree.Height = 3.68f;
        tree.StartleRadius = 0f; // it doesn't hop
        tree.WatchRadius = 2.35f;
        tree.Brain.WalkSpeed = 0.3f;
        tree.Brain.TurnRateDegrees = 20f;
        tree.Brain.WaitMin = 5f;
        tree.Brain.WaitMax = 20f;
        return kinds;
    }
}
