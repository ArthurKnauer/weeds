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
    /// <summary>A soccer team's player (docs/soccer.md).</summary>
    Skeleton,
    /// <summary>The skeleton's clone, the other team (<see cref="MobKinds.IsSkeletal"/>).</summary>
    Zombie,
    /// <summary>The sleepy one who walks in straight lines, round the pitch but never onto it (<see cref="MobKinds.KeepsOffPitch"/>).</summary>
    Mummy,
}

/// <summary>The kinds' count and names, as <c>--mob-kind=NAME</c> takes them.</summary>
public static class MobKinds
{
    /// <summary>How many kinds there are: the length of every array indexed by kind.</summary>
    public const int Count = 3;

    private static readonly string[] Names = ["skeleton", "zombie", "mummy"];

    /// <summary>
    /// Whether <paramref name="kind"/> is the skeleton or its clone, the zombie (zoomie.blend, the skeleton's
    /// rig): rigged, the same size, the same settings to start with (<see cref="MobKindSettings.Defaults"/>)
    /// and the same rules (stun, ball play, back to the field), the zombie passing at random
    /// (<see cref="MobKindSettings.KickPassRandom"/>). The two soccer teams (docs/soccer.md).
    /// </summary>
    public static bool IsSkeletal(MobKind kind) => kind is MobKind.Skeleton or MobKind.Zombie;

    /// <summary>
    /// Whether <paramref name="kind"/> lives round the pitch, never on it (the mummy, docs/soccer.md): it spawns
    /// in a band outside the field (<see cref="MobSpawnSettings.FieldOutsideFrom"/>), and the field's edge and an
    /// outer one are walls to it (<see cref="MobMotion.PitchWall"/>).
    /// </summary>
    public static bool KeepsOffPitch(MobKind kind) => kind == MobKind.Mummy;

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
/// lengths, turns), its collision radius, its height and its startle hop (the mummy's). A class with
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
    /// the body, not the T-posed arms.
    /// </summary>
    public float Radius { get; set; }
    /// <summary>
    /// Whether the kind's near mobs keep their bodies apart (from each other and from the
    /// player, <see cref="MobCollision"/>), each a capsule of <see cref="Radius"/> and
    /// <see cref="Height"/>; the player can't walk into them. The skeleton and the zombie
    /// (docs/spooky-mobs.md, task 18): the mummy passes through everyone.
    /// </summary>
    public bool Collides { get; set; }
    /// <summary>Top of the head above the feet (m): the model's native height.</summary>
    public float Height { get; set; }
    /// <summary>
    /// A player jump closer than this (m) startles the mob into one hop
    /// (<see cref="MobAction.Startled"/>); 0 never. The skeleton and zombie never hop (<see cref="MobBrain"/>).
    /// </summary>
    public float StartleRadius { get; set; } = 6f;
    /// <summary>How long the hop lasts (s) and how high it lifts the feet (m), at its middle (<see cref="MobPose.Of"/>).</summary>
    public float HopSeconds { get; set; } = 0.4f;
    public float HopHeight { get; set; } = 0.35f;

    /// <summary>
    /// How long (s) the player's attack stuns the mob (<see cref="MobAction.Stunned"/>; a new hit
    /// starts it again). 0: the attack doesn't touch it (the mummy).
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
    /// (m/s), falling at <see cref="MobBrain.Gravity"/> until it lands (struck in the air, a goalie's
    /// jump, from where it was), so that it lands a distance drawn in [<see cref="StunKnockMinMeters"/>,
    /// <see cref="StunKnockMaxMeters"/>] plus <see cref="StunKnockPerSpeed"/> (s) times the player's
    /// velocity towards it (m/s; moving away it lands nearer, never behind where it stood).
    /// </summary>
    public float StunKnockMinMeters { get; set; } = 2f;
    public float StunKnockMaxMeters { get; set; } = 3f;
    public float StunKnockPerSpeed { get; set; } = 1f;
    public float StunKnockLift { get; set; } = 3f;
    /// <summary>
    /// The pumpkin kick (<see cref="MobUtility"/>, <see cref="MobAction.Kick"/>; task 3 of docs/soccer.md replaces
    /// it): the mob of the kind closest to a resting pumpkin within <see cref="KickReach"/> runs round behind it at
    /// <see cref="KickRunSpeed"/> (m/s) and passes it to a team-mate (another mob of its kind)
    /// <see cref="KickOpponentMinMeters"/> … <see cref="KickOpponentMaxMeters"/> from the ball (a pass landing
    /// <see cref="KickPassShort"/> m in front of it), else punts it <see cref="KickPuntMeters"/> m on. The kick takes <see cref="KickSeconds"/>
    /// (the foot meets it at <see cref="MobRig.KickContactShare"/> of that). It gives up after
    /// <see cref="KickGiveUpSeconds"/> without getting there. A bouncing or rolling pumpkin draws the free one
    /// nearest it within <see cref="KickChaseReach"/>: it runs to where the pumpkin will be, gets behind it and
    /// kicks it on. <see cref="KickReach"/> 0: the kind doesn't kick.
    /// </summary>
    public float KickReach { get; set; }
    public float KickOpponentMinMeters { get; set; } = 6f;
    public float KickOpponentMaxMeters { get; set; } = 30f;
    public float KickPassShort { get; set; } = 1.5f;
    public float KickPuntMeters { get; set; } = 12f;
    public float KickRunSpeed { get; set; } = 9f;
    public float KickSeconds { get; set; } = 0.8f;
    public float KickGiveUpSeconds { get; set; } = 8f;
    public float KickChaseReach { get; set; } = 30f;
    /// <summary>
    /// Whom a pass goes to among the team-mates in range: the nearest (the skeleton) or a random one (the zombie).
    /// </summary>
    public bool KickPassRandom { get; set; }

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

    /// <summary>The dizzy mummy's wobble: a roll of this amplitude (degrees) and rate (Hz).</summary>
    public float WobbleDegrees { get; set; } = 8f;
    public float WobbleHz { get; set; } = 1.5f;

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

    public MobKindSettings(MobKind kind) => Kind = kind;

    /// <summary>
    /// What is wrong with these settings, one message each (empty: fine), like
    /// <see cref="GrassField.ValidateSettings"/>. Distances, speeds, times, rates and
    /// weights must not be negative, the wander brain's turn rate must be positive
    /// (a turn at 0 °/s never ends), the shock's squash lies in [0, <see cref="MaxShockSquash"/>],
    /// Beta's a and b are at least 1, and every value is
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
            (StunSeconds, nameof(StunSeconds)), (ShockHz, nameof(ShockHz)), (StunKnockLift, nameof(StunKnockLift)),
            (StunKnockMinMeters, nameof(StunKnockMinMeters)), (StunKnockMaxMeters, nameof(StunKnockMaxMeters)),
            (StunKnockPerSpeed, nameof(StunKnockPerSpeed)),
            (KickReach, nameof(KickReach)),
            (KickOpponentMinMeters, nameof(KickOpponentMinMeters)), (KickOpponentMaxMeters, nameof(KickOpponentMaxMeters)),
            (KickPassShort, nameof(KickPassShort)), (KickPuntMeters, nameof(KickPuntMeters)),
            (KickRunSpeed, nameof(KickRunSpeed)), (KickSeconds, nameof(KickSeconds)), (KickGiveUpSeconds, nameof(KickGiveUpSeconds)),
            (KickChaseReach, nameof(KickChaseReach)), (BobHeight, nameof(BobHeight)),
            (LeanDegreesPerSpeed, nameof(LeanDegreesPerSpeed)), (HeadDamping, nameof(HeadDamping)), (SquashStretch, nameof(SquashStretch)),
            (WobbleHz, nameof(WobbleHz)),
            (NapWeight, nameof(NapWeight)), (NapMinSeconds, nameof(NapMinSeconds)), (NapMaxSeconds, nameof(NapMaxSeconds)),
            (NapTipSeconds, nameof(NapTipSeconds)), (BackDepth, nameof(BackDepth)),
            (WakeRadius, nameof(WakeRadius)), (WakeSeconds, nameof(WakeSeconds)), (WakeTurnRateDegrees, nameof(WakeTurnRateDegrees)),
            (BonkSeconds, nameof(BonkSeconds)), (DizzyMinSeconds, nameof(DizzyMinSeconds)), (DizzyMaxSeconds, nameof(DizzyMaxSeconds)),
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
            (SwayDegrees, nameof(SwayDegrees)), (LegSwingDegrees, nameof(LegSwingDegrees)), (ArmSwingDegrees, nameof(ArmSwingDegrees)),
            (WobbleDegrees, nameof(WobbleDegrees)),
            (NapPitchDegrees, nameof(NapPitchDegrees)), (BonkPitchDegrees, nameof(BonkPitchDegrees)),
            (DizzySpinDegrees, nameof(DizzySpinDegrees)),
        })
        {
            if (!float.IsFinite(value))
                errors.Add($"{Name}: {name} must be a finite number (is {value}).");
        }
        InRange(errors, ShockSquash, 0f, MaxShockSquash);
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
    /// task 1) times <see cref="MobMesh.Scale"/>, which scales the radius too. The mummy hops when the player
    /// jumps within 6 m (the skeleton and the zombie never do). The wander brain differs per kind: the
    /// skeleton and the zombie walk twice as fast as the default, the mummy walks long and turns little.
    /// </summary>
    public static MobKindSettings[] Defaults()
    {
        var kinds = new MobKindSettings[MobKinds.Count];
        for (int k = 0; k < kinds.Length; k++)
            kinds[k] = new MobKindSettings((MobKind)k);

        // The skeleton and its clone, the zombie (MobKinds.IsSkeletal): the same settings to start with.
        foreach (MobKind kind in new[] { MobKind.Skeleton, MobKind.Zombie })
        {
            MobKindSettings skeletal = kinds[(int)kind];
            float skeletonScale = MobMesh.Scale(MobKind.Skeleton);
            skeletal.Radius = 0.3f * skeletonScale;
            skeletal.Height = 1.432f * skeletonScale; // the zombie is scaled to the same height
            skeletal.Collides = true;
            skeletal.Brain.WalkSpeed = 2.4f; // twice the wander brain's default
            skeletal.StunSeconds = 2f; // only they are stunned by the player's attack
            skeletal.KickReach = 10f; // only they kick pumpkins
        }

        // The zombie's own way: it passes to a random zombie in range, not the nearest.
        kinds[(int)MobKind.Zombie].KickPassRandom = true;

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
        return kinds;
    }
}
