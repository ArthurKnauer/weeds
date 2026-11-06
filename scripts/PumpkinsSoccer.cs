using System;
using Godot;

namespace Meadow;

public partial class Pumpkins
{
    /// <summary>A held ball's centre this far in front of its holder's feet and this high above the ground (m): the goalie's hands.</summary>
    public const float HoldAhead = 0.5f + PumpkinKicks.Radius, HoldHeight = 1.1f;
    /// <summary>The puffs of smoke (<see cref="Puff"/>) round the ball and round the taker (m across, times its size), the taker's this high up.</summary>
    public const float BallPuffSize = 3f, TakerPuffSize = 3.2f, TakerPuffHeight = 0.9f;

    /// <summary>A puff of smoke as the ball or a restart's taker vanishes (false) or appears (true), at <c>at</c> (scene): <see cref="PumpkinAudio"/>'s poof.</summary>
    public event Action<Vector3, bool>? Poofed;

    /// <summary>A new match begins (<see cref="ResetMatch"/>): <see cref="Ghosts"/> lets go of any ball it fetches.</summary>
    public event Action? MatchReset;

    /// <summary>
    /// A new match: every ball is let go and its goal glow, restart and touches cleared, and the first ball goes back on
    /// the centre spot, at rest (the rest lie where they are). <see cref="Mobs.NewMatch"/> calls it with the mobs' refill.
    /// </summary>
    public void ResetMatch()
    {
        MatchReset?.Invoke();
        foreach (Pumpkin pumpkin in _pumpkins)
        {
            if (pumpkin.Carried)
                Uncarry(pumpkin);
            foreach (GeometryInstance3D mesh in pumpkin.Meshes)
            {
                mesh.MaterialOverride = null;
                mesh.MaterialOverlay = _skinGlow;
            }
            pumpkin.Scoring = -1f;
            pumpkin.Body.LinearVelocity = pumpkin.Body.AngularVelocity = Vector3.Zero;
            pumpkin.Body.Freeze = false;
            pumpkin.Velocity = Vector3.Zero;
            pumpkin.Tracked = false;
            pumpkin.PatchBuilt = false;
            pumpkin.LastHitter = pumpkin.Toucher = pumpkin.Receiver = PumpkinKicks.NoHitter;
            pumpkin.Touches = 0;
            pumpkin.Out = default;
        }
        if (_pumpkins.Count > 0 && Goals?.Field is PlayingField field)
        {
            Pumpkin ball = _pumpkins[0];
            Vector2 at = field.Centre - (Vector2)WorldOrigin.Offset;
            ball.Body.GlobalPosition = new Vector3(at.X, GroundHeight(at.X, at.Y) + PumpkinKicks.Radius, at.Y);
            ball.LastPosition = ball.Body.GlobalPosition;
            ball.Body.Sleeping = true;
        }
    }

    // The ball rolls on out of play while everyone takes up its place; TeleportForRestart brings it and its taker back.
    private void OutOfPlay(Pumpkin pumpkin, Vector2 from, Vector2 to)
    {
        if (Mobs.Store is not MobStore store || Goals?.Field is null || store.Soccer.Restart.Active) return;
        int toucher = pumpkin.Toucher != PumpkinKicks.NoHitter ? pumpkin.Toucher : pumpkin.LastHitter;
        int team = SoccerTeams.TeamOfMob(store, toucher);
        SoccerRestartState restart = SoccerRestart.Plan(Goals.Field, from, to, team, pumpkin.Id);
        SoccerRestart.Start(store, restart, (Vector2)WorldOrigin.Offset);
    }

    /// <summary>
    /// Every physics step of a kick-in, corner or goal kick whose ball isn't on its spot yet: once it has been out of play
    /// <see cref="SoccerSettings.RestartTeleportSeconds"/>, the ball and the taker vanish in a puff of smoke (and a poof)
    /// and appear, with the poof reversed, the ball on the spot and the taker behind it facing in, the human taker too.
    /// A stunned taker is waited for.
    /// </summary>
    private void TeleportForRestart(MobStore store, Pumpkin pumpkin, float dt)
    {
        SoccerRestartState restart = store.Soccer.Restart;
        if (!restart.Active || restart.Kind == SoccerRestartKind.Centre || restart.Ball != pumpkin.Id
            || pumpkin.Carried || pumpkin.Scoring >= 0f)
            return;
        int i = SoccerDribble.IndexOf(store, restart.Taker);
        if (restart.Delivered)
        {
            // The ball lies on its spot: a taker still walking back is poofed after all if it takes too long.
            if (restart.Walking && !KeepWalking(store, restart, i, dt))
                PoofTaker(store, restart, i);
            return;
        }
        restart.Waited += dt;
        if (restart.Waited < MathF.Max(0f, store.Soccer.Settings.RestartTeleportSeconds) || i < 0 || store.Action[i] == MobAction.Stunned)
            return;
        // The one place that decides how the taker gets behind the spot: it walks when it gets there in time, else it poofs.
        bool walks = SoccerRestart.ArrivalOf(store, i, (Vector2)WorldOrigin.Offset) == TakerArrival.Walk;
        PuffAt(pumpkin.Body.GlobalPosition, BallPuffSize, false);
        if (!walks)
            PuffTakerOut(store, i);
        PlaceForRestart(pumpkin.Id);
        if (RestartDestination(pumpkin.Id) is Vector3 spot)
            PuffAt(spot, BallPuffSize, true);
        if (walks)
        {
            restart.Walking = true;
            restart.WalkWaited = 0f;
            return;
        }
        PlaceTaker(store, restart, i);
    }

    // True while the walking taker (index i) may go on walking: not yet there, within the time it was given and a grace.
    private static bool KeepWalking(MobStore store, SoccerRestartState restart, int i, float dt)
    {
        if (i < 0 || SoccerRestart.Ready(store, (Vector2)WorldOrigin.Offset))
        {
            restart.Walking = false;
            return true;
        }
        restart.WalkWaited += dt;
        return restart.WalkWaited <= MathF.Max(0f, store.Soccer.Settings.RestartWalkSeconds) + SoccerRestart.WalkGraceSeconds;
    }

    private void PoofTaker(MobStore store, SoccerRestartState restart, int i)
    {
        restart.Walking = false;
        if (store.Action[i] == MobAction.Stunned) return;
        PuffTakerOut(store, i);
        PlaceTaker(store, restart, i);
    }

    private void PuffTakerOut(MobStore store, int i) =>
        PuffAt(new Vector3(store.Position[i].X, store.GroundHeight[i] + TakerPuffHeight * store.Scale[i], store.Position[i].Y), TakerPuffSize * store.Scale[i], false);

    // The taker: behind the spot, facing in, standing, its kick and swing dropped, with its puff.
    private void PlaceTaker(MobStore store, SoccerRestartState restart, int i)
    {
        Vector2 at = restart.Waiting - (Vector2)WorldOrigin.Offset;
        store.Position[i] = at;
        store.GroundHeight[i] = GroundHeight(at.X, at.Y);
        store.Heading[i] = store.TargetHeading[i] = MobBrain.HeadingTo(restart.Inward, store.Heading[i]);
        store.Velocity[i] = store.Desired[i] = Vector2.Zero;
        SoccerKick.Cancel(store, i);
        store.SwingLeft[i] = 0f;
        if (store.Action[i] == MobAction.Slide)
            MobBrain.BeginPlay(store, i);
        float scale = store.Scale[i];
        PuffAt(new Vector3(at.X, store.GroundHeight[i] + TakerPuffHeight * scale, at.Y), TakerPuffSize * scale, true);
    }

    private void PuffAt(Vector3 at, float size, bool appearing)
    {
        Puff.Spawn(this, at, size);
        Poofed?.Invoke(at, appearing);
    }

    /// <summary>
    /// Every physics step, the goalies' hands (docs/soccer-polish.md, task 4). A held ball follows its goalie's hands
    /// (<see cref="MobGoalie.HoldPoint"/>, <see cref="MobGoalie.HoldHeight"/>); a stunned goalie, one no longer holding it
    /// (the match was reset) or one that never punts drops it. A free ball in open play first touching a goalie's hands'
    /// zone (<see cref="MobGoalie.Reaches"/>) within its zone (<see cref="MobGoalie.InZone"/>) is caught by the chance its
    /// speed gives (<see cref="MobGoalie.CatchChance"/>, drawn once from the goalie's stream while the ball stays within
    /// reach): carried, its body off, so nobody else can touch it and it can't go out or score.
    /// </summary>
    private void KeeperCatch(MobStore store, Pumpkin pumpkin)
    {
        SoccerMatch match = store.Soccer;
        if (pumpkin.Keeper != PumpkinKicks.NoHitter)
        {
            int k = SoccerDribble.IndexOf(store, pumpkin.Keeper);
            if (k < 0 || match.Keeper != pumpkin.Keeper || match.KeeperBall != pumpkin.Id || store.Action[k] == MobAction.Stunned
                || match.KeeperHeld > MathF.Max(0f, match.Settings.KeeperHoldSeconds) + MobGoalie.PuntGiveUpSeconds)
            {
                if (match.Keeper == pumpkin.Keeper)
                    match.EndHold();
                Drop(pumpkin.Id, Vector3.Zero);
                return;
            }
            MoveCarried(pumpkin.Id, HeldAt(store, k));
            return;
        }
        if (pumpkin.Carried || pumpkin.Scoring >= 0f || Goals?.Field is not PlayingField field)
            return;
        Vector3 p = pumpkin.Body.GlobalPosition;
        Vector2 world = WorldOrigin.ToWorld(p);
        for (int g = 0; g < store.Count; g++)
        {
            if (store.Goal[g] < 0)
                continue;
            int id = store.Id[g];
            MobBody body = MobBody.Of(store, g, Mobs.KindSettings(store.Kind[g]), store.Position[g]);
            if (!MobGoalie.Reaches(body, store.Scale[g], p))
            {
                if (pumpkin.KeeperTried == id)
                    pumpkin.KeeperTried = PumpkinKicks.NoHitter;
                continue;
            }
            if (pumpkin.KeeperTried == id || !MobGoalie.MayCatch(store, g) || !MobGoalie.InZone(field, store.Goal[g], world)
                || (pumpkin.LastHitter == id && pumpkin.SinceFlight < KickCooldownSeconds))
                continue; // its own punt or clearance leaving its hands
            pumpkin.KeeperTried = id;
            float speed = pumpkin.Body.LinearVelocity.Length();
            if (MobRandom.Next01(ref store.Rng[g]) >= MobGoalie.CatchChance(speed, match.Settings) || !Carry(pumpkin.Id))
                continue;
            pumpkin.Keeper = id;
            pumpkin.LastHitter = pumpkin.Toucher = id;
            pumpkin.Receiver = PumpkinKicks.NoHitter;
            pumpkin.Touches++;
            match.Hold(id, pumpkin.Id);
            SoccerKick.Cancel(store, g);
            store.Action[g] = MobAction.Guard;
            store.Left[g] = 0f;
            MoveCarried(pumpkin.Id, HeldAt(store, g));
            return;
        }
    }

    // Where goalie k holds the ball's centre (scene).
    private Vector3 HeldAt(MobStore store, int k)
    {
        Vector2 at = MobGoalie.HoldPoint(store, k);
        return new Vector3(at.X, GroundHeight(at.X, at.Y) + MobGoalie.HoldHeight(store, k), at.Y);
    }

    // The goalie's punt reached its contact: the held ball lets go on its foot, its body back, for the kick to launch it.
    private bool ReleaseForPunt(Pumpkin pumpkin)
    {
        if (Mobs.Store is not MobStore store)
            return false;
        int k = SoccerDribble.IndexOf(store, pumpkin.Keeper);
        if (k < 0)
            return false;
        Vector2 at = MobGoalie.HoldPoint(store, k);
        Uncarry(pumpkin);
        store.Soccer.EndHold();
        pumpkin.Body.GlobalPosition = new Vector3(at.X, GroundHeight(at.X, at.Y) + PumpkinKicks.Radius, at.Y);
        pumpkin.LastPosition = pumpkin.Body.GlobalPosition;
        pumpkin.Body.Freeze = false;
        pumpkin.Body.Sleeping = false;
        return true;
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
