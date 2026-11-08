using System;
using System.Threading.Tasks;
using Godot;

namespace Meadow.Tests;

// Restarts and new matches leave nothing of the play before them: the ball on its spot (the centre spot for a new
// match), nobody's dribble, and a restart that always ends.
public partial class TestRunner
{
    [Test("Soccer reset: a new match from the kids' menu puts the ball on the centre spot, in open play and in the middle of a restart (its poof due, under way, or the ball on its spot)")]
    private async Task SoccerNewMatchBallOnCentre()
    {
        foreach (string when in new[] { "in play", "poof due", "poof under way", "on its spot" })
        {
            Node main = GD.Load<PackedScene>("res://scenes/main.tscn").Instantiate();
            AddChild(main);
            try
            {
                var mobs = main.GetNode<Mobs>("Mobs");
                var pumpkins = main.GetNode<Pumpkins>("Mobs/Pumpkins");
                var ghosts = main.GetNode<Ghosts>("Ghosts");
                var goals = main.GetNode<Goals>("Goals");
                for (int n = 0; n < 12 && (pumpkins.Count == 0 || mobs.Store?.Count == 0); n++) await NextFrame();
                main.ProcessMode = ProcessModeEnum.Disabled; // the test steps it, in the game's order (Frame)
                PlayingField f = goals.Field!;
                var body = pumpkins.GetNode<RigidBody3D>("Pumpkin0");
                MobStore store = mobs.Store!;
                const float dt = 1f / 60f;
                // A frame as the game runs it: the physics step first, then the balls' senses, the mobs and the ghost.
                void Frame()
                {
                    pumpkins._PhysicsProcess(dt);
                    pumpkins._Process(dt);
                    mobs._Process(dt);
                    ghosts._Process(dt);
                }
                float level = PitchSurface.Current!.Level + PumpkinKicks.Radius;
                if (when == "in play")
                {
                    store.Soccer.Phase = SoccerPhase.Play;
                    Vector2 away = f.At(0.3f, 0.25f);
                    body.GlobalPosition = WorldOrigin.ToScene(away.X, level, away.Y);
                }
                else
                {
                    // Out over the touchline: a kick-in.
                    Vector2 outAt = f.At(0.5f, 1.1f);
                    body.GlobalPosition = WorldOrigin.ToScene(outAt.X, level, outAt.Y);
                    for (int n = 0; n < 60 && !store.Soccer.Restart.Active; n++) pumpkins._PhysicsProcess(dt);
                    SoccerRestartState r = store.Soccer.Restart;
                    Check(r.Active, $"{when}: the ball over the line did not start a restart");
                    if (when == "poof due")
                        r.Waited = store.Soccer.Settings.RestartTeleportSeconds - 0.5f * dt; // the next physics step poofs it
                    else
                        for (int n = 0; n < 60 * 5 && !(when == "poof under way" ? r.Flying : r.Delivered); n++)
                            pumpkins._PhysicsProcess(dt);
                    Check(when == "poof due" || (when == "poof under way" ? r.Flying : r.Delivered), $"{when}: the restart never got there");
                }
                mobs.NewMatch(0); // what a team head in the kids' menu does
                for (int n = 0; n < 120; n++) Frame();
                store = mobs.Store!;
                Vector2 at = WorldOrigin.ToWorld(body.GlobalPosition);
                Check(at.DistanceTo(f.Centre) < 0.3f, $"{when}: after a new match the ball lies {at.DistanceTo(f.Centre):F1} m from the centre spot");
                Check(!body.Freeze && Array.TrueForAll(pumpkins.BallMeshesVisible(0), v => v), $"{when}: after a new match the ball is frozen or hidden (carried)");
                Check(!store.Soccer.Restart.Active && !store.Soccer.Restart.Flying && store.Soccer.Phase == SoccerPhase.KickOff,
                    $"{when}: after a new match the restart is {store.Soccer.Restart.Kind} (flying {store.Soccer.Restart.Flying}), the phase {store.Soccer.Phase}");
            }
            finally { RemoveChild(main); main.Free(); Input.MouseMode = Input.MouseModeEnum.Visible; }
        }
    }

    [Test("Soccer reset: every way a menu picks a team (a kids' menu head, the full menu's \"Play for\") restarts the match as the game runs, real physics and all, in play and in a restart's poof: score 0 : 0, a kick-off, the ball at rest and unspun on the centre spot")]
    private async Task SoccerMenuTeamPickResets()
    {
        foreach ((string how, bool poof) in new[] { ("kids' menu head", false), ("Play for", false), ("kids' menu head", true), ("Play for", true) })
        {
            Node main = GD.Load<PackedScene>("res://scenes/main.tscn").Instantiate();
            AddChild(main);
            try
            {
                var mobs = main.GetNode<Mobs>("Mobs");
                var pumpkins = main.GetNode<Pumpkins>("Mobs/Pumpkins");
                var goals = main.GetNode<Goals>("Goals");
                var menu = main.GetNode<SettingsMenu>("Hud/SettingsMenu");
                for (int n = 0; n < 12 && (pumpkins.Count == 0 || mobs.Store?.Count == 0); n++) await NextFrame();
                for (int n = 0; n < 30; n++) await NextFrame();
                PlayingField f = goals.Field!;
                var body = pumpkins.GetNode<RigidBody3D>("Pumpkin0");
                MobStore store = mobs.Store!;
                // The match in play, a goal scored, the ball rolling far from the centre.
                store.Soccer.Phase = SoccerPhase.Play;
                store.Soccer.Score[0] = 2;
                store.Soccer.Score[1] = 1;
                Vector2 away = f.At(0.25f, 0.3f);
                body.GlobalPosition = WorldOrigin.ToScene(away.X, PitchSurface.Current!.Level + PumpkinKicks.Radius + 0.5f, away.Y);
                body.LinearVelocity = new Vector3(1f, 0f, 0.5f);
                body.AngularVelocity = new Vector3(30f, 40f, -20f); // spinning hard: a new match stops that too
                for (int n = 0; n < 20; n++) await NextFrame();
                if (poof)
                {
                    // Out over the touchline: the menu is used while the kick-in's poof carries the ball to its spot.
                    Vector2 outAt = f.At(0.5f, 1.1f);
                    body.GlobalPosition = WorldOrigin.ToScene(outAt.X, PitchSurface.Current!.Level + PumpkinKicks.Radius, outAt.Y);
                    body.LinearVelocity = Vector3.Zero;
                    for (int n = 0; n < 60 * 6 && !store.Soccer.Restart.Flying; n++) await NextFrame();
                    Check(store.Soccer.Restart.Flying, $"{how}: the ball over the line never started a restart's poof");
                }

                int team = 1 - Math.Max(0, mobs.HumanTeam);
                menu.Open();
                await NextFrame();
                if (how == "Play for")
                {
                    var option = (OptionButton)menu.FindChild("HumanTeam", true, false);
                    option.Select(team);
                    option.EmitSignal(OptionButton.SignalName.ItemSelected, team);
                    await NextFrame();
                    menu.Close();
                }
                else
                    ((Button)menu.FindChild(team == 0 ? "TeamSkeletons" : "TeamZombies", true, false)).EmitSignal(BaseButton.SignalName.Pressed);
                for (int n = 0; n < 90; n++) await NextFrame();

                store = mobs.Store!;
                Vector2 at = WorldOrigin.ToWorld(body.GlobalPosition);
                Check(mobs.HumanTeam == team, $"{how}{(poof ? " in a poof" : "")}: the human plays for team {mobs.HumanTeam}, not the picked {team}");
                Check(store.Soccer.Score[0] == 0 && store.Soccer.Score[1] == 0, $"{how}{(poof ? " in a poof" : "")}: the score is {store.Soccer.Score[0]} : {store.Soccer.Score[1]}, not 0 : 0");
                Check(store.Soccer.Phase == SoccerPhase.KickOff, $"{how}{(poof ? " in a poof" : "")}: the phase is {store.Soccer.Phase}, not a kick-off");
                Check(at.DistanceTo(f.Centre) < 0.3f, $"{how}{(poof ? " in a poof" : "")}: the ball lies {at.DistanceTo(f.Centre):F1} m from the centre spot");
                Check(body.LinearVelocity.Length() < 0.3f, $"{how}{(poof ? " in a poof" : "")}: the ball moves at {body.LinearVelocity.Length():F1} m/s");
                Check(body.AngularVelocity.Length() < 0.5f, $"{how}{(poof ? " in a poof" : "")}: the ball spins at {body.AngularVelocity.Length():F1} rad/s");
            }
            finally { RemoveChild(main); main.Free(); Input.MouseMode = Input.MouseModeEnum.Visible; }
        }
    }

    // The user's repro: a head clicked in the kids' menu while the ball rolls. A real press comes from the engine's input
    // flush at the start of a frame, before the physics server syncs the bodies, not from a script's _Process: a
    // position written then and only sent to the server at the next transform flush was overwritten by the rolling
    // ball's sync, and the ball stayed where it was. Pressed through the GUI as a key does (the head focused, ui_accept).
    [Test("Soccer reset: a kids' menu head pressed through the GUI's input (as a click or a key) while the ball rolls puts the ball on the centre spot")]
    private async Task SoccerMenuHeadInputResetsRollingBall()
    {
        Node main = GD.Load<PackedScene>("res://scenes/main.tscn").Instantiate();
        AddChild(main);
        try
        {
            var mobs = main.GetNode<Mobs>("Mobs");
            var pumpkins = main.GetNode<Pumpkins>("Mobs/Pumpkins");
            var goals = main.GetNode<Goals>("Goals");
            var menu = main.GetNode<SettingsMenu>("Hud/SettingsMenu");
            for (int n = 0; n < 12 && (pumpkins.Count == 0 || mobs.Store?.Count == 0); n++) await NextFrame();
            for (int n = 0; n < 30; n++) await NextFrame();
            PlayingField f = goals.Field!;
            var body = pumpkins.GetNode<RigidBody3D>("Pumpkin0");
            mobs.Store!.Soccer.Phase = SoccerPhase.Play;
            Vector2 away = f.At(0.25f, 0.3f);
            body.GlobalPosition = WorldOrigin.ToScene(away.X, PitchSurface.Current!.Level + PumpkinKicks.Radius + 0.5f, away.Y);
            await NextFrame();

            int team = 1 - Math.Max(0, mobs.HumanTeam);
            menu.Open();
            await NextFrame();
            var head = (Button)menu.FindChild(team == 0 ? "TeamSkeletons" : "TeamZombies", true, false);
            head.GrabFocus();
            await NextFrame();
            body.LinearVelocity = new Vector3(4f, 2f, 3f); // rolling and bouncing: the server syncs it every step
            Input.ParseInputEvent(new InputEventAction { Action = "ui_accept", Pressed = true });
            await NextFrame();
            body.LinearVelocity = new Vector3(4f, 2f, 3f);
            Input.ParseInputEvent(new InputEventAction { Action = "ui_accept", Pressed = false }); // a button presses on release
            for (int n = 0; n < 60; n++) await NextFrame();

            Vector2 at = WorldOrigin.ToWorld(body.GlobalPosition);
            Check(!menu.Visible && mobs.HumanTeam == team, $"the head's press did not reach the menu (menu open {menu.Visible}, team {mobs.HumanTeam}, picked {team})");
            Check(mobs.Store!.Soccer.Phase == SoccerPhase.KickOff, $"the phase is {mobs.Store.Soccer.Phase}, not a kick-off");
            Check(at.DistanceTo(f.Centre) < 0.3f, $"the ball lies {at.DistanceTo(f.Centre):F1} m from the centre spot");
        }
        finally { RemoveChild(main); main.Free(); Input.MouseMode = Input.MouseModeEnum.Visible; }
    }

    // The user's repro (2026-11-08): a new match, the ball lightly tapped, and it spun and flew off far faster than any
    // kick. The mob bodies by the ball are a pool (Pumpkins.PlaceMobBodies): a body handed from one mob to another
    // jumped there in one physics step, and Godot gives a kinematic body the velocity of its jump, so a body touching the
    // ball as it jumped shot it off (in a bare scene, 3 m in a step: 74 m/s, spinning at 219 rad/s). Here one mob stands
    // against the ball, then leaves as another comes up against its other side: its body is the one the first had.
    [Test("Soccer ball: a mob body handed from a mob against the ball to one on its other side does not launch or spin it")]
    private async Task SoccerMobBodyHandOverIsGentle()
    {
        Node main = GD.Load<PackedScene>("res://scenes/main.tscn").Instantiate();
        AddChild(main);
        try
        {
            var mobs = main.GetNode<Mobs>("Mobs");
            var pumpkins = main.GetNode<Pumpkins>("Mobs/Pumpkins");
            for (int n = 0; n < 12 && (pumpkins.Count == 0 || mobs.Store?.Count == 0); n++) await NextFrame();
            for (int n = 0; n < 30; n++) await NextFrame();
            // The game runs on (a disabled scene would take the bodies out of the physics space); the test moves the
            // mobs before each frame.
            var body = pumpkins.GetNode<RigidBody3D>("Pumpkin0");
            MobStore store = mobs.Store!;
            Vector2 ball = new(body.GlobalPosition.X, body.GlobalPosition.Z);
            float y = body.GlobalPosition.Y;
            int a = -1, b = -1;
            for (int i = 0; i < store.Count && b < 0; i++)
                if (store.Goal[i] < 0 && store.Id[i] != store.Soccer.HumanId)
                    if (a < 0) a = i; else b = i;
            // Touching: the bodies' capsules are the mobs' (MobBody.Of), the same kind for both.
            float touch = MobBody.Of(store, a, MobKindSettings.Defaults()[(int)store.Kind[a]], store.Position[a]).Radius + PumpkinKicks.Radius - 0.01f;
            float fastest = 0f, spin = 0f;
            for (int n = 0; n < 40; n++)
            {
                // Everyone else far off: only these two have bodies. They stand still (stunned: no kick, no dribble).
                for (int i = 0; i < store.Count; i++)
                    if (store.Position[i].DistanceTo(ball) < 12f)
                        store.Position[i] = ball + new Vector2(30f + i, 30f);
                store.Position[a] = n < 20 ? ball + new Vector2(touch, 0f) : ball + new Vector2(40f, -30f);
                store.Position[b] = n < 20 ? ball + new Vector2(-40f, -30f) : ball - new Vector2(touch, 0f);
                foreach (int i in new[] { a, b })
                {
                    store.GroundHeight[i] = y - PumpkinKicks.Radius; // the pitch is flat
                    store.Action[i] = MobAction.Stunned;
                    store.Left[i] = 100f;
                }
                await NextFrame();
                if (n < 20)
                {
                    // Still: the ball at rest against a.
                    body.GlobalPosition = new Vector3(ball.X, y, ball.Y);
                    body.LinearVelocity = body.AngularVelocity = Vector3.Zero;
                    continue;
                }
                fastest = MathF.Max(fastest, body.LinearVelocity.Length());
                spin = MathF.Max(spin, body.AngularVelocity.Length());
            }
            Check(fastest < 3f && spin < 5f, $"the hand-over shot the ball off at {fastest:F1} m/s, spinning at {spin:F1} rad/s");
        }
        finally { RemoveChild(main); main.Free(); Input.MouseMode = Input.MouseModeEnum.Visible; }
    }

    [Test("Soccer reset: out of play nobody dribbles, a restart forgets the last dribble, and a new match's restart state is fresh")]
    private static void SoccerRestartForgetsDribble()
    {
        MobStore store = SoccerTeamsStore();
        store.Soccer.Phase = SoccerPhase.Play;
        int i = FieldPlayer(store, 1);
        store.Soccer.Chaser[1] = store.Id[i];
        store.Action[i] = MobAction.Chase;
        Vector2 forward = MobBrain.Forward(store.Heading[i]);
        var ball = new KickablePumpkin(7, store.Position[i] + forward * 1.2f, PumpkinState.Resting, LastHitter: 999);
        SoccerDribble.Update(store, true, ball, SoccerField, SoccerOffset);
        Check(store.Soccer.Dribbler == store.Id[i] && store.Soccer.DribbleBall == 7, "the setup's player did not take the ball");

        // The ball goes out: the restart starts from a free ball.
        SoccerRestartState kickIn = SoccerRestart.Plan(SoccerField, SoccerField.Centre, SoccerField.At(0.5f, 1.1f), 1, 7);
        SoccerRestart.Start(store, kickIn, SoccerOffset);
        Check(store.Soccer.Dribbler == PumpkinKicks.NoHitter && store.Soccer.DribbleBall == int.MinValue && store.Soccer.DribbleHitter == PumpkinKicks.NoHitter,
            "a restart left the last dribble's dribbler, ball or hitter behind");

        // A dribbler there during a restart anyhow is dropped by the team brain's next step: with no loss check while the
        // restart lasts, its spring would hold the ball for good.
        store.Soccer.Dribbler = store.Id[i];
        store.Soccer.DribbleBall = 7;
        store.Action[i] = MobAction.Dribble;
        SoccerTeams.Step(store, MobKindSettings.Defaults(), SoccerSenses(ball), 1f / 60f);
        Check(store.Soccer.Dribbler == PumpkinKicks.NoHitter, "a dribble lasted through a team brain step of a restart");

        // A new match: nothing of the last restart's poof, walk or taker is left; every field as a new state has it.
        kickIn.Flying = kickIn.Walking = kickIn.Delivered = kickIn.FlightBall = kickIn.FlightTaker = true;
        kickIn.Waited = kickIn.WalkWaited = kickIn.FlightAge = kickIn.FlightTotal = 1f;
        kickIn.Taker = 5;
        store.Soccer.Reset();
        var blank = new SoccerRestartState();
        foreach (System.Reflection.FieldInfo field in typeof(SoccerRestartState).GetFields())
            Check(Equals(field.GetValue(store.Soccer.Restart), field.GetValue(blank)),
                $"a new match kept the last restart's {field.Name} ({field.GetValue(store.Soccer.Restart)}, a new restart has {field.GetValue(blank)})");
        Check(store.Soccer.Dribbler == PumpkinKicks.NoHitter && store.Soccer.DribbleBall == int.MinValue && store.Soccer.SeenTouches == 0,
            "a new match kept the last dribble");
    }

    [Test("Soccer reset: a ball set down on its restart spot counts as knocked off it beyond the slack, not for the human taker, not in flight")]
    private static void SoccerRestartKnocked()
    {
        var match = new SoccerMatch();
        match.Restart = SoccerRestart.Plan(SoccerField, SoccerField.Centre, SoccerField.At(0.5f, 1.1f), 0, 7);
        match.Restart.Taker = 3;
        Vector2 spot = match.Restart.Spot, off = spot + match.Restart.Inward * (SoccerRestart.SpotSlack + 0.1f);
        Check(!SoccerRestart.Knocked(match, off), "a ball not yet set down on its spot counted as knocked off it");
        match.Restart.Delivered = true;
        Check(!SoccerRestart.Knocked(match, spot + Vector2.One * 0.2f), "a ball within the slack of its spot counted as knocked off it");
        Check(SoccerRestart.Knocked(match, off), "a ball beyond the slack of its spot did not count as knocked off it");
        match.Restart.Flying = true;
        Check(!SoccerRestart.Knocked(match, off), "a ball counted as knocked off its spot while the taker's poof flies");
        match.Restart.Flying = false;
        match.HumanId = 3;
        Check(!SoccerRestart.Knocked(match, off), "the human taker's ball was taken back to its spot: it may kick it in from where it lies");
        Check(SoccerRestart.TakerRing < SoccerRestart.WaitingBehind - 0.3f,
            "the taker's ring round the spot reaches its waiting place behind it: it could never get there round the ball");
    }

    // A kick-in on the real ball and players with the physics engine (SoccerPhysicsScene): the ball goes out over the
    // touchline at the halfway line, and the taker (a skeleton, `inside` m straight in from the spot) runs behind it.
    private async Task<(PhysicsScene Scene, int Taker)> KickInScene(float inside)
    {
        PhysicsScene s = await SoccerPhysicsScene();
        MobStore store = s.Store;
        store.Soccer.Settings.RestartWalkSeconds = 1000f; // it walks, however far
        int i = -1;
        for (int j = 0; j < store.Count && i < 0; j++)
            if (store.Role[j] >= 0 && store.Goal[j] < 0 && SoccerTeams.TeamOf(store.Kind[j]) == 0 && store.Id[j] != store.Soccer.HumanId)
                i = j;
        Vector2 line = s.Field.At(0.5f, 1f);
        s.Place(i, line - s.Field.Across * inside, s.Field.Across);
        await s.Send(PhysicsScene.Above(line + s.Field.Across * 1.2f), Vector3.Zero);
        return (s, i);
    }

    [Test("Soccer reset: a taker running behind the spot after the ball was set down there goes round it, not through it, and kicks the ball in")]
    private async Task SoccerTakerWalksRoundBall()
    {
        // 25 m in: it is still on its way when the ball appears on the spot, which lies on its straight way.
        (PhysicsScene s, int i) = await KickInScene(25f);
        try
        {
            MobStore store = s.Store;
            float knocked = 0f;
            bool walkedAfterDelivery = false, ended = false;
            await s.Run(60 * 15, n =>
            {
                SoccerRestartState r = store.Soccer.Restart;
                if (r.Active && r.Delivered)
                {
                    knocked = MathF.Max(knocked, s.Ball.DistanceTo(r.Spot));
                    walkedAfterDelivery |= r.Walking;
                }
                ended = n > 60 && !r.Active;
                return ended;
            });
            Check(walkedAfterDelivery, "the taker was not on its way when the ball was set down: the test does not test the walk past the ball");
            Check(knocked <= SoccerRestart.SpotSlack, $"the walking taker knocked the ball {knocked:F1} m off its spot");
            Check(ended && store.Soccer.Phase == SoccerPhase.Play, $"the kick-in never ended (phase {store.Soccer.Phase})");
        }
        finally { FreePhysicsScene(s); }
    }

    [Test("Soccer reset: a ball knocked off its restart spot rolls on, is put back after the delay, and the taker kicks it in")]
    private async Task SoccerKnockedBallPutBack()
    {
        (PhysicsScene s, int i) = await KickInScene(4f);
        try
        {
            MobStore store = s.Store;
            await s.Run(60 * 6, n => store.Soccer.Restart.Delivered && SoccerRestart.Ready(store, s.Offset));
            SoccerRestartState r = store.Soccer.Restart;
            Check(r.Delivered && SoccerRestart.Ready(store, s.Offset), "the ball was never set down with its taker behind it");
            // A body knocks it off the spot, into the field and out of the taker's reach.
            Vector2 knockedTo = r.Spot + r.Inward * 4f;
            s.Body.GlobalPosition = PhysicsScene.Above(knockedTo);
            s.Body.LinearVelocity = new Vector3(r.Inward.X, 0f, r.Inward.Y) * 2f;
            bool rearmed = false, back = false, ended = false;
            await s.Run(60 * 12, n =>
            {
                rearmed |= r.Active && !r.Delivered;
                back |= rearmed && r.Delivered && s.Ball.DistanceTo(r.Spot) < 0.1f;
                ended = !store.Soccer.Restart.Active;
                return ended;
            });
            Check(rearmed, "the ball knocked off its spot still counted as set down there");
            Check(back, "the knocked ball was never put back on its spot");
            Check(ended && store.Soccer.Phase == SoccerPhase.Play, "after the knock the kick-in never ended: the taker waited behind the empty spot");
        }
        finally { FreePhysicsScene(s); }
    }

    [Test("Soccer reset: a ball that clips through the ground stops under it and comes back for a restart (a goalie's within the field, a kick-in beyond the touchline), set down on its spot and kicked in")]
    private async Task SoccerFallenBallRestarts()
    {
        foreach (bool inside in new[] { true, false })
        {
            PhysicsScene s = await SoccerPhysicsScene();
            try
            {
                MobStore store = s.Store;
                store.Soccer.Settings.RestartWalkSeconds = 1000f; // it walks, however far
                Vector2 at = inside ? s.Field.At(0.3f, 0.6f) : s.Field.At(0.5f, 1.05f);
                string where = inside ? "in the field" : "beyond the touchline";
                await s.Send(PhysicsScene.Above(at, -3f), Vector3.Down * 5f);
                SoccerRestartState r = store.Soccer.Restart;
                Check(r.Active && r.Kind == (inside ? SoccerRestartKind.GoalKick : SoccerRestartKind.KickIn),
                    $"{where}: the fallen ball started {(r.Active ? r.Kind.ToString() : "no restart")}");
                Check(!inside || r.Team == 1, $"{where}: a goal kick for team {r.Team}, not the nearer goal's");
                float lowest = float.PositiveInfinity;
                bool delivered = false;
                await s.Run(60 * 15, n =>
                {
                    if (!r.Delivered && !r.Flying)
                        lowest = MathF.Min(lowest, s.Body.GlobalPosition.Y);
                    delivered |= r.Delivered && s.Ball.DistanceTo(r.Spot) < 0.1f && s.Body.GlobalPosition.Y > PhysicsScene.Level;
                    return delivered && !store.Soccer.Restart.Active;
                });
                Check(lowest > PhysicsScene.Level - 4f, $"{where}: the fallen ball kept falling to {lowest - PhysicsScene.Level:F1} m while it waited");
                Check(delivered, $"{where}: the fallen ball was never set down on its spot");
                Check(!store.Soccer.Restart.Active && store.Soccer.Phase == SoccerPhase.Play, $"{where}: the restart never ended (phase {store.Soccer.Phase})");
            }
            finally { FreePhysicsScene(s); }
        }
    }
}
