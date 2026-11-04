using System;
using Godot;

namespace Meadow.Tests;

// Tests of the goalies (scripts/MobGoalie.cs): a soccer team of each kind with its goalie at its goal,
// replaced there; the goalie steps into the ball's way, keeps its box at the field players' speed, jumps at a high
// ball, takes a ball in its zone from a field player and kicks it toward the field centre; drawn larger.
// Marked [Test], run by TestRunner.
public partial class TestRunner
{
    // A rotated, shifted field: the store holds scene positions, the field world ones.
    private static readonly PlayingField GoalieField = new(new Vector2(300f, -200f), 0.6f, 100f, 64f);
    private static readonly Vector2 GoalieOffset = new(250f, -150f);

    [Test("Goalies: each team is 10 field players and a goalie, the skeleton's at the goal ahead, the zombie's behind, 1.5x large; a lost goalie comes back at its goal")]
    private static void GoaliesFillAndRespawn()
    {
        var settings = new MobSpawnSettings { Field = GoalieField };
        MobStore store = MobSpawning.Refill(null, settings, Vector2.Zero, 5, GoalieOffset);
        int skeletons = 0, zombies = 0, goalies = 0;
        for (int i = 0; i < store.Count; i++)
        {
            skeletons += store.Kind[i] == MobKind.Skeleton ? 1 : 0;
            zombies += store.Kind[i] == MobKind.Zombie ? 1 : 0;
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

        int keeper = Array.IndexOf(store.Goal, 1, 0, store.Count);
        store.Action[keeper] = MobAction.Squashed;
        store.Left[keeper] = 0f;
        Check(MobSpawning.Respawn(store, settings, Vector2.Zero, GoalieOffset) == 1, "the goalie was not replaced");
        int back = Array.IndexOf(store.Goal, 1, 0, store.Count);
        Check(back >= 0 && store.Kind[back] == MobKind.Zombie && store.Scale[back] == MobGoalie.Scale
            && store.Position[back].DistanceTo(MobGoalie.Home(GoalieField, 1) - GoalieOffset) < 1e-3f, "the new goalie is not the zombie at its goal");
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

    [Test("Goalies: jump at a ball coming in high, soon and near enough; not at a low or distant one")]
    private static void GoalieJumps()
    {
        float top = 1.6f * MobGoalie.Scale;
        var high = new KickablePumpkin(1, Vector2.Zero, PumpkinState.Flying) { Height = 2.5f };
        Check(MobGoalie.ShouldJump(high, 0.2f, 1f, top, 0f), "a ball 2.5 m up in 0.2 s: no jump");
        Check(!MobGoalie.ShouldJump(high with { Height = 0.3f }, 0.2f, 1f, top, 0f), "jumped at a low ball");
        Check(!MobGoalie.ShouldJump(high, 1.5f, 1f, top, 0f), "jumped 1.5 s early");
        Check(!MobGoalie.ShouldJump(high, 0.2f, 5f, top, 0f), "jumped at a ball 5 m to the side");
        Check(!MobGoalie.ShouldJump(high with { Height = 9f }, 0.2f, 1f, top, 0f), "jumped at a ball out of reach");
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
        // A low shot crossing far to the side: it runs there at the run speed, staying in the box.
        var shot = new KickablePumpkin(1, Scene(30f, 9f), PumpkinState.Loose, -inward * 6f, 7) { Height = 0f };
        const float dt = 1f / 60f;
        float fastest = 0f;
        for (int frame = 0; frame < 60; frame++)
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
        var scratch = new int[8];
        MobUtility.Choose(store, kinds, [lying], new Vector2(1e4f, 0f), scratch, 0f, 0f, null, GoalieOffset);
        Check(store.Action[f] == MobAction.Kick, $"without the field the player took nothing: {store.Action[f]}");
        MobUtility.Choose(store, kinds, [lying], new Vector2(1e4f, 0f), scratch, 0f, 0f, GoalieField, GoalieOffset);
        Check(store.Action[g] == MobAction.Kick && store.KickPumpkin[g] == 3 && store.Action[f] != MobAction.Kick,
            $"the goalie ({store.Action[g]}) did not take the ball from the field player ({store.Action[f]})");
        Check(store.KickAim[g].DistanceTo(GoalieField.Centre - GoalieOffset) < 1e-3f, $"aimed at {store.KickAim[g]}, not the field centre");
        // Outside its zone it leaves the ball alone.
        store = new MobStore(1, 3);
        g = store.Add(Scene(MobGoalie.GuardDepth, 0f), 0f, MobKind.Skeleton);
        MobGoalie.Appoint(store, g, 0);
        MobUtility.Choose(store, kinds, [lying with { Position = Scene(15f, 0f) }], new Vector2(1e4f, 0f), scratch, 0f, 0f, GoalieField, GoalieOffset);
        Check(store.Action[g] == MobAction.Guard, $"went for a ball 15 m out: {store.Action[g]}");
    }

    [Test("Goalies: drawn and bodied 1.5x; a shot doesn't stun one")]
    private static void GoalieSizeAndShots()
    {
        var buffer = new float[Mobs.InstanceFloats];
        Mobs.PackInstance(buffer, 0, 0f, 0f, 0f, 0.4f, default, 0f, MobGoalie.Scale);
        Check(Mathf.Abs(new Vector3(buffer[0], buffer[4], buffer[8]).Length() - MobGoalie.Scale) < 1e-5f
            && Mathf.Abs(buffer[5] - MobGoalie.Scale) < 1e-5f, "the upright instance is not 1.5x");
        Mobs.PackInstance(buffer, 0, 0f, 0f, 0f, 0.4f, new MobPose(Hop: 0.3f, Pitch: 0.2f), 0f, MobGoalie.Scale);
        Check(Mathf.Abs(new Vector3(buffer[1], buffer[5], buffer[9]).Length() - MobGoalie.Scale) < 1e-4f, "the posed instance is not 1.5x");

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
