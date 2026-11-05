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
    private PlayerController _player = null!;
    private bool _demoStarted, _tuningShown;
    private double _seconds = 75.0;
    public override void _Ready()
    {
        PlayerSettings.Enabled = false;
        if (double.TryParse(CommandLine.Value("--soccer-match"), NumberStyles.Float, CultureInfo.InvariantCulture, out double seconds))
            _seconds = Math.Clamp(seconds, 1.0, 600.0);
        var game = GD.Load<PackedScene>("res://scenes/main.tscn").Instantiate<Node3D>();
        AddChild(game);
        _mobs = game.GetNode<Mobs>("Mobs");
        _player = game.GetNode<PlayerController>("Player");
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
        if (CommandLine.Has("--slide-demo") && !_demoStarted && _elapsed >= 3.8)
        {
            _demoStarted = true;
            Camera3D camera = GetViewport().GetCamera3D()!;
            Vector3 p = _player.GlobalPosition;
            Vector3 forward = -camera.GlobalBasis.Z;
            Vector2 look = new Vector2(forward.X, forward.Z).Normalized();
            Vector2 side = new(look.Y, -look.X);
            int i = Array.FindIndex(store.Role, role => role >= 0);
            store.Position[i] = new Vector2(p.X, p.Z) + look * 4f - side * 1f;
            store.GroundHeight[i] = p.Y;
            store.Action[i] = MobAction.Play;
            store.Lift[i] = 0f; store.Flight[i] = Vector3.Zero;
            store.SlideCooldown[i] = 0f;
            SoccerSlide.Begin(store, i, side);
        }
        if (CommandLine.Has("--slide-tuning") && !_tuningShown && _elapsed >= 1.0)
        {
            _tuningShown = true;
            foreach (Node node in _mobs.GetParent().FindChildren("*", "FoldableContainer", true, false))
                if (node is FoldableContainer fold && fold.GetParent().GetParent() is ScrollContainer scroll && scroll.Name == "Soccer")
                    fold.Folded = fold.Title != "Slide tackles";
        }
        int team = store.Soccer.Possession.Team;
        if (team >= 0)
        {
            if (_lastTeam >= 0 && team != _lastTeam) _changes++;
            _lastTeam = team;
        }
        if (_elapsed >= _nextReport)
        {
            GD.Print($"MATCH {_elapsed:F1}s: goals={_goals.Scored}, passes={_passes}, kicks={_kicks}, lobs={_lobs}, possession_changes={_changes}, slides={store.Soccer.Slides}, ball_tackles={store.Soccer.SlideBallHits}, body_tackles={store.Soccer.SlideBodyHits}, dribbler={store.Soccer.Dribbler}, ball={store.Soccer.Ball}");
            var restart = store.Soccer.Restart;
            int taker = SoccerDribble.IndexOf(store, restart.Taker);
            GD.Print($"MATCH RESTART kind={restart.Kind}, delivered={restart.Delivered}, taker={restart.Taker}, gap={(taker >= 0 ? (store.Position[taker] + (Vector2)WorldOrigin.Offset).DistanceTo(restart.Waiting) : -1f):F2}, charge={(taker >= 0 ? store.Charge[taker] : 0f):F2}, action={(taker >= 0 ? store.Action[taker] : MobAction.Wait)}, ghost={_mobs.GetParent().GetNode<Ghosts>("Ghosts").Phase}");
            _nextReport += 15.0;
        }
        if (_elapsed < _seconds) return;
        SetProcess(false);
        Camera3D? debugCamera = GetViewport().GetCamera3D();
        GD.Print($"MATCH VIEW player={_player.GlobalPosition} eye={_player.CurrentEyeHeight} camera_local={debugCamera?.Position} third={_player.ThirdPerson}");
        GD.Print($"MATCH FINAL {_elapsed:F1}s: goals={_goals.Scored}, passes={_passes}, kicks={_kicks}, lobs={_lobs}, possession_changes={_changes}, slides={store.Soccer.Slides}, ball_tackles={store.Soccer.SlideBallHits}, body_tackles={store.Soccer.SlideBodyHits}");
        if (CommandLine.Value("--soccer-match-shot") is string path)
        {
            Banner.HideForCapture();
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            GetViewport().GetTexture().GetImage().SavePng(path);
        }
        GetTree().Quit();
    }
}
