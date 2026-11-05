using Godot;

namespace Meadow;

public partial class Pumpkins
{
    private void OutOfPlay(Pumpkin pumpkin, Vector3 from, Vector3 to)
    {
        if (Mobs.Store is not MobStore store || Goals?.Field is not PlayingField field || store.Soccer.Restart.Active) return;
        int toucher = pumpkin.Toucher != PumpkinKicks.NoHitter ? pumpkin.Toucher : pumpkin.LastHitter;
        int team = SoccerTeams.TeamOfMob(store, toucher);
        SoccerRestartState restart = SoccerRestart.Plan(field, WorldOrigin.ToWorld(from), WorldOrigin.ToWorld(to), team, pumpkin.Id);
        SoccerRestart.Start(store, restart, (Vector2)WorldOrigin.Offset);
        pumpkin.Body.LinearVelocity = pumpkin.Body.AngularVelocity = Vector3.Zero;
        pumpkin.Body.Freeze = true;
        pumpkin.Velocity = Vector3.Zero;
        OutsideField?.Invoke(pumpkin.Id, to);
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
        SoccerRestart.Delivered(store);
        if (store.Soccer.Restart.Kind == SoccerRestartKind.Centre)
        {
            store.Soccer.Restart = new();
            pumpkin.Body.Freeze = false;
        }
    }
}
