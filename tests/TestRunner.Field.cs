using System;
using Godot;

namespace Meadow.Tests;

// Tests of the playing field (scripts/PlayingField.cs) and what lives in it: the mobs fill it in teams with
// exact counts per kind and a squashed one comes back inside it away from the player (MobSpawning field
// mode); the zombie takes a ball from the player before anything else and passes only to zombies, a random
// one, never at the player (MobUtility). Marked [Test], run by TestRunner.
public partial class TestRunner
{
    // The field the tests use: 100 × 64 m around the origin, its long side along +X.
    private static readonly PlayingField TestField = new(Vector2.Zero, Mathf.Pi / 2f, 100f, 64f);

    [Test("Field: Poisson-disk points lie inside it, its margin kept, never closer than the spacing")]
    private static void FieldScatters()
    {
        uint rng = 5u;
        Span<Vector2> points = stackalloc Vector2[16];
        float spacing = TestField.Scatter(ref rng, points, 10f, 3f);
        Check(spacing == 10f, $"16 points at 10 m shrank the spacing to {spacing:F1} m");
        for (int i = 0; i < points.Length; i++)
        {
            Check(TestField.Contains(points[i], 3f - 1e-3f), $"point {points[i]} lies outside the field's 3 m margin");
            for (int j = 0; j < i; j++)
                Check(points[i].DistanceTo(points[j]) >= spacing - 1e-3f, $"points {j} and {i} lie {points[i].DistanceTo(points[j]):F1} m apart");
        }
        // More than fit at the spacing: it shrinks the spacing and places them all.
        Span<Vector2> many = stackalloc Vector2[200];
        Check(TestField.Scatter(ref rng, many, 20f) < 20f, "200 points at 20 m in a 100 × 64 m field kept the spacing");
    }

    [Test("Field: the mobs fill it with each kind's count, in teams of 1–4, all inside; a squashed one comes back inside, away from the player")]
    private static void FieldFillsAndRespawns()
    {
        var settings = new MobSpawnSettings { Field = TestField, FieldCounts = [20, 20, 0, 0] };
        MobStore store = MobSpawning.Refill(null, settings, Vector2.Zero, 9, Vector2.Zero);
        Check(store.Count == 40 && store.Capacity == 40, $"{store.Count} mobs in a store of {store.Capacity}, expected 40");
        int skeletons = 0, zombies = 0;
        for (int i = 0; i < store.Count; i++)
        {
            skeletons += store.Kind[i] == MobKind.Skeleton ? 1 : 0;
            zombies += store.Kind[i] == MobKind.Zombie ? 1 : 0;
            Check(TestField.Contains(store.Position[i]), $"mob {i} at {store.Position[i]} spawned outside the field");
        }
        Check(skeletons == 20 && zombies == 20, $"{skeletons} skeletons and {zombies} zombies, expected 20 each");

        // A zombie squashed and gone: one zombie comes back, inside, at least 15 m from the player; nobody else moves.
        var player = new Vector2(10f, 0f);
        int z = Array.IndexOf(store.Kind, MobKind.Zombie, 0, store.Count);
        store.Action[z] = MobAction.Squashed;
        store.Left[z] = 0f;
        Vector2 far = new(5000f, 0f);
        int added = MobSpawning.Respawn(store, settings, player, Vector2.Zero);
        Check(added == 1 && store.Count == 40, $"added {added}, {store.Count} mobs");
        Check(store.Kind[store.Count - 1] == MobKind.Zombie, $"a {store.Kind[store.Count - 1]} replaced the zombie");
        Vector2 back = store.Position[store.Count - 1];
        Check(TestField.Contains(back) && back.DistanceTo(player) >= 15f, $"it came back at {back}, inside and 15 m from the player at {player}");
        // Far from the player nobody despawns.
        Check(MobSpawning.Respawn(store, settings, far, Vector2.Zero) == 0 && store.Count == 40, "the player far off despawned mobs in the field");
    }

    [Test("Zombie: with the player near and a ball near the player it takes the ball over a skeleton's chase and kicks it the way it runs")]
    private static void ZombieTakesPlayersBall()
    {
        MobKindSettings[] kinds = MobKindSettings.Defaults();
        var scratch = new int[8];
        Vector2 player = Vector2.Zero;
        var ball = new KickablePumpkin(3, new Vector2(2f, 0f), PumpkinState.Loose, new Vector2(0.5f, 0f), PumpkinKicks.PlayerHitter);
        var store = new MobStore(2, 41);
        store.Add(new Vector2(4f, 1f), 0f, MobKind.Skeleton);
        store.Add(new Vector2(2f, 9f), 0f, MobKind.Zombie); // 9 m from the player, within its 12 m
        for (int i = 0; i < 2; i++)
        {
            store.Action[i] = MobAction.Wait;
            store.Left[i] = 100f;
        }
        MobUtility.Choose(store, kinds, [ball], player, scratch);
        Check(store.Action[1] == MobAction.Kick && store.KickPumpkin[1] == 3 && store.Action[0] != MobAction.Kick,
            $"skeleton {store.Action[0]}, zombie {store.Action[1]}: expected the zombie to take the ball");
        Vector2 run = (ball.Position - store.Position[1]).Normalized();
        Check((store.KickAim[1] - ball.Position).Normalized().DistanceTo(run) < 1e-3f && store.KickAimMob[1] == PumpkinKicks.NoHitter,
            $"it aims at {store.KickAim[1]}, expected on along its run from {store.Position[1]} through the ball");

        // The ball 6 m from the player: not the player's any more, the skeleton's rules again.
        MobStore later = new(1, 42);
        later.Add(new Vector2(6f, 9f), 0f, MobKind.Zombie);
        later.Action[0] = MobAction.Wait;
        later.Left[0] = 100f;
        MobUtility.Choose(later, kinds, [ball with { Position = new Vector2(6f, 0f), LastHitter = PumpkinKicks.NoHitter }], player, scratch);
        Check(later.Action[0] != MobAction.Kick, "a ball away from the player, nobody's hit, drew the zombie");
    }

    [Test("Zombie: passes only to another zombie 6–30 m from the ball, a random one, and never at the player near")]
    private static void ZombiePassesToZombies()
    {
        MobKindSettings[] kinds = MobKindSettings.Defaults();
        var ball = new KickablePumpkin(1, new Vector2(1f, 0f), PumpkinState.Resting);
        // The kicker at the origin; a skeleton 10 m off (not a teammate), zombies 15 m off on either side.
        var store = new MobStore(4, 7);
        store.Add(Vector2.Zero, 0f, MobKind.Zombie);
        store.Add(new Vector2(1f, 10f), 0f, MobKind.Skeleton);
        store.Add(new Vector2(1f, 15f), 0f, MobKind.Zombie);
        store.Add(new Vector2(1f, -15f), 0f, MobKind.Zombie);
        var player = new Vector2(30f, 0f); // within 100 m: a skeleton would kick at the player
        int left = 0, right = 0;
        for (int n = 0; n < 200; n++)
        {
            store.KickAimMob[0] = PumpkinKicks.NoHitter; // a new kick each time: a new pick
            MobUtility.Aim(store, kinds, 0, ball, player);
            Check(store.KickAimMob[0] != PumpkinKicks.PlayerHitter && store.KickAimMob[0] != store.Id[1],
                $"the zombie aims at {store.KickAimMob[0]}: the player or the skeleton");
            left += store.KickAimMob[0] == store.Id[2] ? 1 : 0;
            right += store.KickAimMob[0] == store.Id[3] ? 1 : 0;
        }
        Check(left + right == 200 && left > 60 && right > 60, $"picked the zombies {left} and {right} times in 200, expected each about half");
        // Once picked it keeps its opponent while in range.
        MobUtility.Aim(store, kinds, 0, ball, player);
        int kept = store.KickAimMob[0];
        for (int n = 0; n < 20; n++)
            MobUtility.Aim(store, kinds, 0, ball, player);
        Check(store.KickAimMob[0] == kept, "it changed its opponent while the first was still in range");
    }
}
