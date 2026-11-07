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
        _humanTeam = Solo ? 0 : Math.Clamp(team, 0, 1); // the test map has only a skeleton
        _humanEnabled = true;
        if (_store == null || _spawn.Field == null) return;
        if (SoccerHuman.Select(_store, _humanTeam) < 0) return;
        if (_startPending) TakeKickOff(_store); // before the body binds: it never stands anywhere else
        Target.SoccerMobs = this;
        Target.EnableSoccerBody();
        Target.FollowSoccer(_store, true);
    }
    /// <summary>
    /// A new match with the human on <paramref name="team"/>: the field is filled anew (everyone on the kick-off spots, the
    /// score 0 : 0 on both cards, the first kick-off, <see cref="SoccerMatch.Reset"/>), the balls put down and the ball on
    /// the centre spot (<see cref="Pumpkins.ResetMatch"/>), and the human takes its slot in the team. All at once, before the
    /// next physics step: with the refill left to the next frame, that step ran on the old match, and its restart (a poof
    /// under way or due) carried the ball just put on the centre spot back to its old restart spot, or off for good.
    /// </summary>
    public void NewMatch(int team)
    {
        _humanTeam = Solo ? 0 : Math.Clamp(team, 0, 1); // the test map has only a skeleton
        _humanEnabled = true;
        _refill = true;
        if (_store != null && (Goals == null || _spawn.Field != null))
        {
            var centre = new Vector2(Target.GlobalPosition.X, Target.GlobalPosition.Z);
            Refill(centre);
            _store.Soccer.Settings = Soccer;
            EnsureHuman();
            KeepBodies(_store, centre); // the balls bounce off the new bodies from the next step, not the old ones
            Refilled?.Invoke();
        }
        GetNodeOrNull<Pumpkins>("Pumpkins")?.ResetMatch();
    }

    // Set after a fill that has a human: its figure takes the game's first kick-off once it exists.
    private bool _startPending;

    /// <summary>The team kicking off a fresh match: the human's, or the default (the skeletons) with no human.</summary>
    private int FirstKickOff
    {
        get { DecideHuman(); return _humanEnabled ? _humanTeam : SoccerMatch.FirstKickOff; }
    }

    // The human's team (the flag, else random; the skeletons in an automated run or on the test map) and whether there is a human.
    private void DecideHuman()
    {
        if (_humanTeam >= 0) return;
        _humanEnabled = !CommandLine.Has("--spectator") && CommandLine.Value("--bench") == null;
        _humanTeam = Solo ? 0 : CommandLine.Value("--team") switch
        {
            "skeleton" => 0, "zombie" => 1,
            _ => CommandLine.AutomatedRun ? 0 : Random.Shared.Next(2),
        };
    }

    // The human's figure (it exists now) stands by the ball and the match waits for its kick. An automated run
    // (bench, screenshot) takes no input: its figure stays on its spot so the kicking team's NPCs take the kick-off.
    private void TakeKickOff(MobStore store)
    {
        _startPending = false;
        SoccerMatch match = store.Soccer;
        int i = SoccerDribble.IndexOf(store, match.HumanId);
        if (CommandLine.AutomatedRun || _spawn.Field is not PlayingField field || match.Phase != SoccerPhase.KickOff
            || match.KickingTeam != SoccerTeams.TeamOf(store.Kind[i]))
            return;
        match.HumanStart = true;
        Vector2 at = SoccerTeams.HumanKickOffSpot(field, match.KickingTeam);
        store.Spot[i] = at;
        store.Position[i] = at - WorldOffset;
        PlaceOnGround(store, i, new Vector2(Target.GlobalPosition.X, Target.GlobalPosition.Z));
    }

    private void EnsureHuman()
    {
        if (_store == null || _spawn.Field == null) return;
        DecideHuman();
        if (_humanEnabled && SoccerDribble.IndexOf(_store, _store.Soccer.HumanId) < 0)
            SelectHumanTeam(_humanTeam);
    }
}
