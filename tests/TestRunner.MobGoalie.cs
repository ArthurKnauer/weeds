using System;
using Godot;

namespace Meadow.Tests;

// Tests of the goalies (scripts/MobGoalie.cs): a soccer team of each kind with its goalie at its goal;
// the goalie steps into the ball's way, keeps its box at the field players' speed, jumps at a high
// ball, takes a ball in its zone from a field player and kicks it toward the field centre; drawn larger.
// Marked [Test], run by TestRunner.
public partial class TestRunner
{
    // A rotated, shifted field: the store holds scene positions, the field world ones.
    private static readonly PlayingField GoalieField = new(new Vector2(300f, -200f), 0.6f, 100f, 64f);
    private static readonly Vector2 GoalieOffset = new(250f, -150f);

    [Test("Goalies: a block that bounces the ball tells a bounce at its speed (the sound); a catch or a roll tells none")]
    private static void GoalieBlockBounces()
    {
        Check(Pumpkins.KeeperBounceSpeed(false, 12f) == 12f, "a blocked shot told no bounce at its speed");
        Check(Pumpkins.KeeperBounceSpeed(true, 12f) == null, "a caught ball bounced");
        Check(Pumpkins.KeeperBounceSpeed(false, 0.1f) == null, "a roll against the goalie bounced");
    }

    [Test("Goalies: each team is 10 field players and a goalie, the skeleton's at the goal ahead, the zombie's behind, 1.5x large")]
    private static void GoaliesFill()
    {
        var settings = new MobSpawnSettings { Field = GoalieField };
        MobStore store = MobSpawning.Refill(null, settings, Vector2.Zero, 5, GoalieOffset);
        int skeletons = 0, zombies = 0, goalies = 0;
        for (int i = 0; i < store.Count; i++)
        {
            skeletons += store.Kind[i] == MobKind.Skeleton ? 1 : 0;
            zombies += store.Kind[i] == MobKind.Zombie ? 1 : 0;
            if (store.Goal[i] >= 0)
                Check(MobKinds.IsSkeletal(store.Kind[i]), $"a {store.Kind[i]} keeps a goal");
            if (store.Goal[i] < 0)
            {
                Check(store.Scale[i] == 1f, $"field player {i} drawn at {store.Scale[i]}");
                continue;
            }
            goalies++;
            Check(store.Kind[i] == MobGoalie.Keepers[store.Goal[i]], $"a {store.Kind[i]} keeps goal {store.Goal[i]}");
            Check(store.Scale[i] == MobGoalie.Scale && store.Action[i] == MobAction.Guard, $"goalie {i}: scale {store.Scale[i]}, {store.Action[i]}");
            Check(store.Position[i].DistanceTo(MobGoalie.Home(GoalieField, store.Goal[i]) - GoalieOffset) < 1e-3f, $"goalie {i} not at home");
        }
        Check(skeletons == 11 && zombies == 11 && goalies == 2, $"{skeletons} skeletons, {zombies} zombies, {goalies} goalies");
    }

    [Test("Goalies: stand where a ball coming at the goal crosses, between the goal and a ball nearby, else at home; the box's edge caps it")]
    private static void GoalieTargets()
    {
        Vector2 Scene(float depth, float across) => MobGoalie.At(GoalieField, 0, depth, across) - GoalieOffset;
        (_, Vector2 inward) = MobGoalie.GoalOf(GoalieField, 0);
        Vector2 side = new(-inward.Y, inward.X);
        // Coming at the goal from 20 m out, drifting to cross 3 m to the side.
        var shot = new KickablePumpkin(1, Scene(20f, 0f), PumpkinState.Loose, -inward * 9f + side * (3f * 9f / 18f), 7);
        Vector2 target = MobGoalie.Target(GoalieField, 0, [shot], GoalieOffset, out int ball, out float seconds);
        (float depth, float across) = MobGoalie.Local(GoalieField, 0, target);
        Check(ball == 0 && Mathf.Abs(seconds - 2f) < 1e-3f && Mathf.Abs(depth - MobGoalie.GuardDepth) < 1e-3f && Mathf.Abs(across - 3f) < 1e-3f,
            $"for the shot: depth {depth}, across {across}, in {seconds} s");
        // Going away: on the line from the goal's middle to it.
        var away = shot with { Velocity = inward * 9f, Position = Scene(10f, 5f) };
        (depth, across) = MobGoalie.Local(GoalieField, 0, MobGoalie.Target(GoalieField, 0, [away], GoalieOffset, out _, out seconds));
        Check(float.IsPositiveInfinity(seconds) && Mathf.Abs(across - 1f) < 1e-3f, $"for a ball going away: across {across} (expected 1), {seconds} s");
        // A shot far wide stays on the box's edge; none at all: home.
        var wide = shot with { Velocity = -inward * 9f + side * 4f };
        (_, across) = MobGoalie.Local(GoalieField, 0, MobGoalie.Target(GoalieField, 0, [wide with { Position = Scene(4f, 7.5f) }], GoalieOffset, out _, out _));
        Check(Mathf.Abs(across) <= MobGoalie.BoxHalfWidth + 1e-3f, $"across {across} beyond the box");
        Check(MobGoalie.Target(GoalieField, 0, [], GoalieOffset, out ball, out _) == MobGoalie.Home(GoalieField, 0) && ball < 0, "no ball: not at home");
    }

    [Test("Goalies: the hesitation sways with time to spare, none by 1 s before the ball, and never beyond the slack the goalie can run")]
    private static void GoalieSwayShape()
    {
        uint rng = 12345u;
        Vector3 sway = MobGoalie.DrawSway(ref rng);
        float peak = 0f, lowest = 0f, highest = 0f;
        for (float t = MobGoalie.SwayFull; t < 6f; t += 0.01f)
        {
            float o = MobGoalie.SwayOffset(sway, t, 2.5f, 0f);
            peak = MathF.Max(peak, MathF.Abs(o));
            lowest = MathF.Min(lowest, o);
            highest = MathF.Max(highest, o);
        }
        Check(lowest < -0.2f && highest > 0.2f && peak <= MobGoalie.SwayWidth + 1e-4f, $"the sway ran {lowest} … {highest} m");
        for (float t = 0f; t <= MobGoalie.SwaySettle; t += 0.05f)
            Check(MobGoalie.SwayOffset(sway, t, 2.5f, 0f) == 0f, $"still swaying {t} s before the ball");
        Check(MobGoalie.SwayOffset(sway, float.PositiveInfinity, 2.5f, 0f) == 0f, "swayed for no shot");
        // It shrinks on the way in: the envelope between full and settle never exceeds the earlier peak.
        float inner = 0f;
        for (float t = MobGoalie.SwaySettle; t < MobGoalie.SwaySettle + 0.5f; t += 0.01f)
            inner = MathF.Max(inner, MathF.Abs(MobGoalie.SwayOffset(sway, t, 2.5f, 0f)));
        Check(inner < 0.5f * MobGoalie.SwayWidth, $"half a second from settling the sway is still {inner} m");
        // No slack, no sway; a little slack: at most its share.
        Check(MobGoalie.SwayOffset(sway, 2f, 2.5f, 2.5f * (2f - MobGoalie.JumpLead)) == 0f, "swayed with no slack");
        float tight = 0f;
        for (float t = 1.5f; t < 2.5f; t += 0.01f)
            tight = MathF.Max(tight, MathF.Abs(MobGoalie.SwayOffset(sway, t, 2.5f, 2.5f * (t - MobGoalie.JumpLead) - 1f)));
        Check(tight <= MobGoalie.SwayShare * 1f + 1e-4f, $"swayed {tight} m with 1 m of slack");
        // Each shot draws its own, deterministically.
        uint again = 12345u;
        Check(MobGoalie.DrawSway(ref again) == sway, "the draw is not deterministic");
        Check(MobGoalie.DrawSway(ref rng) != sway, "two shots swayed the same");
    }

    [Test("Goalies: a hesitating goalie still reaches the spot a straight run would (both kinds' speeds, near and far starts), and sways side to side with time to spare")]
    private static void GoalieHesitatesButArrives()
    {
        (_, Vector2 inward) = MobGoalie.GoalOf(GoalieField, 0);
        Vector2 Scene(float depth, float across) => MobGoalie.At(GoalieField, 0, depth, across) - GoalieOffset;
        var senses = new MobSenses { Field = GoalieField, WorldOffset = GoalieOffset, Player = new Vector2(1e4f, 0f) };
        MobKindSettings[] kinds = MobKindSettings.Defaults();
        const float dt = 1f / 60f;
        bool swayed = false;
        foreach (MobKind kind in new[] { MobKind.Skeleton, MobKind.Zombie })
        foreach (float start in new[] { 0f, 1.5f, -3f, 4f })
        foreach (float crossAt in new[] { 0.5f, -2f })
        foreach (int seed in new[] { 1, 2, 3 })
        {
            var store = new MobStore(2, seed);
            int g = store.Add(Scene(MobGoalie.GuardDepth, start), 0f, kind);
            MobGoalie.Appoint(store, g, 0);
            float speed = kinds[(int)kind].KickRunSpeed * MobGoalie.SpeedFactor;
            const float shotSpeed = 9f;
            // Stop before the ball reaches the goalie's zone (then it is a ball to clear, not to guard against).
            float total = 3.4f, stop = 0.7f;
            var shot = new KickablePumpkin(1, Scene(MobGoalie.GuardDepth + shotSpeed * total, crossAt), PumpkinState.Loose, -inward * shotSpeed, 7) { Height = 0f };
            Vector2 spot = Scene(MobGoalie.GuardDepth, crossAt);
            float d0 = store.Position[g].DistanceTo(spot);
            float lowest = float.MaxValue, highest = float.MinValue;
            float distanceAtLead = -1f;
            for (float t = total; t > stop; t -= dt)
            {
                MobBrain.Decide(store, kinds, senses with { Balls = [shot], BallCount = 1 }, dt);
                store.Position[g] += store.Desired[g];
                shot = shot with { Position = shot.Position + shot.Velocity * dt };
                float across = MobGoalie.Local(GoalieField, 0, store.Position[g] + GoalieOffset).Across;
                if (t > MobGoalie.SwayFull) { lowest = MathF.Min(lowest, across); highest = MathF.Max(highest, across); }
                distanceAtLead = store.Position[g].DistanceTo(spot);
            }
            float straight = MathF.Max(0f, d0 - speed * (total - stop));
            Check(distanceAtLead <= straight + 0.15f, $"{kind} from {start} to {crossAt}, seed {seed}: {distanceAtLead} m off the spot, a straight run {straight} (at {stop} s)");
            swayed |= highest - lowest > 0.3f && d0 < 0.5f && speed * total > 6f && kind == MobKind.Skeleton;
        }
        Check(swayed, "a goalie with time to spare never swayed side to side");
    }

    [Test("Goalies: the jump's top reaches the crossbar (hands up), whatever the goalie's height")]
    private static void GoalieReachIsAtTheBar()
    {
        foreach (float body in new[] { 1.432f * 1.125f, 1.8f, 2.4f })
        {
            float reach = MobGoalie.MaxReach(body, MobGoalie.Scale);
            Check(Mathf.Abs(reach - GoalLayout.Height) < 1e-3f, $"body {body}: reach {reach}, crossbar {GoalLayout.Height}");
        }
        // The take-off speed gives that height under the mobs' gravity.
        float top = 1.432f * MobGoalie.Scale, speed = MobGoalie.JumpSpeed(top, MobGoalie.Scale);
        float apex = speed * speed / (2f * MobBrain.Gravity);
        Check(Mathf.Abs(top + MobGoalie.HandsReach * MobGoalie.Scale + apex - MobGoalie.MaxReach(top, MobGoalie.Scale)) < 1e-3f, "jump speed and reach disagree");
    }

    [Test("Goalies: a shot beside the crossbar still makes it jump toward it")]
    private static void GoalieAlwaysTries()
    {
        float top = 1.432f * MobGoalie.Scale, bar = GoalLayout.Height;
        var shot = new KickablePumpkin(1, Vector2.Zero, PumpkinState.Flying) { Height = bar + 0.3f };
        Check(MobGoalie.MaxReach(top, MobGoalie.Scale) < shot.Height, "the shot is within reach: bad test");
        Check(MobGoalie.ShouldJump(shot, 0.2f, top, 0f), "no jump at a shot just under the bar");
        Check(!MobGoalie.ShouldJump(shot with { Height = bar + 2f }, 0.2f, top, 0f), "jumped at a ball over the bar");
    }

    [Test("Goalies: raising maximum reach preserves the original jump trigger and 0.4 second timing")]
    private static void GoalieOriginalJumpTiming()
    {
        float top = 1.432f * MobGoalie.Scale;
        foreach (float height in new[] { 0.2f, 1f, 3f, GoalLayout.Height, GoalLayout.Height + 2f })
        foreach (float seconds in new[] { 0.1f, 0.39f, 0.41f, 0.6f, 0.9f })
        {
            var ball = new KickablePumpkin(1, Vector2.Zero, PumpkinState.Flying) { Height = height };
            bool original = seconds <= 0.4f && height > 0.5f * top && height < GoalLayout.Height + PumpkinKicks.Radius;
            Check(MobGoalie.ShouldJump(ball, seconds, top, 0f) == original,
                $"jump trigger changed for a {height} m shot {seconds} s away");
        }
    }

    [Test("Goalies: the simulated jump reaches the crossbar at different frame steps")]
    private static void GoalieSimulatedApex()
    {
        foreach (float dt in new[] { 1f / 30f, 1f / 60f, 1f / 120f })
        {
            var store = new MobStore(1, 1);
            int i = store.Add(Vector2.Zero, 0f, MobKind.Skeleton);
            float top = 1.432f * MobGoalie.Scale, highest = 0f;
            store.Flight[i] = Vector3.Up * MobGoalie.JumpSpeed(top, MobGoalie.Scale, dt);
            for (int n = 0; n < 300 && store.Flight[i] != Vector3.Zero; n++)
            {
                MobBrain.Fly(store, i, store.Lift[i], dt);
                highest = MathF.Max(highest, top + MobGoalie.HandsReach * MobGoalie.Scale + store.Lift[i]);
            }
            Check(MathF.Abs(highest - GoalLayout.Height) < 0.003f, $"{dt:0.0000} s step reached only {highest:0.000} m");
        }
    }

    [Test("Goalies: jump at a ball coming in high and soon; not at a low or distant one, nor one over the bar")]
    private static void GoalieJumps()
    {
        float top = 1.6f * MobGoalie.Scale;
        var high = new KickablePumpkin(1, Vector2.Zero, PumpkinState.Flying) { Height = 2.5f };
        Check(MobGoalie.ShouldJump(high, 0.2f, top, 0f), "a ball 2.5 m up in 0.2 s: no jump");
        Check(!MobGoalie.ShouldJump(high with { Height = 0.3f }, 0.2f, top, 0f), "jumped at a low ball");
        Check(!MobGoalie.ShouldJump(high, 1.5f, top, 0f), "jumped 1.5 s early");
        Check(!MobGoalie.ShouldJump(high with { Height = 9f }, 0.2f, top, 0f), "jumped at a ball over the bar");
    }

    [Test("Goalies: guarding keeps the box at the field players' run speed, jumps for a high shot, and takes a ball in its zone from a field player, aiming at the field centre")]
    private static void GoalieGuardsAndClears()
    {
        MobKindSettings[] kinds = MobKindSettings.Defaults();
        var store = new MobStore(2, 3);
        int g = store.Add(MobGoalie.Home(GoalieField, 0) - GoalieOffset, 0f, MobKind.Skeleton);
        MobGoalie.Appoint(store, g, 0);
        (_, Vector2 inward) = MobGoalie.GoalOf(GoalieField, 0);
        Vector2 side = new(-inward.Y, inward.X);
        Vector2 Scene(float depth, float across) => MobGoalie.At(GoalieField, 0, depth, across) - GoalieOffset;
        var senses = new MobSenses { Field = GoalieField, WorldOffset = GoalieOffset, Player = new Vector2(1e4f, 0f) };
        float limit = kinds[(int)MobKind.Skeleton].KickRunSpeed * MobGoalie.SpeedFactor;
        // A low shot crossing far to the side (beyond the box, within the threat margin): it runs there at the run speed, staying in the box.
        var shot = new KickablePumpkin(1, Scene(30f, MobGoalie.BoxHalfWidth + 1.5f), PumpkinState.Loose, -inward * 30f, 7) { Height = 0f }; // under 1 s away: no hesitation
        const float dt = 1f / 60f;
        float fastest = 0f;
        for (int frame = 0; frame < 90; frame++)
        {
            MobBrain.Decide(store, kinds, senses with { Balls = [shot], BallCount = 1 }, dt);
            fastest = Mathf.Max(fastest, store.Desired[g].Length() / dt);
            store.Position[g] += store.Desired[g];
            (float d, float a) = MobGoalie.Local(GoalieField, 0, store.Position[g] + GoalieOffset);
            Check(d >= MobGoalie.DepthMin - 1e-3f && d <= MobGoalie.DepthMax + 1e-3f && Mathf.Abs(a) <= MobGoalie.BoxHalfWidth + 1e-3f,
                $"frame {frame}: left the box (depth {d}, across {a})");
        }
        (_, float reached) = MobGoalie.Local(GoalieField, 0, store.Position[g] + GoalieOffset);
        Check(Mathf.Abs(reached - MobGoalie.BoxHalfWidth) < 0.05f, $"ran to across {reached}, expected the box's edge");
        Check(fastest > 0.95f * limit && fastest <= limit + 1e-3f, $"ran at {fastest} m/s, expected {limit}");

        // A high shot about to reach it: it jumps.
        store.Position[g] = Scene(MobGoalie.GuardDepth, 0f);
        var lob = new KickablePumpkin(2, Scene(MobGoalie.GuardDepth + 3f, 0f), PumpkinState.Flying, -inward * 12f, 7) { Height = 2.6f };
        MobBrain.Decide(store, kinds, senses with { Balls = [lob], BallCount = 1 }, dt);
        Check(store.Flight[g].Y > 0f, "no jump at a high shot 0.25 s away");

        // A ball lying in its zone that a field player goes for: the goalie takes it, aiming at the field centre.
        store = new MobStore(2, 3);
        g = store.Add(Scene(MobGoalie.GuardDepth, 0f), 0f, MobKind.Skeleton);
        MobGoalie.Appoint(store, g, 0);
        int f = store.Add(Scene(8f, 0f), 0f, MobKind.Skeleton);
        var lying = new KickablePumpkin(3, Scene(6f, 2f), PumpkinState.Resting, Repick: true);
        MobGoalie.ChooseClearances(store, senses with { Balls = [lying], BallCount = 1 });
        Check(store.Action[g] == MobAction.Clear && store.KickPumpkin[g] == 3 && store.Action[f] != MobAction.Clear,
            "the goalie did not take its zone's ball");
        // Outside its zone it leaves the ball alone.
        store = new MobStore(1, 3);
        g = store.Add(Scene(MobGoalie.GuardDepth, 0f), 0f, MobKind.Skeleton);
        MobGoalie.Appoint(store, g, 0);
        MobGoalie.ChooseClearances(store, senses with { Balls = [lying with { Position = Scene(15f, 0f) }], BallCount = 1 });
        Check(store.Action[g] == MobAction.Guard, $"went for a ball 15 m out: {store.Action[g]}");
    }

    [Test("Goalies: drawn and bodied 1.5x; a shot doesn't stun one")]
    private static void GoalieSizeAndShots()
    {
        var buffer = new float[Mobs.InstanceFloats];
        Mobs.PackInstance(buffer, 0, 0f, 0f, 0f, 0.4f, default, MobGoalie.Scale);
        Check(Mathf.Abs(new Vector3(buffer[0], buffer[4], buffer[8]).Length() - MobGoalie.Scale) < 1e-5f
            && Mathf.Abs(buffer[5] - MobGoalie.Scale) < 1e-5f, "the upright instance is not the goalie scale");
        Mobs.PackInstance(buffer, 0, 0f, 0f, 0f, 0.4f, new MobPose(Hop: 0.3f, Pitch: 0.2f), MobGoalie.Scale);
        Check(Mathf.Abs(new Vector3(buffer[1], buffer[5], buffer[9]).Length() - MobGoalie.Scale) < 1e-4f, "the posed instance is not the goalie scale");

        MobKindSettings[] kinds = MobKindSettings.Defaults();
        MobKindSettings skeleton = kinds[(int)MobKind.Skeleton];
        var store = new MobStore(1, 1);
        int g = store.Add(Vector2.Zero, 0f, MobKind.Skeleton);
        MobGoalie.Appoint(store, g, 0);
        MobBody body = MobBody.Of(store, g, skeleton, Vector2.Zero);
        Check(Mathf.Abs(body.Radius - skeleton.Radius * MobGoalie.Scale) < 1e-5f && Mathf.Abs(body.Top - body.Bottom - skeleton.Height * MobGoalie.Scale) < 1e-5f,
            $"body {body.Radius} x {body.Top - body.Bottom}");
        Check(!MobBrain.StunFrom(store, g, skeleton, new Vector2(3f, 0f), new Vector2(-15f, 0f)) && store.Action[g] == MobAction.Guard,
            "a shot stunned the goalie");
    }
}
