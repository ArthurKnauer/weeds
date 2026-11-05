using System;
using System.Globalization;
using Godot;

namespace Meadow.Tests;

/// <summary>Observes a real physics match; no emulated player input. Run tests/soccer_match.tscn.</summary>
public partial class SoccerMatchProbe : Node
{
    private Mobs _mobs = null!;
    private Goals _goals = null!;
    private int _passes, _lobs, _kicks, _changes, _lastTeam = -1;
    private double _elapsed, _nextReport = 15.0;
    private double _seconds = 75.0;
    public override void _Ready()
    {
        PlayerSettings.Enabled = false;
        if (double.TryParse(CommandLine.Value("--soccer-match"), NumberStyles.Float, CultureInfo.InvariantCulture, out double seconds))
            _seconds = Math.Clamp(seconds, 1.0, 600.0);
        var game = GD.Load<PackedScene>("res://scenes/main.tscn").Instantiate<Node3D>();
        AddChild(game);
        _mobs = game.GetNode<Mobs>("Mobs");
        _goals = game.GetNode<Goals>("Goals");
        game.GetNode<Pumpkins>("Mobs/Pumpkins").SoccerKicked += kick =>
        {
            _kicks++;
            if (kick.Target >= 0) _passes++;
            if (kick.Kick == SoccerKickKind.Lob) _lobs++;
        };
    }
    public override async void _Process(double delta)
    {
        _elapsed += delta;
        if (_mobs.Store is not MobStore store) return;
        int team = store.Soccer.Possession.Team;
        if (team >= 0)
        {
            if (_lastTeam >= 0 && team != _lastTeam) _changes++;
            _lastTeam = team;
        }
        if (_elapsed >= _nextReport)
        {
            GD.Print($"MATCH {_elapsed:F1}s: goals={_goals.Scored}, passes={_passes}, kicks={_kicks}, lobs={_lobs}, possession_changes={_changes}, dribbler={store.Soccer.Dribbler}, ball={store.Soccer.Ball}");
            _nextReport += 15.0;
        }
        if (_elapsed < _seconds) return;
        SetProcess(false);
        GD.Print($"MATCH FINAL {_elapsed:F1}s: goals={_goals.Scored}, passes={_passes}, kicks={_kicks}, lobs={_lobs}, possession_changes={_changes}");
        if (CommandLine.Value("--soccer-match-shot") is string path)
        {
            Banner.HideForCapture();
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            GetViewport().GetTexture().GetImage().SavePng(path);
        }
        GetTree().Quit();
    }
}
