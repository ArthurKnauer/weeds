using System;
using Godot;

namespace Meadow;

/// <summary>
/// Support spots (docs/soccer-polish.md, task 5): while its team has the ball, a midfielder or forward that doesn't go for
/// it moves to a spot offering an open passing line from the ball instead of standing on its home spot
/// (<see cref="SoccerFormation.Home"/>). Of candidate points round its home spot (up to
/// <see cref="SoccerSettings.SupportReachMeters"/> from it, kept in its line's band and the field), it takes the best one
/// <see cref="SoccerSettings.SupportMinMeters"/> … <see cref="SoccerSettings.SupportMaxMeters"/> from the ball whose line from
/// the ball is open (a low pass along it beats every opponent by <see cref="SoccerSettings.SupportMarginSeconds"/>,
/// <see cref="LaneMargin"/>, the test the passer chooses by; or a lob landing there beats them all by that and
/// <see cref="LobPenalty"/>) and where no opponent marks it
/// (<see cref="SoccerSettings.MarkedMeters"/>), at least
/// <see cref="SoccerSettings.SupportSpacingMeters"/> from the spots already taken; scored by how far ahead of the ball it is
/// (<see cref="SoccerSettings.SupportAheadWeight"/>), how open its line is, how near its home spot, and for a forward
/// whether it lies behind the opponents' last defender (there is no offside: it runs into the space there, a candidate
/// <see cref="SoccerSettings.SupportBehindMeters"/> beyond that defender, up to <see cref="BehindReach"/> times the reach from its
/// home spot). With no such spot it goes to the least cut candidate when that is clearly better than its home spot
/// (<see cref="FallbackGain"/>), else it keeps its home spot.
/// Defenders always hold their home spots. Plain functions on world positions (XZ).
/// </summary>
public static class SoccerSupport
{
    /// <summary>Per 10 m from its home spot a candidate loses this much (the ahead weight gains per 10 m ahead).</summary>
    public const float HomeWeight = 0.5f;
    /// <summary>An open line scores up to this much, from just open (<see cref="SoccerSettings.SupportMarginSeconds"/>) to <see cref="OpenSeconds"/> more.</summary>
    public const float OpenWeight = 1f, OpenSeconds = 1f;
    /// <summary>A spot open only for a lob counts this many seconds less open than its landing's margin.</summary>
    public const float LobPenalty = 0.5f;
    /// <summary>
    /// With no open spot, it goes to the least cut one (10–30 m from the ball, spaced, unmarked) when a pass there beats the
    /// opponents by this many seconds more than one to its home spot: toward the open space, as the opponents move.
    /// </summary>
    public const float FallbackGain = 0.25f;
    /// <summary>A forward's candidate behind the opponents' last defender scores this much more.</summary>
    public const float BehindWeight = 1f;
    /// <summary>A candidate within this distance (m) of the last support spot scores this much more, so the spot doesn't flicker between thinks.</summary>
    public const float StickMeters = 3f, StickWeight = 0.3f;
    /// <summary>A forward's run behind the last defender may take it this many times the reach from its home spot.</summary>
    public const float BehindReach = 2f;
    /// <summary>Candidates lie on rings round the home spot: this many rings (beyond the home spot itself), this many points a ring.</summary>
    public const int Rings = 3, RingPoints = 8;

    /// <summary>Whether <paramref name="role"/> looks for a support spot when its team has the ball: midfielders and forwards.</summary>
    public static bool Supports(SoccerRole role) => SoccerFormation.LineOf(role) != SoccerLine.Defence;

    /// <summary>A forward offers a diagonal run ahead of the human carrier, on its own side of the pitch.
    /// Unlike formation-relative spots, these candidates keep moving ahead as the carrier advances.
    /// Occupied spots and blocked passing lanes still veto the run.</summary>
    public static bool ForwardRun(PlayingField field, int attacks, SoccerRole role, Vector2 ball, Vector2 previous,
        ReadOnlySpan<Vector2> opponents, ReadOnlySpan<Vector2> taken, SoccerSettings s, float deceleration, out Vector2 spot)
    {
        spot = previous;
        if (SoccerFormation.LineOf(role) != SoccerLine.Attack) return false;
        Vector2 b = SoccerFormation.ToTeam(field, attacks, ball);
        float side = role == SoccerRole.LeftForward ? -1f : 1f;
        float best = float.NegativeInfinity;
        Span<SoccerPlayer> players = opponents.Length <= MaxOpponents ? stackalloc SoccerPlayer[opponents.Length] : new SoccerPlayer[opponents.Length];
        Players(opponents, s, players);
        for (int a = 0; a < 3; a++)
        for (int w = 0; w < 3; w++)
        {
            Vector2 candidate = SoccerFormation.ToWorld(field, attacks, new Vector2(
                MathF.Min(b.X + (8f + a * 4f) / field.Length, 1f - MathF.Max(6f, s.FieldMarginMeters) / field.Length),
                b.Y + side * (8f + w * 4f) / field.Width));
            candidate = Keep(field, attacks, role, candidate, s);
            Vector2 t = SoccerFormation.ToTeam(field, attacks, candidate);
            float ahead = (t.X - b.X) * field.Length, width = MathF.Abs(t.Y - b.Y) * field.Width;
            float distance = candidate.DistanceTo(ball);
            if (ahead < 1f || width < 6f || distance < MathF.Max(0f, s.SupportMinMeters)
                || distance > MathF.Max(s.SupportMinMeters, s.SupportMaxMeters)
                || Crowded(candidate, taken, MathF.Max(0f, s.SupportSpacingMeters))
                || SoccerPlay.Marked(candidate, players, s.MarkedMeters)) continue;
            float margin = Open(ball, candidate, players, s, deceleration);
            if (margin < MathF.Max(0f, s.SupportMarginSeconds)) continue;
            float score = ahead / 10f - width / 30f + MathF.Min(margin, 1f)
                + (candidate.DistanceTo(previous) < StickMeters ? StickWeight : 0f);
            if (score <= best) continue;
            best = score;
            spot = candidate;
        }
        return float.IsFinite(best);
    }

    /// <summary>
    /// How many seconds a low pass from <paramref name="from"/> to <paramref name="to"/> (leaving fast enough to arrive with
    /// <see cref="SoccerSettings.PassArriveSpeed"/> left, the ball slowing by <paramref name="deceleration"/>) beats the soonest of
    /// <paramref name="opponents"/> (running at <see cref="SoccerSettings.RunSpeed"/>, reaching <see cref="SoccerPlay.OpponentReach"/>,
    /// starting <see cref="SoccerPlay.OpponentReaction"/> late) to any point of its line: the test a pass is chosen by
    /// (<see cref="SoccerPlay.LineMargin"/>). Negative: an opponent cuts it; infinity: nobody near.
    /// </summary>
    public static float LaneMargin(Vector2 from, Vector2 to, ReadOnlySpan<Vector2> opponents, SoccerSettings s, float deceleration)
    {
        Span<SoccerPlayer> players = opponents.Length <= MaxOpponents ? stackalloc SoccerPlayer[opponents.Length] : new SoccerPlayer[opponents.Length];
        Players(opponents, s, players);
        return LaneMargin(from, to, players, s, deceleration);
    }

    /// <summary>
    /// How open a pass from <paramref name="from"/> to <paramref name="to"/> is (s, as <see cref="LaneMargin"/>): a low pass's
    /// margin when it beats every opponent by <see cref="SoccerSettings.SupportMarginSeconds"/>, else a lob's (landing there
    /// before them, <see cref="SoccerPlay.LandingMargin"/>) less <see cref="LobPenalty"/>, as the passer falls back on a lob
    /// (<see cref="SoccerPlay.ChoosePass"/>).
    /// </summary>
    public static float Open(Vector2 from, Vector2 to, ReadOnlySpan<Vector2> opponents, SoccerSettings s, float deceleration)
    {
        Span<SoccerPlayer> players = opponents.Length <= MaxOpponents ? stackalloc SoccerPlayer[opponents.Length] : new SoccerPlayer[opponents.Length];
        Players(opponents, s, players);
        return Open(from, to, players, s, deceleration);
    }

    private static float Open(Vector2 from, Vector2 to, ReadOnlySpan<SoccerPlayer> opponents, SoccerSettings s, float deceleration)
    {
        float low = LaneMargin(from, to, opponents, s, deceleration);
        if (low >= MathF.Max(0f, s.SupportMarginSeconds))
            return low;
        float lob = SoccerPlay.LandingMargin(to, SoccerPlay.LobSeconds(from.DistanceTo(to), s), opponents, SoccerPlay.OpponentReaction) - LobPenalty;
        return MathF.Max(low, lob);
    }

    private static float LaneMargin(Vector2 from, Vector2 to, ReadOnlySpan<SoccerPlayer> opponents, SoccerSettings s, float deceleration) =>
        SoccerPlay.LineMargin(from, to, SoccerPlay.LowSpeed(from.DistanceTo(to), s.PassArriveSpeed, deceleration), deceleration, opponents,
            SoccerPlay.OpponentReaction);

    // The opponents as a pass sees them: standing, running at the run speed, reaching OpponentReach.
    private static void Players(ReadOnlySpan<Vector2> opponents, SoccerSettings s, Span<SoccerPlayer> players)
    {
        for (int k = 0; k < opponents.Length; k++)
            players[k] = new SoccerPlayer(opponents[k], Vector2.Zero, MathF.Max(0.1f, s.RunSpeed), SoccerPlay.OpponentReach);
    }

    /// <summary>Up to this many opponents are weighed on the stack.</summary>
    private const int MaxOpponents = 64;

    /// <summary>
    /// How far (a share of the way to the goal attacked, the team's own frame, <see cref="SoccerFormation.ToTeam"/>) the
    /// last of <paramref name="defenders"/> (the opponents' field players) stands for a team attacking goal
    /// <paramref name="attacks"/>: the one nearest that goal's line. 1 with none.
    /// </summary>
    public static float LastDefender(PlayingField field, int attacks, ReadOnlySpan<Vector2> defenders)
    {
        float last = defenders.Length > 0 ? 0f : 1f;
        foreach (Vector2 d in defenders)
            last = MathF.Max(last, SoccerFormation.ToTeam(field, attacks, d).X);
        return Math.Clamp(last, 0f, 1f);
    }

    /// <summary>
    /// The support spot (world XZ) of <paramref name="role"/> in the team attacking goal <paramref name="attacks"/>, the ball at
    /// <paramref name="ball"/>, its home spot <paramref name="home"/> and last spot <paramref name="previous"/>; the opponents
    /// (all, goalie too) at <paramref name="opponents"/>, their last defender <paramref name="lastDefender"/> along
    /// (<see cref="LastDefender"/>), the spots already taken by team-mates at <paramref name="taken"/>, the ball rolling to a stop by
    /// <paramref name="deceleration"/> (m/s²). <paramref name="found"/>: whether the spot is open; when none is, the least cut
    /// candidate clearly better than the home spot (<see cref="FallbackGain"/>), else the home spot (always for a defender).
    /// </summary>
    public static Vector2 Spot(PlayingField field, int attacks, SoccerRole role, Vector2 ball, Vector2 home, Vector2 previous,
        ReadOnlySpan<Vector2> opponents, float lastDefender, ReadOnlySpan<Vector2> taken, SoccerSettings s, float deceleration, out bool found)
    {
        found = false;
        if (!Supports(role))
            return home;
        Vector2 forward = -MobGoalie.GoalOf(field, attacks).Inward;
        float reach = MathF.Max(0f, s.SupportReachMeters), needed = MathF.Max(0f, s.SupportMarginSeconds);
        float near = MathF.Min(s.SupportMinMeters, s.SupportMaxMeters), far = MathF.Max(s.SupportMinMeters, s.SupportMaxMeters);
        float spacing = MathF.Max(0f, s.SupportSpacingMeters);
        bool forwardRole = SoccerFormation.LineOf(role) == SoccerLine.Attack;
        Vector2 homeTeam = SoccerFormation.ToTeam(field, attacks, home);
        float behind = lastDefender + MathF.Max(0f, s.SupportBehindMeters) / field.Length;
        Span<SoccerPlayer> players = opponents.Length <= MaxOpponents ? stackalloc SoccerPlayer[opponents.Length] : new SoccerPlayer[opponents.Length];
        Players(opponents, s, players);
        float best = float.NegativeInfinity, leastCut = Open(ball, home, players, s, deceleration) + FallbackGain;
        Vector2 spot = home, lessCut = home;
        int count = 1 + Rings * RingPoints + (forwardRole ? 3 : 0) + 1;
        for (int k = 0; k < count; k++)
        {
            Vector2 c;
            float limit = reach;
            if (k == 0)
                c = home;
            else if (k <= Rings * RingPoints)
            {
                int ring = (k - 1) / RingPoints + 1, point = (k - 1) % RingPoints;
                c = home + MobBrain.Forward(MathF.Tau * (point + 0.5f * (ring % 2)) / RingPoints) * (reach * ring / Rings);
            }
            else if (k == count - 1)
                c = previous;
            else // a forward: into the space behind the last defender, ahead of its home spot or to either side
            {
                int side = k - Rings * RingPoints - 2;
                limit = BehindReach * reach;
                c = SoccerFormation.ToWorld(field, attacks, new Vector2(behind, homeTeam.Y + side * 0.5f * reach / field.Width));
            }
            c = Keep(field, attacks, role, c, s);
            float distance = c.DistanceTo(ball);
            if (distance < near || distance > far || c.DistanceTo(home) > limit + 1e-3f || Crowded(c, taken, spacing))
                continue;
            if (SoccerPlay.Marked(c, players, s.MarkedMeters))
                continue;
            float margin = Open(ball, c, players, s, deceleration);
            float stick = c.DistanceTo(previous) < StickMeters ? StickWeight : 0f;
            if (margin < needed)
            {
                // None open yet: remember the least cut one.
                if (!found && margin + stick > leastCut)
                {
                    leastCut = margin + stick;
                    lessCut = c;
                }
                continue;
            }
            float along = SoccerFormation.ToTeam(field, attacks, c).X;
            float score = MathF.Max(0f, s.SupportAheadWeight) * (c - ball).Dot(forward) / 10f
                - HomeWeight * c.DistanceTo(home) / 10f
                + OpenWeight * MathF.Min(margin - needed, OpenSeconds) / OpenSeconds
                + (forwardRole && along > lastDefender ? BehindWeight : 0f)
                + stick;
            if (score > best)
            {
                best = score;
                spot = c;
                found = true;
            }
        }
        return found ? spot : lessCut;
    }

    /// <summary><paramref name="world"/> (XZ) kept in <paramref name="role"/>'s band along the pitch and <see cref="SoccerSettings.FieldMarginMeters"/> inside the field.</summary>
    public static Vector2 Keep(PlayingField field, int attacks, SoccerRole role, Vector2 world, SoccerSettings s)
    {
        Vector2 t = SoccerFormation.ToTeam(field, attacks, world);
        (float from, float to) = s.Band(SoccerFormation.LineOf(role));
        t.X = Math.Clamp(t.X, from, to);
        return SoccerFormation.ToWorld(field, attacks, SoccerFormation.Inside(field, t, MathF.Max(0f, s.FieldMarginMeters)));
    }

    // Whether a spot lies within `spacing` of one already taken.
    private static bool Crowded(Vector2 c, ReadOnlySpan<Vector2> taken, float spacing)
    {
        foreach (Vector2 t in taken)
            if (c.DistanceSquaredTo(t) < spacing * spacing)
                return true;
        return false;
    }
}
