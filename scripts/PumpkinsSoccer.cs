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
