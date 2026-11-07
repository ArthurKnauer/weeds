using System;

namespace Meadow;

/// <summary>What a player does after a goal (<see cref="SoccerCelebration"/>): nothing, jumping jacks (its team scored) or hanging its head (it conceded).</summary>
public enum CelebrationKind : byte { None, Jacks, HangHead }

/// <summary>
/// One player's plan after a goal (<see cref="MobStore.Celebration"/>), in seconds since the goal (<see cref="SoccerMatch.SinceGoal"/>):
/// it stands still from the goal until <see cref="Back"/>, its pose blending in from <see cref="Start"/> (its delay) and out from
/// <see cref="End"/>; from <see cref="Back"/> on it goes back to play (the kick-off routine). <c>default</c>: none.
/// </summary>
public readonly record struct Celebration(CelebrationKind Kind, float Start, float End, float Back);

/// <summary>
/// After a goal the team that scored does jumping jacks and the team that conceded hangs its heads (task 2 of
/// docs/tasks-2026-11-08.md). Each player (field players and goalies, not the human's figure) draws its own plan from its own
/// random stream (<see cref="MobStore.Rng"/>, so deterministic): a delay of 0 … <see cref="MaxDelay"/> s, the pose for
/// <see cref="MinPose"/> … <see cref="MaxPose"/> s, then a further 0 … <see cref="MaxLinger"/> s standing while the pose blends
/// out, before it walks to its kick-off spot. Nobody holds up the kick-off: once it can be taken (the ghost set the ball down,
/// <see cref="SoccerMatch.KickOffReady"/>, or play started) every plan is cut there (<see cref="Cut"/>), so everyone walks at once,
/// the pose blending out over <see cref="BlendOut"/> s on the way. The brain holds a planned player still
/// (<see cref="Holds(MobStore, int)"/>, <see cref="MobBrain"/>); the rig plays the pose (<see cref="RigDrive.Jacks"/>,
/// <see cref="RigDrive.Gloom"/>) from <see cref="Pose(MobStore, int)"/>. Plain static functions; nothing allocated.
/// </summary>
public static class SoccerCelebration
{
    /// <summary>The longest delay (s) before a player starts its pose.</summary>
    public const float MaxDelay = 0.6f;
    /// <summary>How long (s) the pose lasts, at least and at most.</summary>
    public const float MinPose = 1f, MaxPose = 2f;
    /// <summary>The longest wait (s) after the pose before the player walks back to play.</summary>
    public const float MaxLinger = 1f;
    /// <summary>How long (s) the pose takes to blend in and out.</summary>
    public const float BlendIn = 0.2f, BlendOut = 0.3f;
    /// <summary>The latest (s after the goal) any player walks back, uncut: the delay, the pose and the linger at their longest.</summary>
    public const float LatestBack = MaxDelay + MaxPose + MaxLinger;

    /// <summary>A plan drawn from <paramref name="rng"/>: jumping jacks if the player's team <paramref name="scored"/>, else its head hung.</summary>
    public static Celebration Plan(ref uint rng, bool scored)
    {
        float start = MobRandom.Range(ref rng, 0f, MaxDelay);
        float end = start + MobRandom.Range(ref rng, MinPose, MaxPose);
        float back = end + MobRandom.Range(ref rng, 0f, MaxLinger);
        return new Celebration(scored ? CelebrationKind.Jacks : CelebrationKind.HangHead, start, end, back);
    }

    /// <summary>How much of <paramref name="plan"/>'s pose shows at <paramref name="t"/> s after the goal: 0 … 1, eased in from its start and out from its end.</summary>
    public static float Weight(in Celebration plan, float t)
    {
        if (plan.Kind == CelebrationKind.None || !(t > plan.Start) || !float.IsFinite(t))
            return 0f;
        float fadeIn = Ease((t - plan.Start) / BlendIn), fadeOut = 1f - Ease((t - plan.End) / BlendOut);
        return MathF.Min(fadeIn, fadeOut);
    }

    /// <summary>Whether <paramref name="plan"/> keeps its player standing at <paramref name="t"/> s after the goal: from the goal until it walks back.</summary>
    public static bool Holds(in Celebration plan, float t) => plan.Kind != CelebrationKind.None && t < plan.Back;

    /// <summary><paramref name="plan"/> cut at <paramref name="t"/> (the kick-off can be taken): it walks back now and its pose, if it shows, blends out from now.</summary>
    public static Celebration Cut(in Celebration plan, float t)
    {
        float end = MathF.Min(plan.End, t);
        return plan with { Start = MathF.Min(plan.Start, end), End = end, Back = MathF.Min(plan.Back, t) };
    }

    /// <summary>
    /// A goal by <paramref name="scoringTeam"/> (<see cref="SoccerTeams.TeamOf"/>): the clock starts and every player of either
    /// team (field players and goalies) but the human's figure draws its plan from its own stream.
    /// </summary>
    public static void Start(MobStore store, int scoringTeam)
    {
        store.Soccer.SinceGoal = 0f;
        for (int i = 0; i < store.Count; i++)
        {
            int team = SoccerTeams.TeamOf(store.Kind[i]);
            bool player = team >= 0 && (store.Role[i] >= 0 || store.Goal[i] >= 0) && store.Id[i] != store.Soccer.HumanId;
            store.Celebration[i] = player ? Plan(ref store.Rng[i], team == scoringTeam) : default;
        }
    }

    /// <summary>
    /// One step of <paramref name="dt"/> s (from <see cref="MobBrain.Decide(MobStore, MobKindSettings[], in MobSenses, float)"/>,
    /// before the players act): the clock runs, and once the kick-off can be taken every plan is cut there.
    /// </summary>
    public static void Step(MobStore store, float dt)
    {
        SoccerMatch match = store.Soccer;
        if (!(dt > 0f) || !(match.SinceGoal <= LatestBack + BlendOut))
            return;
        match.SinceGoal += dt;
        if (match.Phase == SoccerPhase.KickOff && !match.KickOffReady)
            return;
        for (int i = 0; i < store.Count; i++)
            if (store.Celebration[i].Kind != CelebrationKind.None)
                store.Celebration[i] = Cut(store.Celebration[i], match.SinceGoal);
    }

    /// <summary>Whether player <paramref name="i"/> stands still for its celebration now.</summary>
    public static bool Holds(MobStore store, int i) => Holds(store.Celebration[i], store.Soccer.SinceGoal);

    /// <summary>What player <paramref name="i"/>'s rig plays now: the jumping jacks' weight and their time (s into them), and the hung head's weight.</summary>
    public static (float Jacks, float JackTime, float Gloom) Pose(MobStore store, int i)
    {
        Celebration plan = store.Celebration[i];
        float t = store.Soccer.SinceGoal, weight = Weight(plan, t);
        if (!(weight > 0f))
            return default;
        return plan.Kind == CelebrationKind.Jacks ? (weight, t - plan.Start, 0f) : (0f, 0f, weight);
    }

    private static float Ease(float x)
    {
        x = Math.Clamp(x, 0f, 1f);
        return x * x * (3f - 2f * x);
    }
}
