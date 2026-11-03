using System;
using Godot;

namespace Meadow.Tests;

// Tests of the player's attack and the skeleton's stun (docs/spooky-mobs.md, task 20): the
// hit sphere against a skeleton's body, the click that counts (mouse captured, a cooldown,
// held down it goes on), the stun (knocked back 2–3 m plus the player's speed towards it, then
// no step, lift, turn or copy for 2 s, then it acts again; a second hit restarts it), the health
// two hits take, and its look, the shock layer of the rig and the body's shake. Marked [Test],
// run by TestRunner.
public partial class TestRunner
{
    private const float StunDt = 1f / 60f;

    /// <summary>The player at the origin facing +X (the mobs MobsAt puts there), with the default hit sphere.</summary>
    private static readonly AttackSphere HitAlongX = AttackSphere.InFront(Vector3.Zero, Mathf.Pi / 2f, 1.1f, 1.2f, 0.9f);

    [Test("Attack sphere: meets a skeleton's body in front, not behind, above or past the edge")]
    private static void AttackSphereMeetsBodies()
    {
        Check(HitAlongX.Centre.DistanceTo(new Vector3(1.1f, 1.2f, 0f)) < 1e-5f, $"the sphere's centre {HitAlongX.Centre}, expected 1.1 m ahead (+X) at 1.2 m");
        AttackSphere along = HitAlongX;
        MobBody At(float x, float z = 0f, float ground = 0f) => new(new Vector2(x, z), 0.45f, ground, ground + 2.148f);

        Check(along.Hits(At(1.5f)), "a skeleton 1.5 m in front");
        Check(along.Hits(At(0.75f)), "a skeleton touching the player in front");
        Check(!along.Hits(At(-0.75f)), "a skeleton touching the player behind");
        Check(!along.Hits(At(-1.5f)), "a skeleton 1.5 m behind");
        // The edge ahead: the centre 1.1 m out, radii 0.9 + 0.45.
        Check(along.Hits(At(1.1f + 1.34f)), "a skeleton 1 cm inside the edge ahead");
        Check(!along.Hits(At(1.1f + 1.36f)), "a skeleton 1 cm beyond the edge ahead");
        Check(!along.Hits(At(1.1f + 1.35f)), "a skeleton touching the sphere's edge");
        Check(along.Hits(At(1.1f, 1.34f)) && !along.Hits(At(1.1f, -1.36f)), "the edge to the sides");
        // Above and below: the sphere spans 0.3 … 2.1 m over the player's feet.
        Check(!along.Hits(At(1.5f, 0f, 2.11f)), "a skeleton standing on a boulder above the sphere");
        Check(along.Hits(At(1.5f, 0f, 2.09f)), "a skeleton whose feet are just inside the sphere's top");
        Check(!along.Hits(At(1.5f, 0f, -1.85f)), "a skeleton below, its skull under the sphere");
        // The corner: 0.6 m beyond the circle and 0.6 m above its top is 0.85 m away (a box would hit at 0.7 / 0.7 too).
        Check(along.Hits(At(1.1f + 0.45f + 0.6f, 0f, 1.2f + 0.6f)), "0.6 m out and 0.6 m above the corner");
        Check(!along.Hits(At(1.1f + 0.45f + 0.7f, 0f, 1.2f + 0.7f)), "0.7 m out and 0.7 m above the corner (0.99 m)");
        Check(!default(AttackSphere).Hits(At(0f)), "no attack hits a skeleton on the player's spot");
    }

    [Test("Player attack: a click counts only with the mouse captured, at most once per cooldown")]
    private static void PlayerAttackGate()
    {
        var attack = new PlayerAttack();
        const float cooldown = 0.4f;
        attack.Press(mouseCaptured: false); // the click that captures the mouse, or one on a menu
        Check(!attack.Step(StunDt, cooldown), "a click with the cursor free attacked");
        Check(!attack.Step(StunDt, cooldown), "a step without a click attacked");
        attack.Press(mouseCaptured: true);
        Check(attack.Step(StunDt, cooldown), "a click in mouse look didn't attack");
        Check(!attack.Step(StunDt, cooldown), "one click attacked twice");

        // Clicks during the cooldown are dropped, not kept for later.
        float t = StunDt; // since the attack
        bool again = false;
        while (t + StunDt < 0.39f)
        {
            attack.Press(true);
            t += StunDt;
            again |= attack.Step(StunDt, cooldown);
        }
        Check(!again, $"a click {t:F3} s after the attack attacked");
        while (t < 0.42f)
        {
            t += StunDt;
            again |= attack.Step(StunDt, cooldown);
        }
        Check(!again, "a click in the cooldown attacked once it ran out");
        attack.Press(true);
        Check(attack.Step(StunDt, cooldown), "a click after the cooldown didn't attack");
    }

    [Test("Player attack: held down it attacks again every cooldown until released; a hold without a counted click doesn't")]
    private static void PlayerAttackHeld()
    {
        const float cooldown = 0.4f;
        // Steps `seconds` with the button held (or not) and returns the times (s from the start) it attacked.
        static System.Collections.Generic.List<float> Run(ref PlayerAttack attack, float seconds, bool held)
        {
            var at = new System.Collections.Generic.List<float>();
            for (int n = 0; n * StunDt < seconds; n++)
            {
                if (attack.Step(StunDt, cooldown, held))
                    at.Add(n * StunDt);
            }
            return at;
        }

        var attack = new PlayerAttack();
        attack.Press(mouseCaptured: true);
        var held = Run(ref attack, 1.3f, held: true);
        Check(held.Count == 4, $"held for 1.3 s it attacked {held.Count} times ({string.Join(", ", held)}), expected 4 (one per 0.4 s)");
        for (int n = 1; n < held.Count; n++)
            Check(Mathf.Abs(held[n] - held[n - 1] - cooldown) <= 1.5f * StunDt, $"held: {held[n] - held[n - 1]:F3} s between attacks, expected the cooldown");
        Check(Run(ref attack, 1f, held: false).Count == 0, "released it attacked");
        Check(Run(ref attack, 1f, held: true).Count == 0, "held again without a click it attacked");

        // The click that captures the mouse, held on into mouse look, isn't an attack.
        var capturing = new PlayerAttack();
        capturing.Press(mouseCaptured: false);
        Check(Run(ref capturing, 1f, held: true).Count == 0, "holding the click that captured the mouse attacked");

        // A hold broken for one frame (the mouse freed) is over.
        var broken = new PlayerAttack();
        broken.Press(true);
        Check(broken.Step(StunDt, cooldown, true) && !broken.Step(StunDt, cooldown, false), "a counted click didn't attack once");
        Check(Run(ref broken, 1f, held: true).Count == 0, "a hold broken for a frame went on");
    }

    /// <summary>
    /// Hits skeleton 0 of <paramref name="store"/> once with <paramref name="senses"/> (its attack) and
    /// steps on without one until it lands: how far (XZ, m) it was knocked from where it stood.
    /// </summary>
    private static Vector2 KnockedBy(MobStore store, MobKindSettings[] kinds, MobSenses senses)
    {
        Vector2 from = store.Position[0];
        MobBrain.Decide(store, kinds, senses, StunDt);
        Check(store.Action[0] == MobAction.Stunned, $"hit it does {store.Action[0]}, expected Stunned");
        Vector2 travelled = Vector2.Zero;
        for (int n = 0; n < 300 && (store.Flight[0] != Vector3.Zero || store.Lift[0] > 0f); n++)
        {
            travelled += store.Desired[0];
            store.Position[0] += store.Desired[0]; // as the motion would move it on open ground
            MobBrain.Decide(store, kinds, senses with { Attack = default }, StunDt);
        }
        Check(store.Flight[0] == Vector3.Zero && store.Lift[0] == 0f, $"knocked back from {from} it never landed");
        return travelled;
    }

    /// <summary>
    /// Senses of a player at the origin facing +X whose echo presses right (+Z) and jump in every
    /// frame: a copying skeleton steps, and jumps again as soon as it lands.
    /// </summary>
    private static MobSenses StrafingJumper()
    {
        var echo = new PlayerEcho();
        for (int n = 0; n <= 60; n++)
            echo.Record(n * StunDt, new EchoSample(1f, true, false));
        return new MobSenses
        {
            Player = Vector2.Zero, Heading = Mathf.Pi / 2f, PlayerRadius = 0.3f, PlayerHeight = 1.73f,
            Echo = echo, Time = 60 * StunDt,
        };
    }

    [Test("Skeleton stun: struck mid-jump it flies back and lands, stands for the rest of 2 s (no turn or crouch), then mirrors again")]
    private static void SkeletonStunStandsStill()
    {
        // In front (hit), out of the sphere ahead, behind the player.
        (MobStore store, MobKindSettings[] kinds) = MobsAt(MobKind.Skeleton, 1.5f, 3f, -1.5f);
        MobKindSettings skeleton = kinds[(int)MobKind.Skeleton];
        Check(skeleton.StunSeconds == 2f, $"stun {skeleton.StunSeconds} s, the plan says 2 s");
        // Low jumps (0.53 m), so the hit at the chest still reaches the skeleton in mid-air.
        skeleton.MimicJumpVelocity = 4f;
        MobSenses senses = StrafingJumper();
        DecideFrames(store, kinds, senses, 30);
        for (int i = 0; i < store.Count; i++)
            Check(store.Action[i] == MobAction.Mimic && store.Desired[i] != Vector2.Zero && store.Lift[i] > 0f,
                $"before the hit skeleton {i} does {store.Action[i]}, step {store.Desired[i]}, lift {store.Lift[i]}: expected copying a strafing jump");

        float lifted = store.Lift[0];
        MobBrain.Decide(store, kinds, senses with { Attack = HitAlongX }, StunDt);
        Check(store.Action[0] == MobAction.Stunned, $"the skeleton in front does {store.Action[0]} after the hit, expected Stunned");
        Check(store.Action[1] == MobAction.Mimic && store.Action[2] == MobAction.Mimic,
            $"out of the sphere and behind the player: {store.Action[1]}, {store.Action[2]}, expected to keep copying");
        Check(lifted > 0.1f && store.Lift[0] == lifted && MobPose.Of(store, 0, skeleton).Hop == lifted,
            $"struck in mid-jump {lifted:F3} m up it is at {store.Lift[0]:F3} m: expected to stay up, not drop to the ground");

        // Struck in the air it flies back from the player (+X) and falls; landed, it stands. The player
        // crouches and walks round it meanwhile: a copying one would turn and squash.
        var round = senses with { Player = new Vector2(0f, 2f), Crouching = true };
        float heading = store.Heading[0], travelled = 0f, highest = lifted;
        bool landed = false;
        int stunnedFrames = 1;
        for (int n = 0; n < 200 && store.Action[0] == MobAction.Stunned; n++)
        {
            landed |= store.Lift[0] == 0f;
            Check(store.Anticipation[0] == 0f, $"stunned {n} frames: anticipation {store.Anticipation[0]}");
            Check(store.Heading[0] == heading, $"stunned {n} frames it turned to {store.Heading[0]} from {heading}");
            MobPose pose = MobPose.Of(store, 0, skeleton);
            if (landed)
            {
                Check(store.Desired[0] == Vector2.Zero && store.Lift[0] == 0f && store.Flight[0] == Vector3.Zero,
                    $"stunned {n} frames, landed: step {store.Desired[0]}, lift {store.Lift[0]}, flight {store.Flight[0]}");
                Check(pose.Hop == 0f && pose.Squash == 0f && pose.Pitch == 0f, $"stunned {n} frames its pose is {pose}: expected no hop, squash or tilt");
            }
            else
            {
                Check(store.Desired[0].X > 0f && store.Desired[0].Y == 0f, $"flying {n} frames it steps {store.Desired[0]}, expected away from the player (+X)");
                Check(pose.Hop == store.Lift[0], $"flying {n} frames its hop {pose.Hop} isn't its lift {store.Lift[0]}");
                travelled += store.Desired[0].X;
                highest = MathF.Max(highest, store.Lift[0]);
            }
            MobBrain.Decide(store, kinds, round, StunDt);
            if (store.Action[0] == MobAction.Stunned)
                stunnedFrames++;
        }
        Check(landed, "struck in the air it never landed");
        Check(highest > lifted, $"the knock didn't lift it: highest {highest:F3} m, struck at {lifted:F3} m");
        Check(travelled > 2f - 0.15f && travelled < 3f + 0.15f, $"it flew back {travelled:F2} m, expected 2 … 3 m");
        Check(Mathf.Abs(stunnedFrames * StunDt - 2f) <= 1.5f * StunDt, $"stunned for {stunnedFrames * StunDt:F3} s, expected 2 s");
        DecideFrames(store, kinds, round, 2);
        Check(store.Action[0] == MobAction.Mimic && store.Desired[0] != Vector2.Zero && store.Lift[0] > 0f,
            $"after the stun it does {store.Action[0]}, step {store.Desired[0]}, lift {store.Lift[0]}: expected copying again");

        // With the player far off it wanders afterwards.
        (MobStore alone, _) = MobsAt(MobKind.Skeleton, 1.5f);
        DecideFrames(alone, kinds, senses, 5);
        MobBrain.Decide(alone, kinds, senses with { Attack = HitAlongX }, StunDt);
        DecideFrames(alone, kinds, senses with { Player = new Vector2(500f, 500f) }, (int)(2.1f / StunDt));
        Check(alone.Action[0] is MobAction.Walk or MobAction.Turn or MobAction.Wait,
            $"after the stun, with the player 700 m away, it does {alone.Action[0]}, expected a wander action");
    }

    [Test("Skeleton stun: struck on the ground it is knocked back 2–3 m plus the player's speed towards it, then stands")]
    private static void SkeletonStunOnTheGround()
    {
        MobKindSettings[] kinds = MobKindSettings.Defaults();
        var senses = new MobSenses { Player = Vector2.Zero, Heading = Mathf.Pi / 2f, PlayerRadius = 0.3f, PlayerHeight = 1.73f, Attack = HitAlongX };
        float shortest = float.MaxValue, farthest = 0f;
        for (int seed = 0; seed < 20; seed++)
        {
            var store = new MobStore(1, seed);
            store.Add(new Vector2(1.5f, 0f), 0f);
            Vector2 knocked = KnockedBy(store, kinds, senses);
            Check(knocked.X > 0f && Mathf.Abs(knocked.Y) < 1e-5f, $"seed {seed}: knocked {knocked}, expected away from the player (+X)");
            shortest = Mathf.Min(shortest, knocked.X);
            farthest = Mathf.Max(farthest, knocked.X);
            for (int n = 0; n < 30; n++)
            {
                Check(store.Desired[0] == Vector2.Zero && store.Lift[0] == 0f, $"landed, stunned {n} frames: step {store.Desired[0]}, lift {store.Lift[0]}");
                MobBrain.Decide(store, kinds, senses with { Attack = default }, StunDt);
            }
        }
        // The flight is stepped per frame: a frame's step (~0.1 m) either way.
        Check(shortest > 2f - 0.15f && farthest < 3f + 0.15f && farthest - shortest > 0.4f,
            $"knocked {shortest:F2} … {farthest:F2} m by 20 seeds, expected spread over 2 … 3 m");

        // Running at it (+X, 4 m/s) knocks it 4 m farther; walking away 4 m/s, at most in place; sideways, as standing.
        float At(Vector2 velocity)
        {
            MobStore store = StandingMobs(MobKind.Skeleton, new Vector2(1.5f, 0f));
            return KnockedBy(store, kinds, senses with { PlayerVelocity = velocity }).X;
        }
        float still = At(Vector2.Zero), towards = At(new Vector2(4f, 0f)), away = At(new Vector2(-4f, 0f)), sideways = At(new Vector2(0f, 4f));
        Check(Mathf.Abs(towards - still - 4f) < 0.2f, $"running at it knocked it {towards:F2} m, standing {still:F2} m: expected 4 m farther");
        Check(away >= 0f && away < 0.15f, $"walking away knocked it {away:F2} m, expected none (never behind where it stood)");
        Check(Mathf.Abs(sideways - still) < 0.05f, $"walking sideways knocked it {sideways:F2} m, standing {still:F2} m");
    }

    [Test("Skeleton health: the first hit stuns, the second breaks it apart as a stomp does (no bounce); the other kinds take none")]
    private static void SkeletonHealthTwoHits()
    {
        var events = new System.Collections.Generic.List<MobEvent>();
        MobKindSettings[] kinds = MobKindSettings.Defaults();
        MobStore store = StandingMobs(MobKind.Skeleton, new Vector2(1.5f, 0f));
        var senses = new MobSenses { Player = Vector2.Zero, Heading = Mathf.Pi / 2f, PlayerRadius = 0.3f, PlayerHeight = 1.73f, Attack = HitAlongX };
        Check(store.Health[0] == 1f, $"a new skeleton has {store.Health[0]} health, expected 1");
        KnockedBy(store, kinds, senses);
        Check(store.Action[0] == MobAction.Stunned && store.Health[0] == 0.5f, $"after one hit: {store.Action[0]}, health {store.Health[0]}");
        store.Position[0] = new Vector2(1.5f, 0f); // back in reach
        int squashed = MobBrain.Decide(store, kinds, senses, StunDt, events);
        Check(store.Action[0] == MobAction.Squashed && !MobBody.Has(store, 0, kinds[(int)MobKind.Skeleton]),
            $"after two hits: {store.Action[0]}, expected broken apart (Squashed, no body)");
        Check(squashed == 0, $"the breaking hit counted {squashed} stomps: the player would bounce");
        Check(events.Count == 1 && events[0].What == MobEventKind.Squashed, $"the breaking hit told {string.Join(", ", events)}, expected one squash");
        Check(store.Flight[0] == Vector3.Zero && store.Lift[0] == 0f, "broken apart it still flies");
        DecideFrames(store, kinds, senses, (int)(kinds[(int)MobKind.Skeleton].SquashedSeconds / StunDt) + 2);
        Check(MobBrain.Gone(store, 0), "broken by hits it isn't gone after its squashed time");

        for (int k = 0; k < MobKinds.Count; k++)
        {
            if ((MobKind)k == MobKind.Skeleton)
                continue;
            MobStore other = StandingMobs((MobKind)k, new Vector2(1.5f, 0f));
            DecideFrames(other, kinds, senses, 3);
            Check(other.Health[0] == 1f && other.Action[0] != MobAction.Squashed, $"a hit {MobKinds.Name((MobKind)k)}: health {other.Health[0]}, {other.Action[0]}");
        }
    }

    [Test("Skeleton stun: a second hit restarts the 2 s; other kinds aren't stunned")]
    private static void SkeletonStunRestarts()
    {
        (MobStore store, MobKindSettings[] kinds) = MobsAt(MobKind.Skeleton, 1.5f);
        kinds[(int)MobKind.Skeleton].HitDamage = 0f; // so the second hit stuns, not breaks it
        MobSenses senses = StrafingJumper();
        DecideFrames(store, kinds, senses, 5);
        MobBrain.Decide(store, kinds, senses with { Attack = HitAlongX }, StunDt);
        DecideFrames(store, kinds, senses, 90); // 1.5 s
        store.Position[0] = new Vector2(1.5f, 0f); // back in reach after the knock
        MobBrain.Decide(store, kinds, senses with { Attack = HitAlongX }, StunDt);
        Check(store.Action[0] == MobAction.Stunned && Mathf.Abs(store.Left[0] - 2f) < 1e-5f, $"hit again: {store.Action[0]}, {store.Left[0]:F3} s left, expected 2 s");
        DecideFrames(store, kinds, senses, 110); // 3.35 s after the first hit
        Check(store.Action[0] == MobAction.Stunned, $"3.35 s after the first hit and 1.85 s after the second it does {store.Action[0]}");
        DecideFrames(store, kinds, senses, 12);
        Check(store.Action[0] != MobAction.Stunned, "2.05 s after the second hit it is still stunned");

        for (int k = 0; k < MobKinds.Count; k++)
        {
            if ((MobKind)k == MobKind.Skeleton)
                continue;
            (MobStore other, _) = MobsAt((MobKind)k, 1.5f);
            MobBrain.Decide(other, kinds, senses with { Attack = HitAlongX }, StunDt);
            Check(other.Action[0] != MobAction.Stunned, $"a {MobKinds.Name((MobKind)k)} was stunned");
        }
    }

    [Test("Mob events: a stun and a squash are told once, where the skeleton stands; a miss tells nothing")]
    private static void MobEventsOfHits()
    {
        var events = new System.Collections.Generic.List<MobEvent>();
        (MobStore store, MobKindSettings[] kinds) = MobsAt(MobKind.Skeleton, 1.5f, 3f);
        store.GroundHeight[0] = 0.7f;
        MobSenses senses = StrafingJumper();
        MobBrain.Decide(store, kinds, senses, StunDt, events);
        Check(events.Count == 0, $"no attack told {events.Count} events");
        MobBrain.Decide(store, kinds, senses with { Attack = HitAlongX }, StunDt, events);
        var at = new Vector3(store.Position[0].X, 0.7f, store.Position[0].Y);
        Check(events.Count == 1 && events[0] == new MobEvent(MobEventKind.Stunned, MobKind.Skeleton, at),
            $"the hit told {string.Join(", ", events)}, expected one stun at {at}");
        events.Clear();
        MobBrain.Decide(store, kinds, senses, StunDt, events);
        Check(events.Count == 0, $"standing stunned told {events.Count} events");

        var spot = new Vector2(5f, 3f);
        MobStore landed = StandingMobs(MobKind.Skeleton, spot);
        MobKindSettings skeleton = kinds[(int)MobKind.Skeleton];
        MobBrain.Decide(landed, kinds, Landing(spot, skeleton.Height - 0.05f, 0.1f), StompDt, events);
        Check(events.Count == 1 && events[0] == new MobEvent(MobEventKind.Squashed, MobKind.Skeleton, new Vector3(spot.X, 0f, spot.Y)),
            $"the stomp told {string.Join(", ", events)}, expected one squash at {spot}");
        events.Clear();
        MobBrain.Decide(landed, kinds, Landing(spot, skeleton.Height - 0.05f, 0.1f), StompDt, events);
        Check(events.Count == 0, $"landing on a flat one told {events.Count} events");
    }

    [Test("Sounds: the skeleton's 15 footsteps, rattle and oof and the attack's 13 wooshes load")]
    private static void SkeletonSoundsLoad()
    {
        foreach ((string name, int count) in new[] { ("skeleton_footstep", 15), ("woosh", 13), ("skeleton_rattle", 1), ("skeleton_oof", 1) })
        {
            AudioStreamRandomizer variants = SoundFiles.Variants(name, 1f);
            Check(variants.StreamsCount == count, $"{name}: {variants.StreamsCount} sounds, expected {count}");
            for (int n = 0; n < variants.StreamsCount; n++)
                Check(variants.GetStream(n) is AudioStreamWav { Data.Length: > 0 }, $"{name} {n + 1} is empty");
        }
    }

    [Test("Skeleton shock: the body shakes (a roll) within its amplitude both ways, strongest at the hit, upright at both ends")]
    private static void SkeletonShockShakes()
    {
        MobKindSettings skeleton = MobKindSettings.Defaults()[(int)MobKind.Skeleton];
        float amplitude = Mathf.DegToRad(skeleton.ShockRollDegrees), seconds = skeleton.StunSeconds;
        float minRoll = float.MaxValue, maxRoll = float.MinValue, early = 0f, late = 0f;
        for (float t = 0f; t <= seconds; t += StunDt)
        {
            MobPose pose = MobPose.ShockAt(seconds - t, skeleton);
            Check(pose with { Roll = 0f } == default, $"the shake at {t:F2} s moves more than the roll: {pose}");
            Check(Mathf.Abs(pose.Roll) <= amplitude + 1e-5f, $"shake roll {pose.Roll} at {t:F2} s beyond its amplitude {amplitude}");
            minRoll = Mathf.Min(minRoll, pose.Roll);
            maxRoll = Mathf.Max(maxRoll, pose.Roll);
            if (t < 0.5f)
                early = Mathf.Max(early, Mathf.Abs(pose.Roll));
            if (t > seconds - 0.5f)
                late = Mathf.Max(late, Mathf.Abs(pose.Roll));
        }
        Check(minRoll < -0.5f * amplitude && maxRoll > 0.5f * amplitude, $"the shake rolled {minRoll:F3} … {maxRoll:F3} rad, expected both ways");
        Check(late < 0.3f * early, $"the shake's last 0.5 s reach {late:F4} rad, its first {early:F4}: expected it to ease out");
        Check(MobPose.ShockAt(seconds, skeleton).IsZero && MobPose.ShockAt(0f, skeleton).IsZero, "the shake doesn't start and end upright");
        Check(MobPose.ShockStrength(seconds, skeleton) == 1f && MobPose.ShockStrength(0f, skeleton) == 0f
            && MobPose.ShockStrength(1f, skeleton) is > 0f and < 0.5f, "the shock's strength: 1 at the hit, easing to 0");
    }

    /// <summary>The angle (rad) between where two transforms put the direction <paramref name="v"/>.</summary>
    private static float TurnedBy(Transform3D a, Transform3D b, Vector3 v) => (a.Basis * v).AngleTo(b.Basis * v);

    [Test("Skeleton shock: the rig jitters every bone out of phase, flickers squash and stretch, jerks the arms out, eases out; the springs carry on")]
    private static void SkeletonShockRig()
    {
        MobKindSettings skeleton = MobKindSettings.Defaults()[(int)MobKind.Skeleton];
        Vector3[] pivots = MobMesh.LoadRig(MobKind.Skeleton).Pivots;
        Span<Transform3D> calmBones = stackalloc Transform3D[MobRig.BoneCount], shockBones = stackalloc Transform3D[MobRig.BoneCount];
        RigState calm = default, shocked = default;
        // Walking forward under the shock: the springs must not notice it.
        var walk = new RigDrive(new Vector2(0f, 1.2f), 0f, 0f, 0f);
        float seconds = skeleton.StunSeconds;
        int frames = (int)(seconds / StunDt);
        var most = new float[MobRig.BoneCount];
        float tallest = 0f, flattest = 0f, armsUp = 0f, early = 0f, late = 0f;
        bool outOfPhase = false;
        for (int n = 0; n < frames; n++)
        {
            float left = seconds - n * StunDt;
            MobRig.Animate(ref calm, walk, skeleton, StunDt);
            MobRig.Animate(ref shocked, walk with { Shock = MobPose.ShockStrength(left, skeleton), ShockSeed = 0.37f }, skeleton, StunDt);
            Check(calm.Gait == shocked.Gait && calm.Lean == shocked.Lean && calm.Head == shocked.Head && calm.Squash == shocked.Squash,
                $"frame {n}: the shock changed the springs");
            MobRig.Pose(calm, 0f, skeleton, pivots, calmBones);
            MobRig.Pose(shocked, 0f, skeleton, pivots, shockBones);
            float sum = 0f;
            for (int b = 0; b < MobRig.BoneCount; b++)
            {
                float turned = Mathf.Max(TurnedBy(calmBones[b], shockBones[b], Vector3.Up), TurnedBy(calmBones[b], shockBones[b], Vector3.Right));
                most[b] = Mathf.Max(most[b], turned);
                sum += turned;
            }
            if (n * StunDt < 0.3f)
                early = Mathf.Max(early, sum);
            if (n * StunDt > seconds - 0.3f)
                late = Mathf.Max(late, sum);
            // Out of phase: the legs (mirror images when calm) jitter differently.
            float legL = TurnedBy(calmBones[(int)RigBone.LegL], shockBones[(int)RigBone.LegL], Vector3.Up);
            float legR = TurnedBy(calmBones[(int)RigBone.LegR], shockBones[(int)RigBone.LegR], Vector3.Up);
            outOfPhase |= Mathf.Abs(legL - legR) > Mathf.DegToRad(1f);
            float height = shockBones[(int)RigBone.Torso].Basis.Y.Length() / calmBones[(int)RigBone.Torso].Basis.Y.Length();
            tallest = Mathf.Max(tallest, height);
            flattest = Mathf.Max(flattest, 1f / height);
            if (n * StunDt < 0.5f)
            {
                // The left hand (0.6 m out along the T-posed arm) higher than calm.
                Vector3 hand = pivots[(int)RigBone.ArmL] + new Vector3(0.6f, 0f, 0f);
                armsUp = Mathf.Max(armsUp, (shockBones[(int)RigBone.ArmL] * hand).Y - (calmBones[(int)RigBone.ArmL] * hand).Y);
            }
        }
        for (int b = 0; b < MobRig.BoneCount; b++)
            Check(most[b] > Mathf.DegToRad(1f) && most[b] < Mathf.DegToRad(60f),
                $"{(RigBone)b} turned at most {Mathf.RadToDeg(most[b]):F1}° under the shock, expected a jitter of a few degrees");
        Check(outOfPhase, "the legs jittered in step");
        Check(tallest > 1.02f && flattest > 1.02f, $"the torso's height ran {1f / flattest:F3} … {tallest:F3} of calm, expected squashes and stretches");
        Check(armsUp > 0.1f, $"the hand rose {armsUp:F3} m at most in the first 0.5 s, expected the arms jerked out");
        Check(late < 0.3f * early, $"the shock's last 0.3 s turned the bones {late:F3} rad, its first {early:F3}: expected it to ease out");

        // No shock: the pose is the calm one exactly.
        RigState after = shocked;
        MobRig.Animate(ref after, walk, skeleton, StunDt);
        MobRig.Animate(ref calm, walk, skeleton, StunDt);
        MobRig.Pose(calm, 0f, skeleton, pivots, calmBones);
        MobRig.Pose(after, 0f, skeleton, pivots, shockBones);
        for (int b = 0; b < MobRig.BoneCount; b++)
            Check(calmBones[b] == shockBones[b], $"{(RigBone)b} differs from calm once the shock is over");
    }

    [Test("Skeleton stun: attacks, stuns and the shock allocate nothing")]
    private static void SkeletonStunAllocatesNothing()
    {
        (MobStore store, MobKindSettings[] kinds) = MobsAt(MobKind.Skeleton, 0.8f, 1.5f, 2f, 3f, -1f, 8f);
        MobKindSettings skeleton = kinds[(int)MobKind.Skeleton];
        Vector3[] pivots = MobMesh.LoadRig(MobKind.Skeleton).Pivots;
        Span<Transform3D> bones = stackalloc Transform3D[MobRig.BoneCount];
        MobSenses senses = StrafingJumper();
        var attack = new PlayerAttack();
        for (int step = 0; step < 10; step++)
            MobBrain.Decide(store, kinds, senses, StunDt);
        int stunned = 0;
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int step = 0; step < 300; step++)
        {
            attack.Press(step % 70 == 0);
            bool hits = attack.Step(StunDt, 0.4f);
            MobBrain.Decide(store, kinds, senses with { Attack = hits ? HitAlongX : default }, StunDt);
            for (int i = 0; i < store.Count; i++)
            {
                MobPose pose = MobPose.Of(store, i, skeleton);
                MobRig.Animate(ref store.Rig[i], new RigDrive(store.Velocity[i], store.Heading[i], pose.Hop, store.Anticipation[i],
                    MobPose.ShockOf(store, i, skeleton), store.EchoDelay[i]), skeleton, StunDt);
                MobRig.Pose(store.Rig[i], store.Anticipation[i], skeleton, pivots, bones);
                if (store.Action[i] == MobAction.Stunned)
                    stunned++;
            }
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Check(allocated == 0, $"300 steps with attacks allocated {allocated} bytes");
        Check(stunned > 0, "no skeleton was stunned in the allocation test");
    }
}
