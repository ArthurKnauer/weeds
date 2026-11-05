using Godot;

namespace Meadow.Tests;

// Tests of the skeletons' utility (scripts/MobUtility.cs): the bands put a moving ball above a still
// one above wandering, a skeleton only moves up the bands; the way back to the field; whom a kick
// goes to. (Copying the player went on 2026-11-05.) Marked [Test], run by TestRunner.
public partial class TestRunner
{
    [Test("Field: skeletons and zombies return from beyond the boundary, ignore distractions, and resume play safely inside")]
    private static void SkeletalMobsReturnToField()
    {
        // A rotated pitch in world space; the store and player use shifted scene positions.
        var field = new PlayingField(new Vector2(2000f, -3000f), 0.7f, 60f, 40f);
        Vector2 offset = new(1800f, -2800f);
        MobKindSettings[] kinds = MobKindSettings.Defaults();
        foreach (MobKind kind in new[] { MobKind.Skeleton, MobKind.Zombie })
        {
            Vector2 outside = field.At(0.5f, 1f) + field.Across * (MobBrain.FieldReturnDistance + 1f) - offset;
            MobStore store = StandingMobs(kind, outside);
            var senses = new MobSenses
            {
                Field = field, WorldOffset = offset, Player = outside + field.Across * 2f,
                Balls = [new KickablePumpkin(1, outside + field.Across, PumpkinState.Resting)], BallCount = 1,
            };
            MobBrain.Decide(store, kinds, senses, 0f);
            Check(store.Action[0] != MobAction.Return && store.Desired[0] == Vector2.Zero, "time stop began a return");
            MobBrain.Decide(store, kinds, senses, 1f / 60f);
            Check(store.Action[0] == MobAction.Return, $"{kind} went for the player or ball instead of returning: {store.Action[0]}");

            // Back across the outside allowance, it must continue until actually inside the pitch.
            store.Position[0] = field.At(0.5f, 1f) + field.Across - offset;
            MobBrain.Decide(store, kinds, senses, 1f / 60f);
            Check(store.Action[0] == MobAction.Return, $"{kind} stopped returning before reaching the field");
            int frames = 0;
            while (store.Action[0] == MobAction.Return && frames++ < 60 * 30)
            {
                MobBrain.Decide(store, kinds, senses, 1f / 60f);
                MobBrain.Resolve(store, 0, store.Position[0] + store.Desired[0], kinds[(int)kind]);
            }
            Check(store.Action[0] != MobAction.Return && field.Contains(store.Position[0] + offset, MobBrain.FieldReturnInset - 0.1f),
                $"{kind} did not return inside the rotated, shifted pitch: {store.Position[0] + offset}");

            // Crossing an edge by a little is allowed; a hard boundary would interrupt play constantly.
            store = StandingMobs(kind, field.At(0.5f, 1f) + field.Across * 2f - offset);
            MobBrain.Decide(store, kinds, senses with { Balls = null, BallCount = 0 }, 1f / 60f);
            Check(store.Action[0] != MobAction.Return, $"{kind} returned within the outside allowance");
        }
    }

    [Test("Field: returning respects stuns, airborne reactions and kicks mid-swing; other kinds and free wandering are unchanged")]
    private static void FieldReturnRespectsReactions()
    {
        var field = new PlayingField(Vector2.Zero, 0f, 60f, 40f);
        Vector2 outside = field.At(0.5f, 1f) + field.Across * 20f;
        MobKindSettings[] kinds = MobKindSettings.Defaults();
        var senses = new MobSenses { Field = field, Player = new Vector2(500f, 500f) };
        foreach (MobAction reaction in new[] { MobAction.Stunned, MobAction.Startled, MobAction.Dribble })
        {
            MobStore store = StandingMobs(MobKind.Skeleton, outside);
            store.Action[0] = reaction;
            store.Left[0] = 2f;
            if (reaction == MobAction.Dribble)
            {
                store.SwingLeft[0] = 0.5f;
                store.SwingLength[0] = 0.8f;
                store.KickPumpkin[0] = 1;
                senses = senses with { Balls = [new KickablePumpkin(1, outside, PumpkinState.Resting)], BallCount = 1 };
            }
            MobBrain.Decide(store, kinds, senses, 1f / 60f);
            Check(store.Action[0] == reaction, $"returning interrupted {reaction}");
        }
        MobStore airborne = StandingMobs(MobKind.Skeleton, outside);
        airborne.Action[0] = MobAction.Stunned;
        airborne.Left[0] = 2f;
        airborne.Lift[0] = 1f;
        airborne.Flight[0] = new Vector3(0f, 1f, 0f);
        MobBrain.Decide(airborne, kinds, senses, 1f / 60f);
        Check(airborne.Action[0] != MobAction.Return, "returning interrupted a knock-back's flight");
        foreach (MobKind kind in new[] { MobKind.Mummy })
        {
            MobStore store = StandingMobs(kind, outside);
            MobBrain.Decide(store, kinds, senses, 1f / 60f);
            Check(store.Action[0] != MobAction.Return, $"{kind} was sent back to the field");
        }
        MobStore free = StandingMobs(MobKind.Zombie, outside);
        MobBrain.Decide(free, kinds, senses with { Field = null }, 1f / 60f);
        Check(free.Action[0] != MobAction.Return, "a mob without a field was sent home");
    }

}
