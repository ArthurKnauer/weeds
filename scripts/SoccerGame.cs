using System;
using Godot;

namespace Meadow;

public partial class Mobs
{
    private int _humanTeam = -1;
    public int HumanTeam => _humanTeam;
    private bool _humanEnabled;
    public void SelectHumanTeam(int team)
    {
        _humanTeam = Math.Clamp(team, 0, 1);
        _humanEnabled = true;
        if (_store == null || _spawn.Field == null) return;
        if (SoccerHuman.Select(_store, _humanTeam) < 0) return;
        Target.SoccerMobs = this;
        Target.EnableSoccerBody();
        Target.FollowSoccer(_store, true);
    }
    /// <summary>
    /// A new match with the human on <paramref name="team"/>: the field is filled anew next frame (everyone on the kick-off
    /// spots, the score 0 : 0 on both cards, the first kick-off, <see cref="SoccerMatch.Reset"/>), the balls put down and the
    /// ball on the centre spot (<see cref="Pumpkins.ResetMatch"/>), and the human takes its slot in the team.
    /// </summary>
    public void NewMatch(int team)
    {
        _humanTeam = Math.Clamp(team, 0, 1);
        _humanEnabled = true;
        _refill = true;
        GetNodeOrNull<Pumpkins>("Pumpkins")?.ResetMatch();
    }

    private void EnsureHuman()
    {
        if (_store == null || _spawn.Field == null) return;
        if (_humanTeam < 0)
        {
            _humanEnabled = !CommandLine.Has("--spectator") && CommandLine.Value("--bench") == null;
            _humanTeam = CommandLine.Value("--team") switch
            {
                "skeleton" => 0, "zombie" => 1,
                _ => CommandLine.AutomatedRun ? 0 : Random.Shared.Next(2),
            };
        }
        if (_humanEnabled && SoccerDribble.IndexOf(_store, _store.Soccer.HumanId) < 0)
            SelectHumanTeam(_humanTeam);
    }
}
