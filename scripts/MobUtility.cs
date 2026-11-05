using System;
using Godot;

namespace Meadow;

/// <summary>
/// What each skeleton and zombie goes for (docs/spooky-mobs.md, *Utility*; task 3 of docs/soccer.md
/// replaces it): a utility system over its options, each scored in a band by its priority, nearer scoring
/// higher within the band (<see cref="NearBonus"/>):
/// <list type="number">
/// <item><see cref="MovingBallScore"/>: a moving ball (<see cref="PumpkinState.Loose"/>, bouncing or
/// rolling, hit by someone else; <see cref="MobKindSettings.KickChaseReach"/>): intercept it and kick it on.</item>
/// <item><see cref="StillBallScore"/>: a ball lying still within <see cref="MobKindSettings.KickReach"/>: kick it.</item>
/// <item><see cref="WanderScore"/>: none of these; the wander table (<see cref="MobBrain.NextAction"/>) runs.</item>
/// </list>
/// So a skeleton goes for a moving ball before a still one. It kicks to a team-mate (<see cref="Aim"/>: a mob
/// of its kind near the ball), else on. A ball
/// takes one skeleton: the pairs are settled best score first, each ball to the skeleton scoring it
/// highest, a skeleton only for an option in a band above what it does now (a moving ball doesn't
/// take another's chaser). A moving ball somebody chases picks again once a second
/// (<see cref="KickablePumpkin.Repick"/>), and a nearer skeleton takes it over; a still one keeps its
/// kicker. Reactions are no options: a hit or being in the air keep a skeleton out
/// (<see cref="Overridable"/>), and so does a kick mid-swing. The goalies take the balls in their zone
/// first (<see cref="MobGoalie"/>). A team's field players (<see cref="MobStore.Role"/>) are left to their team
/// brain (<see cref="SoccerTeams"/>, docs/soccer.md task 2): one per team goes for the ball. The brain plays what is chosen (<see cref="MobBrain"/>:
/// <see cref="MobAction.Kick"/>, the wander actions). Copying the player and the zombie's steal went on
/// 2026-11-05 (docs/soccer.md). Plain static functions over the store; scratch in the store, so no
/// allocation once it holds as many balls as it has seen.
/// </summary>
public static class MobUtility
{
    /// <summary>The options' bands: each scores its band plus up to <see cref="NearBonus"/> for nearness.</summary>
    public const float WanderScore = 0f, StillBallScore = 2f, MovingBallScore = 3f;

    /// <summary>Within a band, an option at no distance scores this much more than one at the edge of its reach.</summary>
    public const float NearBonus = 0.5f;

    /// <summary>
    /// Once per step, after the brain's (<see cref="MobBrain.Decide(MobStore, MobKindSettings[], in MobSenses, float)"/>
    /// calls it): the choice by the balls and the field in <paramref name="senses"/>. What it starts
    /// advances from the next step. Returns how many kicks it started.
    /// </summary>
    public static int Choose(MobStore store, MobKindSettings[] kinds, in MobSenses senses)
    {
        ReadOnlySpan<KickablePumpkin> balls = senses.BallSpan;
        if (store.BallScratch.Length < 2 * balls.Length)
            store.BallScratch = new int[Math.Max(32, 4 * balls.Length)];
        return Choose(store, kinds, balls, store.BallScratch, senses.BallDeceleration, senses.BallGravity, senses.Field, senses.WorldOffset);
    }

    /// <summary>
    /// The choice for <paramref name="balls"/> (scene XZ):
    /// first each kicking skeleton's ball is checked (gone, taken, thrown before its foot swung: its kick
    /// ends, <see cref="MobBrain.EndKick"/>), whom it kicks to chosen (<see cref="Aim"/>) and its
    /// <see cref="MobStore.KickSpot"/> led to where the ball will be (<see cref="PumpkinKicks.Lead"/>, a rolling one slowing by <paramref name="rollDeceleration"/>
    /// m/s²) and whether its swing may start (<see cref="MobStore.KickReady"/>: a bouncing ball low enough
    /// for the foot when it meets it, under <paramref name="gravity"/> m/s²; 0: always); then the goalies take
    /// the balls in their zone (with a <paramref name="field"/>, in world XZ: scene plus <paramref name="worldOffset"/>);
    /// then the balls go to skeletons best score first (<see cref="MobBrain.BeginKick"/>). The others go on
    /// as they are (wandering). <paramref name="scratch"/> holds at least twice as many entries as there are
    /// balls. Returns how many kicks it started.
    /// </summary>
    public static int Choose(MobStore store, MobKindSettings[] kinds, ReadOnlySpan<KickablePumpkin> balls,
        Span<int> scratch, float rollDeceleration = 0f, float gravity = 0f, PlayingField? field = null, Vector2 worldOffset = default)
    {
        // Each ball's chaser (a store index, -1 nobody), and whether it is settled this step (1).
        Span<int> chasers = scratch[..balls.Length], settled = scratch.Slice(balls.Length, balls.Length);
        chasers.Fill(-1);
        settled.Clear();
        int count = store.Count;
        for (int i = 0; i < count; i++)
        {
            if (store.Action[i] != MobAction.Kick || store.Role[i] >= 0)
                continue; // a team's field player is its team brain's (SoccerTeams)
            int p = IndexOf(balls, store.KickPumpkin[i]);
            bool swinging = MobBrain.Swinging(store, i);
            bool strayed = p >= 0 && store.Goal[i] >= 0 && !swinging
                && (field == null || !MobGoalie.InZone(field, store.Goal[i], balls[p].Position + worldOffset));
            if (p < 0 || chasers[p] >= 0 || (balls[p].State == PumpkinState.Flying && !swinging) || strayed)
            {
                MobBrain.EndKick(store, i);
                continue;
            }
            chasers[p] = i;
            if (swinging) // once the foot swings, the spot it aims for stays
                continue;
            Track(store, kinds, i, balls[p], rollDeceleration, gravity);
        }

        // The goalies first: each takes the nearest ball on the ground in its zone, from whoever chases it.
        int started = 0;
        if (field != null)
        {
            for (int g = 0; g < count; g++)
            {
                if (store.Goal[g] < 0 || store.Action[g] == MobAction.Kick || !Overridable(store, g))
                    continue;
                int take = -1;
                float nearest = float.PositiveInfinity;
                for (int p = 0; p < balls.Length; p++)
                {
                    float squared = balls[p].Position.DistanceSquaredTo(store.Position[g]);
                    if (balls[p].State != PumpkinState.Flying && squared < nearest && settled[p] == 0
                        && MobGoalie.InZone(field, store.Goal[g], balls[p].Position + worldOffset))
                    {
                        nearest = squared;
                        take = p;
                    }
                }
                if (take < 0)
                    continue;
                if (chasers[take] >= 0)
                    MobBrain.EndKick(store, chasers[take]);
                MobKindSettings keeper = kinds[(int)store.Kind[g]];
                MobBrain.BeginKick(store, g, keeper, balls[take].Id, balls[take].Position);
                Centre(store, g, field, worldOffset);
                Track(store, kinds, g, balls[take], rollDeceleration, gravity);
                chasers[take] = g;
                settled[take] = 1;
                started++;
            }
        }

        // The balls, best pair first: each round settles the open ball whose best skeleton scores highest.
        while (true)
        {
            int bestBall = -1, bestMob = -1;
            float bestScore = float.NegativeInfinity;
            for (int p = 0; p < balls.Length; p++)
            {
                if (settled[p] != 0 || !Open(store, balls, p, chasers[p]))
                    continue;
                int mob = -1;
                float score = float.NegativeInfinity;
                for (int i = 0; i < count; i++)
                {
                    float s = BallScore(store, kinds, balls, p, i, chasers[p]);
                    if (s > score)
                    {
                        score = s;
                        mob = i;
                    }
                }
                if (mob < 0)
                {
                    settled[p] = 1; // nobody can take it: it stays as it is
                    continue;
                }
                if (score > bestScore)
                {
                    bestScore = score;
                    bestBall = p;
                    bestMob = mob;
                }
            }
            if (bestBall < 0)
                break;
            settled[bestBall] = 1;
            int current = chasers[bestBall];
            if (current == bestMob)
                continue;
            if (current >= 0)
                MobBrain.EndKick(store, current);
            // Taken off a ball it went for (a still one, a lower band): that ball is open again.
            if (store.Action[bestMob] == MobAction.Kick && IndexOf(balls, store.KickPumpkin[bestMob]) is int left and >= 0)
            {
                chasers[left] = -1;
                settled[left] = 0;
            }
            MobKindSettings kind = kinds[(int)store.Kind[bestMob]];
            MobBrain.BeginKick(store, bestMob, kind, balls[bestBall].Id, balls[bestBall].Position);
            Track(store, kinds, bestMob, balls[bestBall], rollDeceleration, gravity);
            chasers[bestBall] = bestMob;
            started++;
        }
        return started;
    }

    // Where kicking mob i aims (its ball led to where the foot can meet it), whom it kicks to (Aim), and
    // whether it may swing: the ball low enough then (gravity 0: always). Its give-up time only runs while
    // the ball lies still.
    private static void Track(MobStore store, MobKindSettings[] kinds, int i, in KickablePumpkin ball, float rollDeceleration, float gravity)
    {
        Aim(store, kinds, i, ball);
        Follow(store, i, kinds[(int)store.Kind[i]], ball, rollDeceleration, gravity);
    }

    /// <summary>
    /// Keeps kicking mob <paramref name="i"/> of <paramref name="kind"/> on <paramref name="ball"/>: its
    /// <see cref="MobStore.KickSpot"/> led to where its foot can meet it (<see cref="PumpkinKicks.Lead"/>, a rolling
    /// one slowing by <paramref name="rollDeceleration"/> m/s²), its give-up time held while the ball moves, and
    /// whether it may swing (<see cref="MobStore.KickReady"/>: the ball low enough then under <paramref name="gravity"/>
    /// m/s²; 0: always). Where it aims is set apart (<see cref="Aim"/>, <see cref="SoccerTeams.Aim"/>).
    /// </summary>
    public static void Follow(MobStore store, int i, MobKindSettings kind, in KickablePumpkin ball, float rollDeceleration, float gravity)
    {
        store.KickSpot[i] = PumpkinKicks.Lead(store.Position[i], ball, kind, rollDeceleration);
        if (ball.State == PumpkinState.Loose)
            store.Cooldown[i] = Mathf.Max(0f, kind.KickGiveUpSeconds); // no giving up on a moving ball
        store.KickReady[i] = gravity <= 0f
            || PumpkinKicks.LowAt(ball, MobRig.KickContactShare * Mathf.Max(0.1f, kind.KickSeconds), gravity);
    }

    /// <summary>
    /// The band mob <paramref name="i"/>'s current option scores in: its ball's (moving or still, a ball it
    /// is kicking away counting as moving), or wandering.
    /// </summary>
    public static float Band(MobStore store, int i, ReadOnlySpan<KickablePumpkin> balls)
    {
        if (store.Action[i] != MobAction.Kick)
            return WanderScore;
        int p = IndexOf(balls, store.KickPumpkin[i]);
        return p >= 0 && balls[p].Resting ? StillBallScore : MovingBallScore;
    }

    /// <summary>
    /// Whether mob <paramref name="i"/> may be given another option: not stunned, hopping or
    /// in the air, returning to the playing field, or swinging its foot at a ball.
    /// </summary>
    public static bool Overridable(MobStore store, int i) =>
        store.Action[i] is not (MobAction.Stunned or MobAction.Startled or MobAction.Return)
        && store.Lift[i] == 0f && store.Flight[i] == Vector3.Zero
        && !(store.Action[i] == MobAction.Kick && MobBrain.Swinging(store, i));

    // What mob i scores for ball p (chased by `holder`, -1 nobody), or -infinity when it can't have it:
    // a kicking kind, in reach, not a moving ball's last hitter; the holder keeps its claim, any other
    // mob needs to be free for it (Overridable) and doing something in a lower band.
    private static float BallScore(MobStore store, MobKindSettings[] kinds, ReadOnlySpan<KickablePumpkin> balls, int p, int i, int holder)
    {
        MobKindSettings kind = kinds[(int)store.Kind[i]];
        KickablePumpkin ball = balls[p];
        // Goalies take only the balls in their zone, before the others (Choose); a team's field players go for
        // the ball as their team brain says (SoccerTeams).
        if (!(kind.KickReach > 0f) || store.Goal[i] >= 0 || store.Role[i] >= 0)
            return float.NegativeInfinity;
        float band, reach;
        if (ball.State == PumpkinState.Loose)
        {
            if (ball.LastHitter == PumpkinKicks.NoHitter || store.Id[i] == ball.LastHitter)
                return float.NegativeInfinity;
            (band, reach) = (MovingBallScore, kind.KickChaseReach);
        }
        else
            (band, reach) = (StillBallScore, kind.KickReach);
        float distance = store.Position[i].DistanceTo(ball.Position);
        if (!(reach > 0f) || distance > reach)
            return float.NegativeInfinity;
        if (i != holder && (!Overridable(store, i) || Band(store, i, balls) >= band))
            return float.NegativeInfinity;
        return band + NearBonus * (1f - distance / reach);
    }

    // Whether ball p has an option to settle at all (none while a goalie has it): a moving one somebody
    // hit, nobody chasing it or its re-pick due (not while its chaser swings); a still one nobody kicks, on
    // its once-a-second turn (Repick: skeletons play every ball, so the still ones are weighed in turns, not
    // each every step). A flying one has none.
    private static bool Open(MobStore store, ReadOnlySpan<KickablePumpkin> balls, int p, int holder)
    {
        if (holder >= 0 && store.Goal[holder] >= 0)
            return false; // a goalie's (Choose): nobody takes it off it
        KickablePumpkin ball = balls[p];
        if (ball.State == PumpkinState.Loose)
            return ball.LastHitter != PumpkinKicks.NoHitter && (holder < 0 || (ball.Repick && !MobBrain.Swinging(store, holder)));
        return ball.Resting && holder < 0 && ball.Repick;
    }

    /// <summary>
    /// Whom kicking mob <paramref name="i"/> of the kinds in <paramref name="kinds"/> kicks
    /// <paramref name="ball"/> to (<see cref="MobStore.KickAim"/>, <see cref="MobStore.KickAimMob"/>): the
    /// team-mate (another field player of its kind) it chose before, while that one is still there and in
    /// range, or the nearest one (a random one: <see cref="MobKindSettings.KickPassRandom"/>, the zombie)
    /// <see cref="MobKindSettings.KickOpponentMinMeters"/> … <see cref="MobKindSettings.KickOpponentMaxMeters"/>
    /// from the ball, the ball landing <see cref="MobKindSettings.KickPassShort"/> in front of it; else a punt
    /// <see cref="MobKindSettings.KickPuntMeters"/> on, away from the kicker. (Until 2026-11-05 the skeleton
    /// kicked at the player near the ball instead.)
    /// </summary>
    public static void Aim(MobStore store, MobKindSettings[] kinds, int i, in KickablePumpkin ball)
    {
        if (store.Goal[i] >= 0)
            return; // a goalie kicks toward the field centre, set when it took the ball (Centre)
        MobKindSettings kind = kinds[(int)store.Kind[i]];
        float near = MathF.Min(kind.KickOpponentMinMeters, kind.KickOpponentMaxMeters), far = MathF.Max(kind.KickOpponentMinMeters, kind.KickOpponentMaxMeters);
        int opponent = Find(store, store.KickAimMob[i], store.KickAimIndex[i]);
        if (opponent < 0 || opponent == i || !Opponent(store, kinds, i, opponent, ball, near, far))
        {
            // The nearest, or a random one (each of n candidates kept with odds 1/n as they come).
            opponent = -1;
            float best = float.PositiveInfinity;
            int seen = 0;
            for (int j = 0; j < store.Count; j++)
            {
                if (j == i || !Opponent(store, kinds, i, j, ball, near, far))
                    continue;
                if (kind.KickPassRandom)
                {
                    if (MobRandom.Next01(ref store.Rng[i]) * ++seen < 1f)
                        opponent = j;
                    continue;
                }
                float squared = store.Position[j].DistanceSquaredTo(ball.Position);
                if (squared < best)
                {
                    best = squared;
                    opponent = j;
                }
            }
        }
        if (opponent >= 0)
        {
            Vector2 to = store.Position[opponent] - ball.Position;
            float distance = to.Length();
            store.KickAimMob[i] = store.Id[opponent];
            store.KickAimIndex[i] = opponent;
            store.KickAim[i] = ball.Position + to * (MathF.Max(0f, distance - MathF.Max(0f, kind.KickPassShort)) / MathF.Max(distance, 1e-4f));
            return;
        }
        Punt(store, i, kind, ball); // nobody to pass to
    }

    // A punt KickPuntMeters on, away from the kicker (its heading when it stands on the ball).
    private static void Punt(MobStore store, int i, MobKindSettings kind, in KickablePumpkin ball)
    {
        Vector2 away = ball.Position - store.Position[i];
        away = away.LengthSquared() > 1e-6f ? away.Normalized() : MobBrain.Forward(store.Heading[i]);
        store.KickAimMob[i] = PumpkinKicks.NoHitter;
        store.KickAimIndex[i] = -1;
        store.KickAim[i] = ball.Position + away * MathF.Max(0f, kind.KickPuntMeters);
    }

    // A goalie's kick: toward the field centre (scene XZ), a punt nobody receives.
    private static void Centre(MobStore store, int g, PlayingField field, Vector2 worldOffset)
    {
        store.KickAimMob[g] = PumpkinKicks.NoHitter;
        store.KickAimIndex[g] = -1;
        store.KickAim[g] = field.Centre - worldOffset;
    }

    // Whether mob i may pass to mob j: of i's kind, a field player, near..far from the ball.
    private static bool Opponent(MobStore store, MobKindSettings[] kinds, int i, int j, in KickablePumpkin ball, float near, float far)
    {
        if (store.Kind[j] != store.Kind[i] || store.Goal[j] >= 0 || !(kinds[(int)store.Kind[j]].KickReach > 0f))
            return false;
        float squared = store.Position[j].DistanceSquaredTo(ball.Position);
        return squared >= near * near && squared <= far * far;
    }

    // The index of the mob with `id`, trying the cached index first; -1 when it is gone (or id isn't a mob).
    private static int Find(MobStore store, int id, int cached)
    {
        if (id < 0)
            return -1;
        if ((uint)cached < (uint)store.Count && store.Id[cached] == id)
            return cached;
        for (int j = 0; j < store.Count; j++)
            if (store.Id[j] == id)
                return j;
        return -1;
    }

    private static int IndexOf(ReadOnlySpan<KickablePumpkin> balls, int id)
    {
        for (int p = 0; p < balls.Length; p++)
            if (balls[p].Id == id)
                return p;
        return -1;
    }
}
