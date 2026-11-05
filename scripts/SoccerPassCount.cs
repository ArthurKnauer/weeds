using System;

namespace Meadow;

/// <summary>
/// Match diagnostics (docs/soccer-polish.md, task 5): passes and completed passes per team. A pass is an accepted kick with
/// a named receiver (<see cref="Kicked"/>, from <see cref="Pumpkins"/>); it is completed when the receiver or another
/// team-mate of the passer is the next to take the ball (touch, dribble, head, kick or catch it: <see cref="Took"/>), and
/// lost when an opponent (or the player's hit, in no team) takes it first, the ball goes out or into a goal
/// (<see cref="Lost"/>), or the passer kicks again before anyone else touched it. The passer's own touches don't decide
/// it. Watched every step by <see cref="SoccerTeams.Step"/>; reset with the match.
/// </summary>
public sealed class SoccerPassCount
{
    /// <summary>Per team (<see cref="SoccerTeams.TeamOf"/>): passes kicked, and those completed.</summary>
    public readonly int[] Passes = new int[SoccerTeams.Count], Completed = new int[SoccerTeams.Count];
    /// <summary>The pass under way: its passer (a mob id), its team (−1: none under way), and the ball's touches and dribbler seen since.</summary>
    private int _passer = PumpkinKicks.NoHitter, _team = -1, _touches, _dribbler = PumpkinKicks.NoHitter;

    /// <summary>Whether a pass is under way, not decided yet.</summary>
    public bool Pending => _team >= 0;

    /// <summary>All passes, all completed.</summary>
    public int AllPasses => Passes[0] + Passes[1];
    public int AllCompleted => Completed[0] + Completed[1];

    /// <summary>The share of <paramref name="team"/>'s passes completed (−1: all teams), 0 without passes.</summary>
    public float Share(int team = -1)
    {
        int passes = team < 0 ? AllPasses : Passes[team], completed = team < 0 ? AllCompleted : Completed[team];
        return passes > 0 ? (float)completed / passes : 0f;
    }

    public void Reset()
    {
        Array.Clear(Passes);
        Array.Clear(Completed);
        _team = -1;
    }

    /// <summary>
    /// A pass left <paramref name="passer"/> (a mob id) of <paramref name="team"/> (−1: in no team, not counted), the ball's
    /// body contacts counting this kick being <paramref name="touches"/> (<see cref="KickablePumpkin.Touches"/>). A pass still
    /// under way is lost (its passer kicked again, nobody else touched it).
    /// </summary>
    public void Kicked(int passer, int team, int touches)
    {
        _team = -1;
        if (team < 0 || team >= SoccerTeams.Count)
            return;
        Passes[team]++;
        _passer = passer;
        _team = team;
        _touches = touches;
        _dribbler = PumpkinKicks.NoHitter;
    }

    /// <summary>The pass under way is lost (out of play, a goal, a new ball).</summary>
    public void Lost() => _team = -1;

    /// <summary>
    /// <paramref name="taker"/> (a mob id, or <see cref="PumpkinKicks.PlayerHitter"/>) of <paramref name="team"/> (−1: none)
    /// took the ball: the pass under way is completed when that is a team-mate of the passer, lost when anyone else; the
    /// passer's own touch decides nothing.
    /// </summary>
    public void Took(int taker, int team)
    {
        if (_team < 0 || taker == _passer || taker == PumpkinKicks.NoHitter)
            return;
        if (team == _team)
            Completed[_team]++;
        _team = -1;
    }

    /// <summary>
    /// One step's look at the ball (<paramref name="ball"/>; <paramref name="toucherTeam"/> the team of its last toucher,
    /// <see cref="KickablePumpkin.Toucher"/>, which every kick, header, tackle, catch and body contact sets), the dribbler (<paramref name="dribbler"/>, a mob id, of
    /// <paramref name="dribblerTeam"/>) and whether play is stopped (<paramref name="stopped"/>: out of play or a goal).
    /// </summary>
    public void Watch(in KickablePumpkin ball, int toucherTeam, int dribbler, int dribblerTeam, bool stopped)
    {
        if (_team < 0)
            return;
        if (stopped)
        {
            Lost();
            return;
        }
        if (ball.LastHitter == PumpkinKicks.PlayerHitter)
            Took(PumpkinKicks.PlayerHitter, -1);
        else if (ball.Touches != _touches)
        {
            _touches = ball.Touches;
            Took(ball.Toucher, toucherTeam);
        }
        if (_team >= 0 && dribbler != _dribbler)
        {
            _dribbler = dribbler;
            Took(dribbler, dribblerTeam);
        }
    }
}
