using System;
using System.Threading.Tasks;
using Godot;

namespace Meadow.Tests;

// Tests of the playing field (scripts/PlayingField.cs) and what lives in it: the teams fill it with exact
// counts per kind, the mummies the band round it (MobSpawning field mode), and nobody comes or goes; the
// zombie passes only to zombies, a random one (MobUtility). (The zombie's steal and the respawn of squashed
// mobs went on 2026-11-05.) Marked [Test], run by TestRunner.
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

    [Test("Field: the teams fill it with each kind's count, all inside; the mummies the band 5–25 m round it; nobody comes or goes")]
    private static void FieldFills()
    {
        var settings = new MobSpawnSettings { Field = TestField, FieldCounts = [20, 20, 6] };
        MobStore store = MobSpawning.Refill(null, settings, Vector2.Zero, 9, Vector2.Zero);
        Check(store.Count == 46 && store.Capacity == 46, $"{store.Count} mobs in a store of {store.Capacity}, expected 46");
        Span<int> have = stackalloc int[MobKinds.Count];
        for (int i = 0; i < store.Count; i++)
        {
            have[(int)store.Kind[i]]++;
            if (MobKinds.KeepsOffPitch(store.Kind[i]))
                Check(!TestField.Contains(store.Position[i], -5f + 1e-3f) && TestField.Contains(store.Position[i], -25f - 1e-3f),
                    $"mummy {i} at {store.Position[i]} spawned outside the band 5–25 m round the field");
            else
                Check(TestField.Contains(store.Position[i]), $"mob {i} at {store.Position[i]} spawned outside the field");
        }
        Check(have[(int)MobKind.Skeleton] == 20 && have[(int)MobKind.Zombie] == 20 && have[(int)MobKind.Mummy] == 6,
            $"{have[0]} skeletons, {have[1]} zombies and {have[2]} mummies, expected 20, 20 and 6");

        // Nobody despawns or respawns in the field, near the player or far from it.
        Check(MobSpawning.Respawn(store, settings, new Vector2(10f, 0f)) == 0 && store.Count == 46, "a respawn in the field changed the mobs");
        Check(MobSpawning.Respawn(store, settings, new Vector2(5000f, 0f)) == 0 && store.Count == 46, "the player far off despawned mobs in the field");
    }

    [Test("Field: points round it fill the band evenly, all four sides, never in it")]
    private static void FieldPointsAround()
    {
        uint rng = 17u;
        int[] sides = new int[4];
        for (int n = 0; n < 4000; n++)
        {
            Vector2 p = TestField.RandomPointAround(ref rng, 5f, 25f);
            Check(!TestField.Contains(p, -5f + 1e-3f) && TestField.Contains(p, -25f - 1e-3f), $"{p} lies outside the band 5–25 m round the field");
            Vector2 d = p - TestField.Centre;
            float along = d.Dot(TestField.Along), across = d.Dot(TestField.Across);
            // The long sides' strips reach past the ends' (the corners); the ends' lie between them, 5 m beyond the width.
            sides[MathF.Abs(across) > 0.5f * TestField.Width + 5f ? (across > 0f ? 0 : 1) : (along > 0f ? 2 : 3)]++;
        }
        // By area: the long sides 150 × 20 m each (with the corners), the ends 20 × 74 m each.
        float total = 2f * 150f * 20f + 2f * 20f * 74f;
        for (int side = 0; side < 4; side++)
        {
            float expected = 4000f * (side < 2 ? 150f * 20f : 20f * 74f) / total;
            Check(MathF.Abs(sides[side] - expected) < 0.15f * expected, $"side {side} got {sides[side]} points, expected about {expected:F0}");
        }
        Check(TestField.Nearest(new Vector2(80f, 50f)).DistanceTo(new Vector2(50f, 32f)) < 1e-4f, $"the corner nearest (80, 50) is {TestField.Nearest(new Vector2(80f, 50f))}");
        Check(TestField.Nearest(new Vector2(10f, 40f), 2f).DistanceTo(new Vector2(10f, 34f)) < 1e-4f,
            $"the field widened by 2 m is nearest (10, 40) at {TestField.Nearest(new Vector2(10f, 40f), 2f)}");
        Check(TestField.Nearest(new Vector2(10f, 4f)).DistanceTo(new Vector2(10f, 4f)) < 1e-4f, "a point in the field isn't its own nearest");
    }

    [Test("Zombie: passes only to another zombie 6–30 m from the ball, a random one")]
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
        int left = 0, right = 0;
        for (int n = 0; n < 200; n++)
        {
            store.KickAimMob[0] = PumpkinKicks.NoHitter; // a new kick each time: a new pick
            MobUtility.Aim(store, kinds, 0, ball);
            Check(store.KickAimMob[0] != PumpkinKicks.PlayerHitter && store.KickAimMob[0] != store.Id[1],
                $"the zombie aims at {store.KickAimMob[0]}: the player or the skeleton");
            left += store.KickAimMob[0] == store.Id[2] ? 1 : 0;
            right += store.KickAimMob[0] == store.Id[3] ? 1 : 0;
        }
        Check(left + right == 200 && left > 60 && right > 60, $"picked the zombies {left} and {right} times in 200, expected each about half");
        // Once picked it keeps its opponent while in range.
        MobUtility.Aim(store, kinds, 0, ball);
        int kept = store.KickAimMob[0];
        for (int n = 0; n < 20; n++)
            MobUtility.Aim(store, kinds, 0, ball);
        Check(store.KickAimMob[0] == kept, "it changed its opponent while the first was still in range");
    }

    [Test("Ball: one pumpkin, 0.55 m across, lies on the centre spot once the field is placed")]
    private async Task BallOnTheCentreSpot()
    {
        Node main = GD.Load<PackedScene>("res://scenes/main.tscn").Instantiate();
        AddChild(main);
        try
        {
            var pumpkins = main.GetNode<Pumpkins>("Mobs/Pumpkins");
            for (int frame = 0; frame < 8 && pumpkins.Count == 0; frame++)
                await NextFrame();
            Check(pumpkins.Count == 1, $"{pumpkins.Count} balls, expected one");
            PlayingField field = pumpkins.Goals!.Field!;
            var ball = pumpkins.GetNode<RigidBody3D>("Pumpkin0");
            Vector2 at = WorldOrigin.ToWorld(ball.GlobalPosition);
            Check(at.DistanceTo(field.Centre) < 0.05f, $"the ball lies at {at}, the centre spot is {field.Centre}");
            var sphere = (SphereShape3D)ball.GetChild<CollisionShape3D>(0).Shape;
            Check(Mathf.IsEqualApprox(2f * sphere.Radius, 0.55f) && Mathf.IsEqualApprox(2f * 0.15f * PumpkinKicks.MeshScale, 0.55f),
                $"the ball is {2f * sphere.Radius} m across, its mesh {2f * 0.15f * PumpkinKicks.MeshScale} m; expected 0.55 m");
        }
        finally
        {
            RemoveChild(main);
            main.Free();
            Input.MouseMode = Input.MouseModeEnum.Visible;
        }
    }
}
