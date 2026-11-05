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
