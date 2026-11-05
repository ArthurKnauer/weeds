using System;
using Godot;

namespace Meadow;

public partial class Pumpkins
{
    /// <summary>Where the ghost is (scene) while it is free to fetch a ball, else null: set by <see cref="Ghosts"/>.</summary>
    public Vector3? FetcherPosition { get; set; }

    /// <summary>The carried ball's centre this far in front of its taker's feet and this high above the ground (m).</summary>
    public const float HoldAhead = 0.5f + PumpkinKicks.Radius, HoldHeight = 1.1f;

    // The ball rolls on out of play; the restart's taker or the ghost collects it (DecideCollector).
    private void OutOfPlay(Pumpkin pumpkin, Vector2 from, Vector2 to)
    {
        if (Mobs.Store is not MobStore store || Goals?.Field is null || store.Soccer.Restart.Active) return;
        int toucher = pumpkin.Toucher != PumpkinKicks.NoHitter ? pumpkin.Toucher : pumpkin.LastHitter;
        int team = SoccerTeams.TeamOfMob(store, toucher);
        SoccerRestartState restart = SoccerRestart.Plan(Goals.Field, from, to, team, pumpkin.Id);
        SoccerRestart.Start(store, restart, (Vector2)WorldOrigin.Offset);
        DecideCollector(store, pumpkin);
    }

    // An NPC taker collects when it has the ball at its waiting spot no later than the ghost would; for the human the
    // ghost always does.
    private void DecideCollector(MobStore store, Pumpkin pumpkin)
    {
        store.Soccer.Restart.Held = false;
        store.Soccer.Restart.ByTaker = SoccerRestart.TakerMayCollect(store) && TakerSooner(store, pumpkin);
    }

    // Whether the restart's taker (not stunned) has the ball, where it will come to rest, back at its waiting spot
    // no later than the ghost would.
    private bool TakerSooner(MobStore store, Pumpkin pumpkin)
    {
        SoccerRestartState restart = store.Soccer.Restart;
        int i = SoccerDribble.IndexOf(store, restart.Taker);
        if (i < 0 || store.Action[i] == MobAction.Stunned)
            return false;
        Vector2 offset = (Vector2)WorldOrigin.Offset;
        Vector3 p = pumpkin.Body.GlobalPosition, v = pumpkin.Body.LinearVelocity;
        float deceleration = MathF.Max(0.1f, RollResistance * (float)ProjectSettings.GetSetting("physics/3d/default_gravity"));
        var level = new Vector2(v.X, v.Z);
        Vector2 rest = new Vector2(p.X, p.Z) + level * (level.Length() / (2f * deceleration)) + offset;
        Vector2? ghost = FetcherPosition is Vector3 g ? new Vector2(g.X, g.Z) + offset : null;
        return SoccerRestart.TakerCollects(store.Position[i] + offset, restart.Waiting, restart.Spot, rest, ghost,
            Mobs.Soccer.RunSpeed * SoccerHuman.Pace(store, i));
    }

    /// <summary>
    /// Every physics step of a restart the taker collects: it picks the ball up within reach, carries it in front at
    /// <see cref="HoldHeight"/> and sets it on the spot once it waits behind it. A stunned taker drops it for the ghost, and
    /// one that hasn't got it yet leaves it to the ghost once the ghost would be sooner (the ball rolled on far).
    /// </summary>
    private void CollectByTaker(MobStore store, Pumpkin pumpkin)
    {
        SoccerRestartState restart = store.Soccer.Restart;
        if (!restart.Active || !restart.ByTaker || restart.Delivered || restart.Ball != pumpkin.Id || pumpkin.Scoring >= 0f)
            return;
        int i = SoccerDribble.IndexOf(store, restart.Taker);
        if (i < 0 || store.Action[i] == MobAction.Stunned)
        {
            if (restart.Held)
                Drop(pumpkin.Id, Vector3.Zero);
            restart.ByTaker = restart.Held = false; // the ghost fetches it now (OutsideField)
            return;
        }
        Vector2 feet = store.Position[i];
        if (!restart.Held && !TakerSooner(store, pumpkin))
        {
            restart.ByTaker = false; // the ghost fetches it now (OutsideField)
            return;
        }
        if (!restart.Held)
        {
            Vector3 p = pumpkin.Body.GlobalPosition;
            float reach = Mobs.Soccer.ControlReach * store.Scale[i] + PumpkinKicks.Radius;
            if (pumpkin.Carried || AboveGround(p) > PumpkinKicks.KickHeight
                || new Vector2(p.X, p.Z).DistanceSquaredTo(feet) > reach * reach || !Carry(pumpkin.Id))
                return;
            restart.Held = true;
        }
        Vector2 ahead = feet + MobBrain.Forward(store.Heading[i]) * HoldAhead;
        MoveCarried(pumpkin.Id, new Vector3(ahead.X, GroundHeight(ahead.X, ahead.Y) + HoldHeight, ahead.Y));
        if (SoccerRestart.Ready(store, (Vector2)WorldOrigin.Offset))
            PlaceForRestart(pumpkin.Id);
    }

    private void RetrieveGoal(Pumpkin pumpkin)
    {
        if (Mobs.Store is not MobStore store || Goals?.Field is not PlayingField field) return;
        SoccerRestart.Start(store, new SoccerRestartState
        {
            Kind = SoccerRestartKind.Centre, Team = store.Soccer.KickingTeam, Ball = pumpkin.Id,
            Spot = field.Centre, Waiting = field.Centre, Inward = field.Along,
        }, (Vector2)WorldOrigin.Offset);
        OutsideField?.Invoke(pumpkin.Id, pumpkin.Body.GlobalPosition);
    }
    public Vector3? RestartDestination(int id)
    {
        if (Mobs.Store is not MobStore store || !store.Soccer.Restart.Active || store.Soccer.Restart.Ball != id) return null;
        Vector2 spot = store.Soccer.Restart.Spot;
        Vector3 scene = WorldOrigin.ToScene(spot.X, 0f, spot.Y);
        return scene with { Y = GroundHeight(scene.X, scene.Z) + PumpkinKicks.Radius };
    }
    public bool RestartTakerReady => Mobs.Store is MobStore store && SoccerRestart.Ready(store, (Vector2)WorldOrigin.Offset);

    /// <summary>The same physical ball is set down gently; a restart remains frozen until its authorized kick.</summary>
    public void PlaceForRestart(int id)
    {
        Pumpkin? pumpkin = _pumpkins.Find(p => p.Id == id);
        if (pumpkin == null || RestartDestination(id) is not Vector3 destination || Mobs.Store is not MobStore store) return;
        if (pumpkin.Carried) Drop(id, Vector3.Zero);
        foreach (GeometryInstance3D mesh in pumpkin.Meshes)
        {
            mesh.MaterialOverride = null;
            mesh.MaterialOverlay = _skinGlow;
        }
        pumpkin.Scoring = -1f;
        pumpkin.Body.GlobalPosition = destination;
        pumpkin.Body.LinearVelocity = pumpkin.Body.AngularVelocity = Vector3.Zero;
        pumpkin.Body.Sleeping = true;
        pumpkin.Body.Freeze = true;
        pumpkin.LastPosition = destination;
        pumpkin.Tracked = false;
        pumpkin.PatchBuilt = false;
        pumpkin.Landed = true;
        pumpkin.LastHitter = pumpkin.Toucher = pumpkin.Receiver = PumpkinKicks.NoHitter;
        pumpkin.Touches = 0;
        pumpkin.Still = RestSeconds;
        pumpkin.SinceFlight = KickCooldownSeconds;
        pumpkin.Out = default;
        store.Soccer.Restart.Held = false;
        SoccerRestart.Delivered(store);
        if (store.Soccer.Restart.Kind == SoccerRestartKind.Centre)
        {
            // After a goal play starts the moment the ball is down: everyone ran to its spot meanwhile.
            store.Soccer.Restart = new();
            store.Soccer.BallDropped();
            pumpkin.Body.Freeze = false;
        }
    }
}
