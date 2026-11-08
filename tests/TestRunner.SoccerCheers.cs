using System;
using System.Collections.Generic;
using Godot;

namespace Meadow.Tests;

public partial class TestRunner
{
    [Test("Soccer cheers: the median is per axis, the middle two averaged when even")]
    private static void SoccerCheersMedian()
    {
        Vector3 odd = SoccerCheers.Median([new(0, 5, 9), new(10, 1, 2), new(4, 3, 100)]);
        Check(odd.IsEqualApprox(new Vector3(4, 3, 9)), $"odd median {odd}");
        Vector3 even = SoccerCheers.Median([new(0, 0, 0), new(10, 2, 4), new(2, 8, 6), new(100, 4, 8)]);
        Check(even.IsEqualApprox(new Vector3(6, 3, 5)), $"even median {even}");
        Check(SoccerCheers.Median([]) == Vector3.Zero, "no points: not zero");
    }

    [Test("Soccer cheers: the far players cheer once at their median, up to three near ones each with a voice of their own, every start within 0.5 s")]
    private static void SoccerCheersPlan()
    {
        var players = new List<Vector3>();
        for (int i = 0; i < 5; i++) players.Add(new Vector3(i, 0, 0));          // near the listener at the origin
        for (int i = 0; i < 4; i++) players.Add(new Vector3(30 + i * 10, 1, 7)); // far
        uint rng = 123;
        List<Cheer> cheers = SoccerCheers.Plan(players, Vector2.Zero, ref rng);
        Check(cheers.Count == 4, $"{cheers.Count} cheers, not 1 crowd + 3 near");
        Check(cheers[0].Voice == SoccerCheers.Crowd && cheers[0].At.IsEqualApprox(new Vector3(45, 1, 7)), $"crowd {cheers[0]}");
        var voices = new HashSet<int>();
        var places = new HashSet<float>();
        foreach (Cheer c in cheers)
        {
            Check(c.Delay >= 0f && c.Delay < SoccerCheers.MaxDelay, $"delay {c.Delay}");
            if (c.Voice == SoccerCheers.Crowd) continue;
            Check(c.Voice is >= 1 and <= SoccerCheers.Voices, $"voice {c.Voice}");
            Check(c.At.X <= 4f && c.At.Y == 0f, $"a cheer not at a near player: {c.At}");
            voices.Add(c.Voice);
            places.Add(c.At.X);
        }
        Check(voices.Count == 3 && places.Count == 3, "three near cheers must differ in voice and player");
        uint again = 123;
        List<Cheer> repeat = SoccerCheers.Plan(players, Vector2.Zero, ref again);
        Check(repeat.Count == cheers.Count && repeat.TrueForAll(r => cheers.Contains(r)), "the same seed gave other cheers");
        // The choice of near players varies with the draws.
        var firsts = new HashSet<float>();
        for (uint seed = 1; seed < 40; seed++)
        {
            uint r = seed;
            firsts.Add(SoccerCheers.Plan(players, Vector2.Zero, ref r)[1].At.X);
        }
        Check(firsts.Count > 1, "the near player never varies");
    }

    [Test("Soccer cheers: only near players (fewer than three, all of them), only far ones (no near cheers), the edge at 10 m, nobody")]
    private static void SoccerCheersEdges()
    {
        uint rng = 5;
        List<Cheer> two = SoccerCheers.Plan([new(1, 0, 0), new(0, 0, 9.9f)], Vector2.Zero, ref rng);
        Check(two.Count == 2 && two.TrueForAll(c => c.Voice != SoccerCheers.Crowd), "two near players: two own cheers, no crowd");
        List<Cheer> far = SoccerCheers.Plan([new(50, 0, 0), new(60, 0, 0)], Vector2.Zero, ref rng);
        Check(far.Count == 1 && far[0].Voice == SoccerCheers.Crowd && far[0].At.X == 55f, "far only: one crowd cheer at the median");
        List<Cheer> edge = SoccerCheers.Plan([new(10.5f, 0, 0)], Vector2.Zero, ref rng);
        Check(edge.Count == 1 && edge[0].Voice == SoccerCheers.Crowd, "a player past 10 m counted near");
        Check(SoccerCheers.Plan([], Vector2.Zero, ref rng).Count == 0, "nobody cheers");
        List<Cheer> mix = SoccerCheers.Plan([new(0, 0, 0), new(3, 0, 0), new(5, 0, 0), new(7, 0, 0), new(80, 0, 0)], Vector2.Zero, ref rng);
        Check(mix.Count == 4, "four near players: the crowd and three own cheers");
    }

    [Test("Soccer cheers: a team's voices are its own (skeleton team 0, zombie team 1), the scoring team is the other goal's, players are the team's field players and goalie")]
    private static void SoccerCheersTeams()
    {
        Check(SoccerCheers.SoundName(0, 2) == "skel_yay_02" && SoccerCheers.SoundName(1, 3) == "zomb_yay_03", "voice file names");
        Check(SoccerCheers.SoundName(1, SoccerCheers.Crowd) == "yay_many", "the crowd's file");
        MobStore store = SoccerTeamsStore();
        for (int team = 0; team < 2; team++)
        {
            int expected = 0;
            for (int i = 0; i < store.Count; i++)
                if ((store.Role[i] >= 0 || store.Goal[i] >= 0) && store.Kind[i] == MobGoalie.Keepers[team]) expected++;
            List<Vector3> players = SoccerCheers.Players(store, team);
            Check(players.Count == expected && expected > 1, $"team {team}: {players.Count} players, {expected} expected");
            bool goalie = false;
            for (int i = 0; i < store.Count; i++)
                goalie |= store.Goal[i] >= 0 && store.Kind[i] == MobGoalie.Keepers[team];
            Check(goalie, $"team {team} has no goalie in the store");
        }
        // A ball into goal g is scored by team 1 - g (SoccerMatch.Scored): the cheering team.
        var match = new SoccerMatch();
        match.Scored(0);
        Check(match.Score[1] == 1 && match.Score[0] == 0, "goal 0 is not team 1's");
    }

    [Test("Soccer cheers: after an own goal the far players laugh instead of cheering; the near voices are the same; an own goal is the last player's (its touch, else its kick) defending that goal, a goalie's parry not counted")]
    private static void SoccerCheersOwnGoal()
    {
        Check(SoccerCheers.SoundName(0, SoccerCheers.Laugh) == "laugh" && SoccerCheers.SoundName(1, SoccerCheers.Laugh) == "laugh", "the laugh's file");
        List<Vector3> players = [new(0, 0, 0), new(3, 0, 0), new(40, 0, 0), new(60, 0, 0)];
        uint a = 5u, b = 5u;
        List<Cheer> cheer = SoccerCheers.Plan(players, Vector2.Zero, ref a), laugh = SoccerCheers.Plan(players, Vector2.Zero, ref b, ownGoal: true);
        Check(cheer[0].Voice == SoccerCheers.Crowd && laugh[0].Voice == SoccerCheers.Laugh, $"the far players' sound: {cheer[0].Voice} for a goal, {laugh[0].Voice} for an own goal");
        Check(laugh.Count == cheer.Count && laugh[0].At == cheer[0].At, "the laugh is not where the crowd's cheer would be");
        for (int k = 1; k < cheer.Count; k++)
            Check(laugh[k] == cheer[k], "an own goal changed a near player's cheer");

        MobStore store = SoccerTeamsStore();
        int skeleton = FieldPlayer(store, 0), zombie = FieldPlayer(store, 1), zombieKeeper = -1;
        for (int i = 0; i < store.Count; i++)
            if (store.Goal[i] == 1) zombieKeeper = i;
        int none = PumpkinKicks.NoHitter;
        // Goal 1 is the zombies' (team t keeps goal t).
        Check(!SoccerCheers.OwnGoal(store, 1, store.Id[skeleton], none), "a skeleton's touch into the zombies' goal counted as an own goal");
        Check(SoccerCheers.OwnGoal(store, 1, store.Id[zombie], none), "a zombie's touch into its own goal was not an own goal");
        Check(SoccerCheers.OwnGoal(store, 1, none, store.Id[zombie]), "a zombie's kick into its own goal (no touch after) was not an own goal");
        Check(!SoccerCheers.OwnGoal(store, 1, store.Id[zombieKeeper], store.Id[skeleton]), "the zombie goalie's parry of a skeleton's shot counted as an own goal");
        Check(SoccerCheers.OwnGoal(store, 1, store.Id[zombieKeeper], store.Id[zombieKeeper]), "the zombie goalie kicking into its own goal was not an own goal");
        Check(!SoccerCheers.OwnGoal(store, 1, none, none), "a goal nobody touched counted as an own goal");
    }

    [Test("Soccer steal: the match tells where a steal happened (the ball), for the whiff; the first take of a free ball is none")]
    private static void SoccerStealTold()
    {
        int h = StealSetup(out MobStore store, out KickablePumpkin ball, out int o);
        Check(store.Soccer.Steals == 0, "a steal before any");
        store.Position[o] = ball.Position + new Vector2(1f, 0f) * (ball.Position.DistanceTo(store.Position[h]) - 0.1f);
        SoccerDribble.Update(store, true, ball, SoccerField, SoccerOffset);
        Check(store.Soccer.Steals == 1, "no steal counted");
        Check(Mathf.IsEqualApprox(store.Soccer.StealAt.X, ball.Position.X) && Mathf.IsEqualApprox(store.Soccer.StealAt.Z, ball.Position.Y), $"steal told at {store.Soccer.StealAt}, ball at {ball.Position}");
        // Taking a free ball (the setup's first dribble) did not count: Steals was 0 after StealSetup.
    }
}
