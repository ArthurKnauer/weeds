using Godot;

namespace Meadow.Tests;

// Tests of the skeletons' utility (scripts/MobUtility.cs): the bands put a moving ball above a still
// one above copying the player above wandering, a skeleton only moves up the bands, and copying
// starts and lets go with the player's distance. Marked [Test], run by TestRunner.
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
        foreach (MobAction reaction in new[] { MobAction.Stunned, MobAction.Squashed, MobAction.Startled, MobAction.Kick })
        {
            MobStore store = StandingMobs(MobKind.Skeleton, outside);
            store.Action[0] = reaction;
            store.Left[0] = 2f;
            if (reaction == MobAction.Kick)
            {
                store.Act[0] = MobAct.Kick;
                store.ActLeft[0] = 0.5f;
                store.ActLength[0] = 0.8f;
                store.KickPumpkin[0] = 1;
                senses = senses with { Balls = [new KickablePumpkin(1, outside, PumpkinState.Resting)], BallCount = 1 };
            }
            MobBrain.Decide(store, kinds, senses, 1f / 60f);
            Check(store.Action[0] == reaction, $"returning interrupted {reaction}");
        }
        MobStore airborne = StandingMobs(MobKind.Skeleton, outside);
        airborne.Action[0] = MobAction.Mimic;
        airborne.Lift[0] = 1f;
        MobBrain.Decide(airborne, kinds, senses, 1f / 60f);
        Check(airborne.Action[0] != MobAction.Return, "returning interrupted a copied jump");
        foreach (MobKind kind in new[] { MobKind.Mummy, MobKind.Tree })
        {
            MobStore store = StandingMobs(kind, outside);
            MobBrain.Decide(store, kinds, senses, 1f / 60f);
            Check(store.Action[0] != MobAction.Return, $"{kind} was sent back to the field");
        }
        MobStore free = StandingMobs(MobKind.Zombie, outside);
        MobBrain.Decide(free, kinds, senses with { Field = null }, 1f / 60f);
        Check(free.Action[0] != MobAction.Return, "a mob without a field was sent home");
    }

    [Test("Utility: a still ball beats copying the player; a moving ball beats a still one; copying beats wandering")]
    private static void UtilityBands()
    {
        MobKindSettings[] kinds = MobKindSettings.Defaults();
        var scratch = new int[8];
        // The player 12 m off: inside the 15 m copy radius.
        Vector2 player = new(-12f, 0f);
        var still = new KickablePumpkin(1, new Vector2(3f, 0f), PumpkinState.Resting, Repick: true);
        MobStore store = StandingMobs(MobKind.Skeleton, Vector2.Zero);
        MobUtility.Choose(store, kinds, [], player, scratch);
        Check(store.Action[0] == MobAction.Mimic, $"no balls, the player 12 m off: {store.Action[0]}, expected copying");
        MobUtility.Choose(store, kinds, [still], player, scratch);
        Check(store.Action[0] == MobAction.Kick && store.KickPumpkin[0] == 1, $"a still ball 3 m off: {store.Action[0]}, expected it to go for the ball");

        var moving = new KickablePumpkin(2, new Vector2(0f, 8f), PumpkinState.Loose, new Vector2(1f, 0f), PumpkinKicks.PlayerHitter);
        MobUtility.Choose(store, kinds, [still, moving], player, scratch);
        Check(store.Action[0] == MobAction.Kick && store.KickPumpkin[0] == 2, $"a moving ball 8 m off: it goes for {store.KickPumpkin[0]}, expected the moving one (2)");
        // The still ball, free again, stays still: nobody else is near it.
        MobUtility.Choose(store, kinds, [still, moving with { Repick = true }], player, scratch);
        Check(store.KickPumpkin[0] == 2, "a re-pick took it back to the still ball");

        // A still ball never takes a skeleton chasing a moving one, nearer or not.
        MobStore chasing = StandingMobs(MobKind.Skeleton, new Vector2(2f, 0f));
        MobUtility.Choose(chasing, kinds, [moving], player, scratch);
        MobUtility.Choose(chasing, kinds, [still, moving], player, scratch);
        Check(chasing.KickPumpkin[0] == 2, "a still ball took a skeleton off a moving one");
    }

    [Test("Utility: copying starts within 15 m and lets go beyond 16 m; a still ball near takes a copying skeleton")]
    private static void UtilityMimic()
    {
        MobKindSettings[] kinds = MobKindSettings.Defaults();
        var scratch = new int[8];
        MobStore store = StandingMobs(MobKind.Skeleton, Vector2.Zero);
        MobUtility.Choose(store, kinds, [], new Vector2(15.5f, 0f), scratch);
        Check(store.Action[0] != MobAction.Mimic, "copying from 15.5 m");
        MobUtility.Choose(store, kinds, [], new Vector2(14.5f, 0f), scratch);
        Check(store.Action[0] == MobAction.Mimic, "not copying at 14.5 m");
        MobUtility.Choose(store, kinds, [], new Vector2(15.8f, 0f), scratch);
        Check(store.Action[0] == MobAction.Mimic, "let go inside the 1 m let-go");
        MobUtility.Choose(store, kinds, [], new Vector2(16.2f, 0f), scratch);
        Check(store.Action[0] != MobAction.Mimic, "still copying at 16.2 m");

        // The player 5 m off: copying, and a still ball near takes it (they play ball rather than copy).
        var still = new KickablePumpkin(1, new Vector2(3f, 0f), PumpkinState.Resting, Repick: true);
        MobUtility.Choose(store, kinds, [], new Vector2(-5f, 0f), scratch);
        MobUtility.Choose(store, kinds, [still], new Vector2(-5f, 0f), scratch);
        Check(store.Action[0] == MobAction.Kick, $"the player 5 m off with a still ball near: {store.Action[0]}, expected it to play ball");
    }

    [Test("Utility aim: at the player within 100 m of the ball or when it hit the ball last; else a pass to the nearest skeleton 6–30 m off, landing in front of it; else a punt")]
    private static void UtilityAim()
    {
        MobKindSettings[] kinds = MobKindSettings.Defaults();
        // The kicker at the origin, the ball 1 m ahead (+X); skeletons 4 m (too near), 15 m and 25 m from the ball.
        var ball = new KickablePumpkin(1, new Vector2(1f, 0f), PumpkinState.Resting);
        MobStore store = StandingMobs(MobKind.Skeleton, Vector2.Zero, new Vector2(5f, 0f), new Vector2(1f, 15f), new Vector2(26f, 0f));
        MobUtility.Aim(store, kinds, 0, ball, new Vector2(90f, 0f));
        Check(store.KickAimMob[0] == PumpkinKicks.PlayerHitter && store.KickAim[0] == new Vector2(90f, 0f), "the player 89 m from the ball isn't the aim");

        Vector2 far = new(300f, 0f);
        MobUtility.Aim(store, kinds, 0, ball with { LastHitter = PumpkinKicks.PlayerHitter }, far);
        Check(store.KickAimMob[0] == PumpkinKicks.PlayerHitter, "the player hit it last, yet it isn't the aim");

        MobUtility.Aim(store, kinds, 0, ball, far);
        Check(store.KickAimMob[0] == store.Id[2], $"aimed at {store.KickAimMob[0]}, expected the skeleton 15 m off (id {store.Id[2]}), not the one 4 m off");
        Check(store.KickAim[0].DistanceTo(new Vector2(1f, 13.5f)) < 1e-4f, $"the pass lands at {store.KickAim[0]}, expected 1.5 m in front of it");
        // It keeps that opponent while it is in range, though another comes nearer.
        store.Position[3] = new Vector2(1f, 8f);
        MobUtility.Aim(store, kinds, 0, ball, far);
        Check(store.KickAimMob[0] == store.Id[2], "it changed opponents while the first was still in range");

        MobStore alone = StandingMobs(MobKind.Skeleton, Vector2.Zero);
        MobUtility.Aim(alone, kinds, 0, ball, far);
        Check(alone.KickAimMob[0] == PumpkinKicks.NoHitter && alone.KickAim[0].DistanceTo(new Vector2(13f, 0f)) < 1e-4f,
            $"alone it aims at {alone.KickAim[0]} ({alone.KickAimMob[0]}), expected a punt 12 m on, away from itself");
    }
}
