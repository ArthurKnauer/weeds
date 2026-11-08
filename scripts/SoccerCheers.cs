using System;
using System.Collections.Generic;
using Godot;

namespace Meadow;

/// <summary>One cheer: where (scene space), which voice (<see cref="SoccerCheers.Crowd"/>, <see cref="SoccerCheers.Laugh"/>, or 1 … <see cref="SoccerCheers.Voices"/>: the player's own) and the delay (s) before it starts.</summary>
public readonly record struct Cheer(Vector3 At, int Voice, float Delay);

/// <summary>
/// The scoring team's cheers (<see cref="Mobs.Cheered"/>, played by <see cref="PumpkinAudio"/>), decided here as plain
/// logic: its players (field players and the goalie) within <see cref="NearMeters"/> of the listener are near, the rest
/// far; the far ones cheer together once, at the per-axis median of their positions (<see cref="Crowd"/>; after an own goal
/// they laugh instead, <see cref="Laugh"/>), and up to
/// <see cref="MaxNear"/> random near ones each cheer with one of the team's voices at their own place (distinct voices
/// while there are enough), every cheer after its own random delay of 0 … <see cref="MaxDelay"/> s.
/// </summary>
public static class SoccerCheers
{
    public const float NearMeters = 10f, MaxDelay = 0.5f;
    public const int MaxNear = 3, Voices = 3, Crowd = 0, Laugh = -1;

    /// <summary>The sound file (without .wav) of voice <paramref name="voice"/> of <paramref name="team"/>: the skeletons' (team 0) or the zombies'; the crowd's and its laugh are shared.</summary>
    public static string SoundName(int team, int voice) => voice == Crowd ? "yay_many" : voice == Laugh ? "laugh"
        : $"{(team == 0 ? "skel" : "zomb")}_yay_{Math.Clamp(voice, 1, Voices):00}";

    /// <summary>
    /// Whether a goal in goal <paramref name="goal"/> (team t keeps goal t) is an own goal: the team that played the ball
    /// last (its last toucher, else its last kicker, as a restart decides it) defends that goal. A goalie's touch doesn't
    /// count (a parry that still goes in is the shooter's goal): then its last kicker decides.
    /// </summary>
    public static bool OwnGoal(MobStore store, int goal, int toucher, int lastHitter)
    {
        int t = SoccerDribble.IndexOf(store, toucher);
        int by = t >= 0 && store.Goal[t] < 0 ? toucher : lastHitter;
        return SoccerTeams.TeamOfMob(store, by) == goal;
    }

    /// <summary>The scene positions of <paramref name="team"/>'s players (field players and its goalie), at their feet.</summary>
    public static List<Vector3> Players(MobStore store, int team)
    {
        var players = new List<Vector3>();
        for (int i = 0; i < store.Count; i++)
            if ((store.Role[i] >= 0 || store.Goal[i] >= 0) && SoccerTeams.TeamOf(store.Kind[i]) == team)
                players.Add(new Vector3(store.Position[i].X, store.GroundHeight[i], store.Position[i].Y));
        return players;
    }

    /// <summary>The per-axis median of <paramref name="points"/> (the mean of the middle two when even); zero for none.</summary>
    public static Vector3 Median(IReadOnlyList<Vector3> points)
    {
        if (points.Count == 0)
            return Vector3.Zero;
        return new Vector3(Mid(points, 0), Mid(points, 1), Mid(points, 2));
    }

    private static float Mid(IReadOnlyList<Vector3> points, int axis)
    {
        var values = new float[points.Count];
        for (int i = 0; i < values.Length; i++)
            values[i] = points[i][axis];
        Array.Sort(values);
        int n = values.Length;
        return n % 2 == 1 ? values[n / 2] : 0.5f * (values[n / 2 - 1] + values[n / 2]);
    }

    /// <summary>
    /// The cheers of <paramref name="players"/> (scene positions) heard from <paramref name="listener"/> (scene XZ), the
    /// randomness drawn from <paramref name="rng"/>: the crowd's first, if any are far (its laugh after an
    /// <paramref name="ownGoal"/>), then up to <see cref="MaxNear"/> near players'.
    /// </summary>
    public static List<Cheer> Plan(IReadOnlyList<Vector3> players, Vector2 listener, ref uint rng, bool ownGoal = false)
    {
        var near = new List<Vector3>();
        var far = new List<Vector3>();
        foreach (Vector3 p in players)
            (new Vector2(p.X, p.Z).DistanceSquaredTo(listener) <= NearMeters * NearMeters ? near : far).Add(p);
        var cheers = new List<Cheer>();
        if (far.Count > 0)
            cheers.Add(new Cheer(Median(far), ownGoal ? Laugh : Crowd, MobRandom.Range(ref rng, 0f, MaxDelay)));
        // A partial shuffle picks the cheering ones; the voices are dealt from a shuffled deck, refilled when it runs out.
        int count = Math.Min(MaxNear, near.Count);
        var deck = new List<int>();
        for (int k = 0; k < count; k++)
        {
            int j = k + (int)(MobRandom.Next01(ref rng) * (near.Count - k));
            (near[k], near[j]) = (near[j], near[k]);
            if (deck.Count == 0)
                for (int v = 1; v <= Voices; v++)
                    deck.Insert((int)(MobRandom.Next01(ref rng) * (deck.Count + 1)), v);
            int voice = deck[^1];
            deck.RemoveAt(deck.Count - 1);
            cheers.Add(new Cheer(near[k], voice, MobRandom.Range(ref rng, 0f, MaxDelay)));
        }
        return cheers;
    }
}
