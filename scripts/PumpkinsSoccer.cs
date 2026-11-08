using System;
using System.Linq;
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
    /// A new match: every ball is let go, its goal glow, restart and touches cleared and its motion stopped (speed, spin and
    /// speed cap, <see cref="Settle"/>), and the first ball goes back on the centre spot (the rest lie where they are). <see cref="Mobs.NewMatch"/> calls it with the mobs' refill.
    /// </summary>
    public void ResetMatch()
    {
        MatchReset?.Invoke();
        foreach (Pumpkin pumpkin in _pumpkins)
        {
            UnlockRestartBall(pumpkin);
            if (pumpkin.Carried)
                Uncarry(pumpkin);
            foreach (GeometryInstance3D mesh in pumpkin.Meshes)
            {
                mesh.MaterialOverride = null;
                mesh.MaterialOverlay = _skinGlow;
                mesh.Visible = true; // a match reset in mid-poof
            }
            pumpkin.Scoring = -1f;
            pumpkin.Body.Freeze = false;
            pumpkin.Tracked = false;
            pumpkin.PatchBuilt = false;
            Settle(pumpkin);
        }
        if (_pumpkins.Count > 0 && Goals?.Field is PlayingField field)
        {
            Vector2 at = field.Centre - (Vector2)WorldOrigin.Offset;
            SetDown(_pumpkins[0], new Vector3(at.X, GroundHeight(at.X, at.Y) + PumpkinKicks.Radius, at.Y));
        }
    }

    // The ball rolls on out of play while everyone takes up its place; TeleportForRestart brings it and its taker back.
    private void OutOfPlay(Pumpkin pumpkin, Vector2 from, Vector2 to)
    {
        if (Mobs.Store is not MobStore store || Goals?.Field is null || store.Soccer.Restart.Active) return;
        int toucher = pumpkin.Toucher != PumpkinKicks.NoHitter ? pumpkin.Toucher : pumpkin.LastHitter;
        int team = SoccerTeams.TeamOfMob(store, toucher);
        SoccerRestartState restart = pumpkin.EntryRestart is SoccerRestartState failed
            ? SoccerRestart.Forfeit(failed)
            : SoccerRestart.Plan(Goals.Field, from, to, team, pumpkin.Id);
        pumpkin.EntryRestart = null;
        SoccerRestart.Start(store, restart, (Vector2)WorldOrigin.Offset);
    }

    /// <summary>
    /// The failsafe for a ball that clipped through the ground (<see cref="FallDepth"/> under it at <paramref name="at"/>,
    /// scene): in a match it stops under the ground, out of play, and restarts (<see cref="SoccerRestart.Fallen"/>: from
    /// the line outside the field, from a goalie within it), or, already the restart's ball lying on its spot, is put back
    /// there again (<see cref="TeleportForRestart"/> brings it up). Without a match, or while another ball's restart
    /// runs, it is set down on the ground where it fell.
    /// </summary>
    private void FellThrough(Pumpkin pumpkin, Vector3 at)
    {
        // Rare and easily taken for a teleport (the ball vanishes and poofs onto a restart's spot): told, to find out why.
        if (!pumpkin.Body.Freeze) // once: frozen under the ground it comes here every step until the poof
            GD.PushWarning($"Ball {pumpkin.Id} fell through the ground at {WorldOrigin.ToWorld(at)} (world XZ), {-AboveGround(at):F1} m under it, at {pumpkin.Body.LinearVelocity.Length():F1} m/s");
        MobStore? store = Mobs.Store;
        SoccerRestartState? restart = store?.Soccer.Restart;
        if (store == null || Goals?.Field is not PlayingField field || restart!.Active && restart.Ball != pumpkin.Id)
        {
            SetDown(pumpkin, new Vector3(at.X, GroundHeight(at.X, at.Z) + PumpkinKicks.Radius, at.Z));
            return;
        }
        pumpkin.Body.LinearVelocity = pumpkin.Body.AngularVelocity = Vector3.Zero;
        pumpkin.Body.Freeze = true; // until the restart's poof brings it up (SetDown unfreezes it)
        pumpkin.Velocity = Vector3.Zero;
        pumpkin.LastPosition = at;
        if (restart.Active)
        {
            MovedOutOfPlay(store, pumpkin);
            return;
        }
        int toucher = pumpkin.Toucher != PumpkinKicks.NoHitter ? pumpkin.Toucher : pumpkin.LastHitter;
        SoccerRestartState fallen = SoccerRestart.Fallen(field, WorldOrigin.ToWorld(at), SoccerTeams.TeamOfMob(store, toucher), pumpkin.Id);
        SoccerRestart.Start(store, fallen, (Vector2)WorldOrigin.Offset);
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
        if (!restart.Active || restart.Kind == SoccerRestartKind.Centre || restart.Ball != pumpkin.Id || pumpkin.Scoring >= 0f)
            return;
        int i = SoccerDribble.IndexOf(store, restart.Taker);
        if (restart.Flying)
        {
            FlyRestart(store, restart, pumpkin, i, dt);
            return;
        }
        if (pumpkin.Carried)
            return;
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
        Vector3 ballFrom = pumpkin.Body.GlobalPosition, spot = RestartDestination(pumpkin.Id) ?? ballFrom;
        PuffAt(ballFrom, BallPuffSize, false);
        Carry(pumpkin.Id); // out of play for the flight: nobody can touch it
        foreach (GeometryInstance3D mesh in pumpkin.Meshes)
            mesh.Visible = false;
        _flightFrom = ballFrom;
        _flightTo = spot;
        float meters = ballFrom.DistanceTo(spot);
        if (!walks)
            meters = MathF.Max(meters, StartTakerFlight(store, restart, i));
        restart.Walking = walks;
        restart.WalkWaited = 0f;
        restart.Flying = true;
        restart.FlightBall = true;
        restart.FlightTaker = !walks;
        restart.FlightAge = 0f;
        restart.FlightTotal = PoofTrail.Seconds(meters);
        _trailLaid = 0;
    }

    private float _demoAge;
    private bool _demoDone;

    /// <summary>
    /// `-- --poof-freeze=SECONDS`, for screenshots: 1 s in, the ball is set just over the end line the view looks at with
    /// every taker poofing (<see cref="SoccerSettings.RestartWalkSeconds"/> 0), and time stops once the poof has flown that long.
    /// </summary>
    private void PoofFreezeDemo(MobStore store, float dt)
    {
        if (_demoDone || !float.TryParse(CommandLine.Value("--poof-freeze"), System.Globalization.CultureInfo.InvariantCulture, out float freezeAt)
            || Goals?.Field is not PlayingField f || _pumpkins.Count == 0)
            return;
        SoccerRestartState r = store.Soccer.Restart;
        if (r.Flying && r.FlightAge >= freezeAt)
        {
            _demoDone = true;
            GameTime.Frozen = true;
            return;
        }
        _demoAge += dt;
        if (_demoAge < 1f || r.Active)
            return;
        store.Soccer.Settings.RestartWalkSeconds = 0f;
        Camera3D? camera = GetViewport().GetCamera3D();
        Vector3 ahead = camera != null ? camera.GlobalPosition - camera.GlobalBasis.Z * 60f : Vector3.Zero; // what the view looks at
        Vector2 rel = WorldOrigin.ToWorld(ahead) - f.Centre;
        float end = rel.Dot(f.Along) >= 0f ? 1f : -1f;
        Vector2 outAt = f.Centre + f.Along * (end * (f.Length * 0.5f + 1.1f)) + f.Across * Math.Clamp(rel.Dot(f.Across), -8f, 8f); // just over the end line
        Pumpkin ball = _pumpkins[0];
        ball.Body.GlobalPosition = WorldOrigin.ToScene(outAt.X, PitchSurface.Current!.Level + PumpkinKicks.Radius, outAt.Y);
        ball.Body.LinearVelocity = Vector3.Zero;
    }

    // The ball (scene), the taker's feet's source and its place behind the spot (scene) of the poof under way.
    private Vector3 _flightFrom, _flightTo, _takerFrom, _takerTo;
    private int _trailLaid;

    // The taker puffs out where it stands and is put behind the spot at once, undrawn until its poof-in; returns the metres it flies.
    private float StartTakerFlight(MobStore store, SoccerRestartState restart, int i)
    {
        PuffTakerOut(store, i);
        _takerFrom = TakerPuffAt(store, i);
        PlaceTaker(store, restart, i);
        _takerTo = TakerPuffAt(store, i);
        return _takerFrom.DistanceTo(_takerTo);
    }

    // One step of a poof's flight: trail puffs from the poof-outs to the places, and at its end the poof-ins.
    private void FlyRestart(MobStore store, SoccerRestartState restart, Pumpkin pumpkin, int i, float dt)
    {
        restart.FlightAge += dt;
        int laid = PoofTrail.Laid(restart.FlightAge, restart.FlightTotal);
        for (; _trailLaid < laid; _trailLaid++)
        {
            float t = _trailLaid * PoofTrail.Spacing / restart.FlightTotal;
            if (restart.FlightBall)
                Puff.Spawn(this, PoofTrail.At(_flightFrom, _flightTo, t), PoofTrail.BallPuffSize, PoofTrail.PuffSeconds);
            if (restart.FlightTaker && i >= 0)
                Puff.Spawn(this, PoofTrail.At(_takerFrom, _takerTo, t), PoofTrail.TakerPuffSize * store.Scale[i], PoofTrail.PuffSeconds);
        }
        if (restart.FlightAge < restart.FlightTotal && i >= 0)
            return;
        restart.Flying = false;
        if (restart.FlightTaker && i >= 0)
            PuffAt(TakerPuffAt(store, i), TakerPuffSize * store.Scale[i], true);
        if (restart.FlightBall)
        {
            foreach (GeometryInstance3D mesh in pumpkin.Meshes)
                mesh.Visible = true;
            Uncarry(pumpkin);
            PlaceForRestart(pumpkin.Id);
            PuffAt(_flightTo, BallPuffSize, true);
        }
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

    // A walker that did not get there: it poofs along a trail too (the ball already lies on its spot).
    private void PoofTaker(MobStore store, SoccerRestartState restart, int i)
    {
        restart.Walking = false;
        if (store.Action[i] == MobAction.Stunned) return;
        restart.Flying = true;
        restart.FlightBall = false;
        restart.FlightTaker = true;
        restart.FlightAge = 0f;
        restart.FlightTotal = PoofTrail.Seconds(StartTakerFlight(store, restart, i));
        _trailLaid = 0;
    }

    // Where a taker's puffs are centred (scene): at its middle, TakerPuffHeight up.
    private static Vector3 TakerPuffAt(MobStore store, int i) =>
        new(store.Position[i].X, store.GroundHeight[i] + TakerPuffHeight * store.Scale[i], store.Position[i].Y);

    private void PuffTakerOut(MobStore store, int i) => PuffAt(TakerPuffAt(store, i), TakerPuffSize * store.Scale[i], false);

    // The taker: behind the spot, facing in, standing, its kick and swing dropped.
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
    }

    /// <summary>For tests: whether each of the ball's meshes is shown.</summary>
    public bool[] BallMeshesVisible(int id) => (_pumpkins.Find(p => p.Id == id)?.Meshes ?? []).Select(m => m.Visible).ToArray();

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
        if (CommandLine.Has("--goalie-hold"))
            DebugGoalieHold(store, pumpkin);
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

    /// <summary>
    /// `--goalie-hold`, for screenshots: the first goalie stands 3 m in front of the human and 1.4 m aside, turned towards the camera, and holds the first
    /// ball for good (its hold clock stays at zero), so a view of its arms holding a ball needs no match to be played.
    /// </summary>
    private void DebugGoalieHold(MobStore store, Pumpkin pumpkin)
    {
        SoccerMatch match = store.Soccer;
        int human = SoccerDribble.IndexOf(store, match.HumanId);
        int g = -1;
        for (int i = 0; i < store.Count && g < 0; i++)
            if (store.Goal[i] >= 0)
                g = i;
        if (human < 0 || g < 0 || pumpkin.Id != _pumpkins[0].Id)
            return;
        store.Heading[g] = store.Heading[human] + MathF.PI * 1.35f;
        store.TargetHeading[g] = store.Heading[g];
        store.Position[g] = store.Position[human] + MobBrain.Forward(store.Heading[human]) * 3f + MobBrain.Forward(store.Heading[human] + MathF.PI / 2f) * -1.4f;
        store.Velocity[g] = Vector2.Zero;
        if (pumpkin.Keeper == PumpkinKicks.NoHitter && Carry(pumpkin.Id))
        {
            pumpkin.Keeper = store.Id[g];
            match.Hold(store.Id[g], pumpkin.Id);
            store.Action[g] = MobAction.Guard;
        }
        match.KeeperHeld = 0f;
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

    /// <summary>
    /// The ball set down at <paramref name="at"/> (scene, its centre), at rest but simulated, nobody's: the ground built
    /// under it before the next physics step, and nothing left of its last touches, catch or flight (a body that touched
    /// it on the way to a restart, say). A restart's spot and a new match's centre spot.
    /// </summary>
    private void SetDown(Pumpkin pumpkin, Vector3 at)
    {
        UnlockRestartBall(pumpkin);
        pumpkin.Body.GlobalPosition = at;
        // Sent to the physics server now, not at the next transform flush: called from input (a kids' menu head clicked,
        // Mobs.NewMatch), the next flush came after the server's sync of a still moving ball, which wrote its old
        // place back over this one, and the ball stayed where it was.
        pumpkin.Body.ForceUpdateTransform();
        pumpkin.Body.Freeze = false;
        pumpkin.LastPosition = at;
        pumpkin.Tracked = false;
        pumpkin.PatchBuilt = false;
        BuildPatch(pumpkin);
        Settle(pumpkin);
        pumpkin.Still = RestSeconds;
    }

    // A ball's motion and play state from before forgotten: at rest, unspun, nobody's, its speed cap back to MaxSpeed.
    private static void Settle(Pumpkin pumpkin)
    {
        RigidBody3D body = pumpkin.Body;
        body.LinearVelocity = body.AngularVelocity = Vector3.Zero;
        body.Sleeping = false;
        pumpkin.Velocity = Vector3.Zero;
        pumpkin.SpeedCap = MaxSpeed;
        pumpkin.Landed = true;
        pumpkin.Lifted = false;
        pumpkin.SinceBounce = 0f;
        pumpkin.SinceFlight = KickCooldownSeconds;
        pumpkin.LastHitter = pumpkin.Toucher = pumpkin.Receiver = PumpkinKicks.NoHitter;
        pumpkin.Keeper = pumpkin.KeeperTried = PumpkinKicks.NoHitter;
        pumpkin.Touches = 0;
        pumpkin.Trapped = 0f;
        pumpkin.ToRepick = 0f;
        pumpkin.Out = default;
        pumpkin.EntryRestart = null;
    }

    /// <summary>The ball is pinned on the spot without collisions until its taker kicks or passes it.</summary>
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
        SetDown(pumpkin, destination);
        SoccerRestart.Delivered(store);
        if (store.Soccer.Restart.Kind == SoccerRestartKind.Centre)
        {
            // After a goal play starts the moment the ball is down: everyone ran to its spot meanwhile.
            store.Soccer.Restart = new();
            store.Soccer.BallDropped();
        }
        else LockRestartBall(pumpkin);
    }
}
