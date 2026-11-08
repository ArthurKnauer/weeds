using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace Meadow.Tests;

public partial class TestRunner
{
    [Test("Soccer rules: the pitch and apron are level, blend smoothly, and leave distant meadow unchanged")]
    private static void SoccerLevelPitch()
    {
        try
        {
            PitchSurface.Configure(SoccerField);
            float level = PitchSurface.Height(SoccerField.Centre.X, SoccerField.Centre.Y);
            foreach (float u in new[] { 0f, 0.2f, 0.5f, 0.8f, 1f })
            foreach (float v in new[] { 0f, 0.5f, 1f })
            {
                Vector2 p = SoccerField.At(u, v);
                Check(MathF.Abs(PitchSurface.Height(p.X, p.Y) - level) < 1e-4f, "pitch not level");
                Check(MathF.Abs(WorldData.TerrainHeight(p.X, p.Y, 3) - level) < 1e-4f, "baked grid does not match the pitch");
            }
            Vector2 far = SoccerField.At(0.5f, 1f) + SoccerField.Across * 20f;
            Check(MathF.Abs(PitchSurface.Height(far.X, far.Y) - WorldNoise.Height(far.X, far.Y)) < 1e-4f, "distant meadow changed");
        }
        finally { PitchSurface.Reset(); }
    }

    [Test("Soccer rules: kick-ins belong to the opponent of the last toucher; corners and goal kicks use the defending team")]
    private static void SoccerRestartAwards()
    {
        PlayingField f = SoccerField;
        var kick = SoccerRestart.Plan(f, f.Centre, f.At(0.6f, 1.2f), 0, 7);
        Check(kick.Kind == SoccerRestartKind.KickIn && kick.Team == 1 && !f.Contains(kick.Waiting), "bad kick-in award or waiting position");
        Check(f.Contains(kick.Spot, -1e-3f) && kick.Waiting.DistanceTo(kick.Spot) < 1.9f, "ball is not in front of the outside taker");
        var corner = SoccerRestart.Plan(f, f.Centre, f.At(1.2f, 0.8f), 0, 7);
        Check(corner.Kind == SoccerRestartKind.Corner && corner.Team == 1 && !f.Contains(corner.Waiting), "defender's last touch not a corner");
        var goalKick = SoccerRestart.Plan(f, f.Centre, f.At(1.2f, 0.8f), 1, 7);
        Check(goalKick.Kind == SoccerRestartKind.GoalKick && goalKick.Team == 0 && f.Contains(goalKick.Spot), "attacker's last touch not a goal kick");
        var reverse = SoccerRestart.Plan(f, f.Centre, f.At(-0.2f, 0.2f), 1, 7);
        Check(reverse.Kind == SoccerRestartKind.Corner && reverse.Team == 0, "opposite goal's corner wrong");
    }

    [Test("Soccer rules: a ball that fell through the ground restarts from the goalie of the team that didn't touch it last within the field (the nearer goal's if nobody did), as if it rolled out over the line outside it")]
    private static void SoccerFallenRestart()
    {
        PlayingField f = SoccerField;
        Vector2 inside = f.At(0.3f, 0.6f);
        var byZero = SoccerRestart.Fallen(f, inside, 0, 7);
        Check(byZero.Kind == SoccerRestartKind.GoalKick && byZero.Team == 1 && byZero.Ball == 7 && byZero.Spot.DistanceTo(MobGoalie.At(f, 1, 5.5f, 0f)) < 1e-3f,
            $"fallen in the field after team 0's touch: {byZero.Kind} for team {byZero.Team}");
        var byOne = SoccerRestart.Fallen(f, inside, 1, 7);
        Check(byOne.Kind == SoccerRestartKind.GoalKick && byOne.Team == 0, $"fallen in the field after team 1's touch: {byOne.Kind} for team {byOne.Team}");
        Check(SoccerRestart.Fallen(f, f.At(0.8f, 0.5f), -1, 7).Team == 0 && SoccerRestart.Fallen(f, f.At(0.2f, 0.5f), -1, 7).Team == 1,
            "a ball nobody touched did not go to the nearer goal's goalie");
        var kickIn = SoccerRestart.Fallen(f, f.At(0.5f, 1.05f), 0, 7);
        Check(kickIn.Kind == SoccerRestartKind.KickIn && kickIn.Team == 1 && kickIn.Spot.DistanceTo(f.At(0.5f, 1f)) < 0.1f,
            $"fallen beyond the touchline: {kickIn.Kind} for team {kickIn.Team} at {kickIn.Spot.DistanceTo(f.At(0.5f, 1f)):F2} m from the line");
        Check(SoccerRestart.Fallen(f, f.At(1.05f, 0.3f), 1, 7).Kind == SoccerRestartKind.GoalKick
            && SoccerRestart.Fallen(f, f.At(1.05f, 0.3f), 0, 7).Kind == SoccerRestartKind.Corner, "fallen beyond the end line: not a goal kick or corner by the last touch");
    }

    [Test("Soccer rules: the test map holds only the human's skeleton, and it takes every restart, the empty team's too")]
    private static void SoccerSoloMap()
    {
        var settings = new MobSpawnSettings { Field = SoccerField, Solo = true };
        MobStore store = MobSpawning.Refill(null, settings, Vector2.Zero, 3, SoccerOffset);
        Check(store.Count == 1 && store.Kind[0] == MobKind.Skeleton && store.Role[0] == (int)SoccerRole.LeftCentreMid && store.Goal[0] < 0,
            $"the test map holds {store.Count} mobs, the first a {store.Kind[0]} in role {store.Role[0]}");
        Check(SoccerHuman.Select(store, 0) == 0, "the skeleton is not the human's figure");
        // The zombies' kick-in and goal kick: nobody of theirs, so the skeleton takes them for its team.
        var kickIn = SoccerRestart.Plan(SoccerField, SoccerField.Centre, SoccerField.At(0.5f, 1.1f), 0, 7);
        SoccerRestart.Start(store, kickIn, SoccerOffset);
        Check(kickIn.Taker == store.Id[0] && kickIn.Team == 0, $"kick-in taker {kickIn.Taker}, team {kickIn.Team}");
        var goalKick = SoccerRestart.Plan(SoccerField, SoccerField.Centre, SoccerField.At(-0.2f, 0.2f), 0, 7);
        Check(goalKick.Kind == SoccerRestartKind.GoalKick && goalKick.Team == 1, "not the zombies' goal kick");
        SoccerRestart.Start(store, goalKick, SoccerOffset);
        Check(goalKick.Taker == store.Id[0] && goalKick.Team == 0, $"goal kick taker {goalKick.Taker}, team {goalKick.Team}");
    }

    [Test("Soccer rules: at a kick-in or corner every field player gets to its spot, also the chasers that followed the ball out (round the ring the ball's spot keeps clear, not stuck on its edge)")]
    private static void SoccerRestartPlayersReachSpots()
    {
        MobKindSettings[] kinds = MobKindSettings.Defaults();
        foreach (Vector2 outAt in new[] { SoccerField.At(0.3f, 1.1f), SoccerField.At(1.1f, 0.8f) })
        {
            MobStore store = SoccerTeamsStore();
            store.Soccer.Phase = SoccerPhase.Play;
            // The ball lies out there long enough for the chasers to follow it over the line.
            SoccerRun(store, kinds, SoccerSenses(new KickablePumpkin(1, outAt - SoccerOffset, PumpkinState.Resting)), 12f);
            var r = SoccerRestart.Plan(SoccerField, SoccerField.Centre, outAt, 0, 1);
            SoccerRestart.Start(store, r, SoccerOffset);
            SoccerRun(store, kinds, SoccerSenses(new KickablePumpkin(1, outAt - SoccerOffset, PumpkinState.Resting)), 15f);
            float slack = store.Soccer.Settings.StartMeters + 0.5f;
            for (int i = 0; i < store.Count; i++)
            {
                if (store.Role[i] < 0 || SoccerRestart.IsTaker(store, i))
                    continue;
                Vector2 at = store.Position[i] + SoccerOffset;
                Check(at.DistanceTo(store.Spot[i]) < slack, $"{r.Kind}: {store.Kind[i]} {(SoccerRole)(store.Role[i] % SoccerFormation.Roles)} stands {at.DistanceTo(store.Spot[i]):F1} m off its spot, {at.DistanceTo(r.Spot):F1} m from the ball's ({(SoccerField.Contains(at) ? "inside" : "outside")})");
            }
        }
    }

    [Test("Soccer rules: restart taker moves outside and only that player may kick once the ball is placed")]
    private static void SoccerRestartRestriction()
    {
        MobStore store = SoccerTeamsStore();
        var r = SoccerRestart.Plan(SoccerField, SoccerField.Centre, SoccerField.At(0.5f, 1.1f), 0, 7);
        SoccerRestart.Start(store, r, SoccerOffset);
        Check(r.Taker >= 0 && !SoccerRestart.MayPlay(store.Soccer, r.Taker), "kick allowed before delivery");
        int i = SoccerDribble.IndexOf(store, r.Taker);
        var events = new List<MobEvent>();
        for (int n = 0; n < 600 && !SoccerRestart.Ready(store, SoccerOffset); n++)
        {
            SoccerRestart.DriveTaker(store, i, SoccerSenses(default), 1f / 60f, events);
            store.Position[i] += store.Desired[i];
        }
        Check(SoccerRestart.Ready(store, SoccerOffset) && !SoccerField.Contains(store.Position[i] + SoccerOffset), "taker never positioned outside");
        SoccerRestart.Delivered(store);
        Check(SoccerRestart.MayPlay(store.Soccer, r.Taker) && !SoccerRestart.MayPlay(store.Soccer, -99), "restart authorization wrong");
        SoccerRestart.Played(store);
        Check(store.Soccer.Phase == SoccerPhase.Play && SoccerRestart.MayPlay(store.Soccer, -99), "restart never ended");
    }

    [Test("Soccer rules: human replaces one midfielder without changing the teams, charges until release and shares slide cooldown")]
    private static void SoccerHumanSlotAndKick()
    {
        MobStore store = SoccerTeamsStore();
        int count = store.Count;
        int i = SoccerHuman.Select(store, 1);
        Check(i >= 0 && store.Count == count && store.Role[i] == (int)SoccerRole.LeftCentreMid && store.Kind[i] == MobKind.Zombie, "human not a normal team slot");
        var ball = new KickablePumpkin(7, store.Position[i] + Vector2.Down, PumpkinState.Resting);
        var senses = SoccerSenses(ball);
        var events = new List<MobEvent>();
        store.Soccer.Phase = SoccerPhase.Play;
        store.Soccer.HumanInput = new(Vector2.Zero, 0f, 40f, true, false);
        for (int n = 0; n < 90; n++) SoccerHuman.Step(store, i, senses, 1f / 60f, events);
        Check(events.Count == 0 && store.Charge[i] >= store.Soccer.Settings.ChargeSeconds - 1e-3f, "holding the kick fired early");
        store.Soccer.HumanInput = store.Soccer.HumanInput with { KickHeld = false };
        for (int n = 0; n < 60; n++) SoccerHuman.Step(store, i, senses, 1f / 60f, events);
        Check(events.Count == 1 && events[0].What == MobEventKind.Kicked && events[0].LoftDegrees == 40f, "release did not produce one camera-aimed kick");
        store.SwingLeft[i] = 0f;
        store.Soccer.HumanInput = new(Vector2.Down, 0f, 3f, false, true);
        SoccerHuman.Step(store, i, senses, 1f / 60f, events);
        Check(store.Action[i] == MobAction.Slide && store.SlideCooldown[i] > 0f, "human cannot slide");
        int next = SoccerHuman.Select(store, 0);
        Check(next != i && store.Count == count && store.Kind[next] == MobKind.Skeleton, "menu team switch changed team sizes");
        Check(store.Action[i] == MobAction.Slide, "team switching interrupted slide recovery");
    }

    [Test("Soccer rules: the human cannot kick before kick-off or cross into the opponents half before play")]
    private static void SoccerHumanKickOffRules()
    {
        MobStore store = SoccerTeamsStore();
        int i = SoccerHuman.Select(store, 1);
        var ball = new KickablePumpkin(7, store.Position[i] + Vector2.Down, PumpkinState.Resting);
        store.Soccer.HumanInput = new(Vector2.Down, 0f, 3f, true, false);
        var events = new List<MobEvent>();
        SoccerHuman.Step(store, i, SoccerSenses(ball), 0.1f, events);
        Check(store.KickKind[i] == SoccerKickKind.None, "human charged a kick before kick-off");
        Vector2 own = SoccerFormation.ToTeam(SoccerField, SoccerTeams.Attacks(1), store.Position[i] + store.Desired[i] + SoccerOffset);
        Check(own.X <= 0.5f, "human entered opponents half before kick-off");
    }

    [Test("Soccer rules: an already open menu follows the assigned team and its selector changes the human slot")]
    private async Task SoccerMenuTeam()
    {
        Node main = GD.Load<PackedScene>("res://scenes/main.tscn").Instantiate();
        AddChild(main);
        try
        {
            var menu = main.GetNode<SettingsMenu>("Hud/SettingsMenu");
            var mobs = main.GetNode<Mobs>("Mobs");
            menu.Open(); // before the first field fill
            for (int n = 0; n < 12 && mobs.Store?.Count == 0; n++) await NextFrame();
            mobs.SelectHumanTeam(1);
            await NextFrame();
            var selector = (OptionButton)menu.FindChild("HumanTeam", true, false);
            Check(selector.Selected == 1, "already open menu did not follow the assigned zombie team");
            selector.EmitSignal(OptionButton.SignalName.ItemSelected, 0L);
            Check(mobs.HumanTeam == 0 && main.GetNode<PlayerController>("Player").SoccerActive, "team selector did not bind the human to skeletons");
        }
        finally { RemoveChild(main); main.Free(); Input.MouseMode = Input.MouseModeEnum.Visible; }
    }

    [Test("Kids' menu: Esc opens it, the cogwheel the full menu, Esc goes back and then resumes; pressing a team's head starts a new match and closes the menu (score 0 : 0, kick-off, human on that team)")]
    private async Task KidMenuFlow()
    {
        Node main = GD.Load<PackedScene>("res://scenes/main.tscn").Instantiate();
        AddChild(main);
        try
        {
            var menu = main.GetNode<SettingsMenu>("Hud/SettingsMenu");
            var mobs = main.GetNode<Mobs>("Mobs");
            var player = main.GetNode<PlayerController>("Player");
            for (int n = 0; n < 12 && mobs.Store?.Count == 0; n++) await NextFrame();
            KidMenu kid = menu.GetChildren().OfType<KidMenu>().First();
            var full = menu.GetChildren().OfType<PanelContainer>().First();
            menu.Open();
            await NextFrame();
            Check(menu.Visible && kid.Visible && !full.Visible, "Open must show the kids' menu only");
            ((Button)menu.FindChild("Cogwheel", true, false)).EmitSignal(BaseButton.SignalName.Pressed);
            Check(!kid.Visible && full.Visible, "the cogwheel must open the full menu");
            SettingsMenu.Trigger(InputActions.PauseMenu);
            await NextFrame(); await NextFrame();
            Check(menu.Visible && kid.Visible && !full.Visible, "Esc in the full menu must go back to the kids' menu");

            // A match under way, then a pick: scores gone, a kick-off, the human on the picked team.
            MobStore store = mobs.Store!;
            store.Soccer.Score[0] = 2;
            store.Soccer.Score[1] = 1;
            store.Soccer.Phase = SoccerPhase.Play;
            int other = 1 - Math.Max(0, mobs.HumanTeam);
            ((Button)menu.FindChild(other == 0 ? "TeamSkeletons" : "TeamZombies", true, false)).EmitSignal(BaseButton.SignalName.Pressed);
            bool beganKickOff = mobs.Store!.Soccer.Phase == SoccerPhase.KickOff;
            for (int n = 0; n < 4; n++) await NextFrame();
            store = mobs.Store!;
            Check(store.Soccer.Score[0] == 0 && store.Soccer.Score[1] == 0, "a team pick must reset the score to 0 : 0");
            Check(beganKickOff, "a team pick must start a kick-off before normal collisions can start play");
            Check(store.Soccer.KickingTeam == other, "a team pick must start with the picked team's kick-off");
            int i = SoccerDribble.IndexOf(store, store.Soccer.HumanId);
            Check(mobs.HumanTeam == other && i >= 0 && SoccerTeams.TeamOf(store.Kind[i]) == other, "the human must play for the picked team");
            Check(!menu.Visible && player.InputEnabled, "pressing a team's head must close the menu and give back the controls");

            // Esc in the kids' menu still resumes.
            menu.Open();
            await NextFrame();
            Check(menu.Visible && kid.Visible, "Open must show the kids' menu again");
            SettingsMenu.Trigger(InputActions.PauseMenu);
            await NextFrame(); await NextFrame();
            Check(!menu.Visible && player.InputEnabled, "Esc in the kids' menu must resume");
        }
        finally { RemoveChild(main); main.Free(); Input.MouseMode = Input.MouseModeEnum.Visible; }
    }

    [Test("Soccer rules: after 2 s out the ball and its taker vanish and appear on the spot with puffs, the NPC kicks in, and the ghost returns the scored ball")]
    private async Task SoccerGhostRestarts()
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
            main.ProcessMode = ProcessModeEnum.Disabled;
            PlayingField f = goals.Field!;
            var body = pumpkins.GetNode<RigidBody3D>("Pumpkin0");
            MobStore store = mobs.Store!;
            var death = mobs.GetNode<DeathWalker>("DeathWalker");
            death._Process(1f / 60f);
            Vector3 deathBefore = death.GlobalPosition;
            GameTime.Frozen = true;
            death._Process(1e-30);
            Check(death.GlobalPosition == deathBefore && death.GlobalTransform.Basis.IsFinite(), "Death moved or corrupted its pose during time stop");
            GameTime.Frozen = false;
            GameTime.Frozen = true;
            Transform3D ballBefore = body.GlobalTransform;
            for (int n = 0; n < 5; n++) await NextFrame();
            Check(body.GlobalTransform == ballBefore && body.LinearVelocity.IsFinite() && body.AngularVelocity.IsFinite(), "frozen ball physics corrupted its transform");
            GameTime.Frozen = false;
            // Actual physics observation starts a kick-in. Preserve the body and its id throughout retrieval.
            store.Soccer.Phase = SoccerPhase.Play;
            Vector2 outAt = f.At(0.5f, 1.1f);
            Vector3 scene = WorldOrigin.ToScene(outAt.X, PitchSurface.Current!.Level + PumpkinKicks.Radius, outAt.Y);
            body.GlobalPosition = scene;
            for (int n = 0; n < 3; n++) pumpkins._PhysicsProcess(1f / 60f);
            Check(!store.Soccer.Restart.Active, "a ball just over the line went out at once");
            for (int n = 0; n < 30; n++) pumpkins._PhysicsProcess(1f / 60f);
            Check(store.Soccer.Restart.Active, "out ball did not create a restart");
            int id = store.Soccer.Restart.Ball;
            SoccerRestartState r = store.Soccer.Restart;
            store.Soccer.Settings.RestartWalkSeconds = 0f; // this part checks the poof; the walk comes after the NPC's kick
            var poofs = new List<bool>();
            void OnPoof(Vector3 at, bool appearing) => poofs.Add(appearing);
            pumpkins.Poofed += OnPoof;
            float waited = 0f, flew = 0f;
            bool hiddenInFlight = true;
            for (int n = 0; n < 60 * 5 && !r.Delivered; n++)
            {
                pumpkins._PhysicsProcess(1f / 60f);
                ghosts._Process(1f / 60f);
                waited += 1f / 60f;
                if (r.Flying)
                {
                    flew += 1f / 60f;
                    int t = SoccerDribble.IndexOf(store, r.Taker);
                    hiddenInFlight &= !SoccerRestart.MayPlay(store.Soccer, r.Taker) && t >= 0 && SoccerRestart.Hidden(store, t)
                        && !Array.Exists(pumpkins.BallMeshesVisible(id), v => v);
                }
            }
            pumpkins.Poofed -= OnPoof;
            Check(flew > 0f && hiddenInFlight && flew <= PoofTrail.MaxSeconds + 0.1f, $"the poof flew {flew:F2} s; ball and taker hidden and the kick barred throughout: {hiddenInFlight}");
            float delay = store.Soccer.Settings.RestartTeleportSeconds;
            Check(r.Delivered && !r.Flying && waited >= delay - 0.6f && waited <= delay + PoofTrail.MaxSeconds + 0.1f, $"the ball appeared on its spot after {waited:F2} s, not about {delay} s");
            Check(ghosts.Phase == GhostPhase.Patrol, $"the ghost went for an out ball: {ghosts.Phase}");
            Vector3 destination = pumpkins.RestartDestination(id)!.Value;
            Check(body.GlobalPosition.DistanceTo(destination) < 0.01f && pumpkins.BallPosition(id) != null
                && body.Freeze && body.CollisionMask == 0,
                "delivered ball lost identity/position or is not protected from collisions");
            int placed = SoccerDribble.IndexOf(store, r.Taker);
            Check(placed >= 0 && SoccerRestart.Ready(store, (Vector2)WorldOrigin.Offset), "the taker was not put behind the spot");
            Check(poofs.Count == 4 && poofs.FindAll(a => a).Count == 2, $"puffs: {poofs.Count} ({poofs.FindAll(a => a).Count} appearing), expected 2 vanishing and 2 appearing");
            Check(ghosts.GhostNode!.FindChildren("*", nameof(GhostVoice), true, false).Count == 0, "ghost still sings");
            for (int n = 0; n < 600 && store.Soccer.Restart.Active; n++)
            {
                pumpkins._Process(1f / 60f);
                mobs._Process(1f / 60f);
            }
            Check(!store.Soccer.Restart.Active, "NPC never kicked the delivered restart back into play");
            // Again, with the walk: a taker that can walk behind the spot does, and only the ball poofs.
            store.Soccer.Settings.RestartWalkSeconds = 1000f;
            body.Freeze = false;
            body.GlobalPosition = scene;
            body.LinearVelocity = Vector3.Zero;
            for (int n = 0; n < 60 * 4 && !store.Soccer.Restart.Active; n++) pumpkins._PhysicsProcess(1f / 60f);
            Check(store.Soccer.Restart.Active, "the second out ball did not create a restart");
            r = store.Soccer.Restart;
            int walker = SoccerDribble.IndexOf(store, r.Taker);
            poofs.Clear();
            pumpkins.Poofed += OnPoof;
            for (int n = 0; n < 60 * 4 && !r.Delivered; n++)
                pumpkins._PhysicsProcess(1f / 60f);
            pumpkins.Poofed -= OnPoof;
            Check(r.Delivered && r.Walking && poofs.Count == 2 && poofs.FindAll(a => a).Count == 1,
                $"walk: delivered {r.Delivered}, walking {r.Walking}, puffs {poofs.Count}: only the ball's two were expected");
            Check(walker >= 0 && store.Action[walker] != MobAction.Stunned, "the walking taker is gone");
            for (int n = 0; n < 60 * 20 && store.Soccer.Restart.Active; n++)
            {
                pumpkins._Process(1f / 60f);
                mobs._Process(1f / 60f);
            }
            Check(!store.Soccer.Restart.Active, "the walking taker never kicked the delivered restart back into play");
            // Force a valid goal through the real score path; do not let any fade/teleport replace it.
            SoccerRestart.Played(store);
            body.Freeze = false;
            (Vector2 line, Vector2 inward) = MobGoalie.GoalOf(f, 0);
            Vector3 before = WorldOrigin.ToScene(line.X + inward.X * 2f, PitchSurface.Current.Level + 1f, line.Y + inward.Y * 2f);
            body.GlobalPosition = before;
            body.LinearVelocity = new Vector3(-inward.X, 0f, -inward.Y) * 25f; // a hard shot: the goalie can't catch it
            pumpkins._PhysicsProcess(1f / 60f);
            body.GlobalPosition = before - new Vector3(inward.X, 0f, inward.Y) * 4f;
            pumpkins._PhysicsProcess(1f / 60f);
            Check(goals.Scored == 1 && store.Soccer.Restart.Kind == SoccerRestartKind.Centre, "valid front-entry goal not collected for centre");
            for (int n = 0; n < 60 * 60 && store.Soccer.Restart.Active; n++)
            {
                pumpkins._Process(1f / 60f);
                ghosts._Process(1f / 60f);
            }
            Vector3 centre = WorldOrigin.ToScene(f.Centre.X, PitchSurface.Current.Level + PumpkinKicks.Radius, f.Centre.Y);
            Check(pumpkins.BallPosition(id) is Vector3 same && same.DistanceTo(centre) < 0.01f && store.Soccer.Phase == SoccerPhase.Play,
                "goal ball disappeared, changed id, did not return to centre or play did not start on its drop");
        }
        finally
        {
            // The settings may be shared between instances of the scene: put the one this test changed back.
            if (main.GetNodeOrNull<Mobs>("Mobs")?.Store is MobStore changed) changed.Soccer.Settings.RestartWalkSeconds = new SoccerSettings().RestartWalkSeconds;
            GameTime.Frozen = false; RemoveChild(main); main.Free(); Input.MouseMode = Input.MouseModeEnum.Visible;
        }
    }
}

public partial class TestRunner
{
    [Test("Soccer rules: a ball is out only after a moment wholly over a line, and a restart kick gets a grace until it enters")]
    private static void SoccerOutWatchGrace()
    {
        PlayingField f = SoccerField;
        Vector2 inside = f.Centre, line = f.At(0.5f, 1f), outside = f.At(0.5f, 1.1f), deep = f.At(0.5f, 0.9f);
        const float r = PumpkinKicks.Radius, dt = 0.1f;
        var watch = new SoccerOutWatch();
        Check(!watch.Step(f, inside, line, r, dt), "a ball on the line is out");
        Check(!watch.Step(f, line, outside, r, dt) && !watch.Step(f, outside, outside, r, dt), "out at once");
        Check(watch.From == line && watch.To == outside, "crossing step not kept");
        Check(!watch.Step(f, outside, line, r, dt) && !watch.Step(f, line, outside, r, dt) && !watch.Step(f, outside, outside, r, dt),
            "a ball back in before the moment passed still went out");
        bool outNow = false;
        for (int n = 0; n < 3; n++) outNow = watch.Step(f, outside, outside, r, dt);
        Check(outNow, "a ball that stayed out never went out");

        watch = new SoccerOutWatch();
        watch.Restarted();
        for (int n = 0; n < 15; n++) Check(!watch.Step(f, outside, outside, r, dt), "a kick-in from outside went out within the grace");
        Check(!watch.Step(f, outside, deep, r, dt) && watch.Grace == 0f, "entering the field kept the grace");
        bool again = false;
        for (int n = 0; n < 4; n++) again |= watch.Step(f, outside, outside, r, dt);
        Check(again, "after entering, leaving again was not out");

        watch = new SoccerOutWatch();
        watch.Restarted();
        int steps = 0;
        while (!watch.Step(f, outside, outside, r, dt) && steps < 100) steps++;
        Check(steps >= 19 && steps <= 21, $"a restart kick that never came in went out after {steps * dt} s, not after the 2 s grace");
    }

    [Test("Soccer rules: the human is never stunned, slides twice as fast, walks off the pitch and keeps its charge taking the ball")]
    private static void SoccerHumanFreedoms()
    {
        MobStore store = SoccerTeamsStore();
        MobKindSettings[] kinds = MobKindSettings.Defaults();
        int i = SoccerHuman.Select(store, 0);
        store.Soccer.Phase = SoccerPhase.Play;
        Check(!MobBrain.StunFrom(store, i, kinds[(int)store.Kind[i]], store.Position[i] + Vector2.Right, new Vector2(-20f, 0f))
            && store.Action[i] != MobAction.Stunned, "the human was stunned");

        // Charging while running onto the ball: taking it doesn't drop the charge.
        store.Heading[i] = 0f;
        var far = new KickablePumpkin(7, store.Position[i] + new Vector2(30f, 30f), PumpkinState.Resting);
        var events = new List<MobEvent>();
        store.Soccer.HumanInput = new(Vector2.Zero, 0f, 3f, true, false);
        for (int n = 0; n < 30; n++) SoccerHuman.Step(store, i, SoccerSenses(far), 1f / 60f, events);
        float charged = store.Charge[i];
        var near = far with { Position = store.Position[i] + MobBrain.Forward(store.Heading[i]) * 0.8f };
        SoccerDribble.Update(store, true, near, SoccerField, SoccerOffset);
        Check(store.Soccer.Dribbler == store.Id[i], "the human did not take the ball");
        Check(charged > 0.4f && store.Charge[i] == charged && store.KickKind[i] != SoccerKickKind.None, $"taking the ball dropped the charge ({charged} -> {store.Charge[i]})");
        SoccerKick.Cancel(store, i);
        store.Soccer.EndDribble();

        // No wall at the touchline.
        store.Position[i] = SoccerField.At(0.5f, 1f) - SoccerField.Across * 0.2f - SoccerOffset;
        store.Soccer.HumanInput = new(SoccerField.Across, 0f, 3f, false, false);
        SoccerHuman.Step(store, i, SoccerSenses(far), 0.1f, events);
        Check(!SoccerField.Contains(store.Position[i] + store.Desired[i] + SoccerOffset), "the human was stopped at the touchline");

        // The slide: the human's burst twice the NPCs'.
        float Slid(int k)
        {
            Check(SoccerSlide.Begin(store, k, Vector2.Right), "no slide");
            float metres = 0f;
            for (int n = 0; n < 60; n++) { SoccerSlide.Move(store, k, 1f / 60f); metres += store.Desired[k].Length(); }
            return metres;
        }
        int npc = -1;
        for (int k = 0; k < store.Count && npc < 0; k++)
            if (k != i && store.Role[k] >= 0 && store.Goal[k] < 0) npc = k;
        float human = Slid(i), other = Slid(npc);
        Check(MathF.Abs(human - 2f * other) < 0.01f && other > 1f, $"human slid {human} m, an NPC {other} m");
    }

    [Test("Soccer rules: during the opponent's restart the human may move, jump and slide, but cannot kick its ball")]
    private static void SoccerHumanOutOfPlay()
    {
        MobStore store = SoccerTeamsStore();
        int i = SoccerHuman.Select(store, 0);
        store.Soccer.Phase = SoccerPhase.Play;
        var r = SoccerRestart.Plan(SoccerField, SoccerField.Centre, SoccerField.At(0.5f, 1.1f), 0, 7);
        SoccerRestart.Start(store, r, SoccerOffset);
        Check(r.Team == 1 && !SoccerRestart.IsTaker(store, i), "the human should not take the zombies' kick-in");
        var ball = new KickablePumpkin(7, store.Position[i] + MobBrain.Forward(store.Heading[i]) * 0.8f, PumpkinState.Resting);
        var events = new List<MobEvent>();
        store.Soccer.HumanInput = new(Vector2.One, store.Heading[i], 3f, true, false,
            PassPressed: true, Assisted: true, RestartTurn: 1f);
        for (int n = 0; n < 60; n++) SoccerHuman.Step(store, i, SoccerSenses(ball), 1f / 60f, events);
        Check(store.Desired[i].LengthSquared() > 0f && store.KickKind[i] == SoccerKickKind.None && events.Count == 0,
            "the non-taker could not move or could kick the restart ball");
    }

    [Test("Soccer rules: the human runs 1.5 times as fast and is never moved in a jump by the kick-off after a goal")]
    private static void SoccerHumanPaceAndKickOff()
    {
        MobStore store = SoccerTeamsStore();
        int i = SoccerHuman.Select(store, 0);
        float pace = store.Stats[i].PaceFactor(store.Soccer.Settings);
        Check(MathF.Abs(SoccerHuman.Pace(store, i) - 1.5f * pace) < 1e-4f, "the human's pace is not 1.5 times its stats'");
        store.Soccer.Phase = SoccerPhase.Play;
        store.Soccer.HumanInput = new(Vector2.Right, 0f, 3f, false, false);
        var events = new List<MobEvent>();
        SoccerHuman.Step(store, i, SoccerSenses(default), 0.1f, events);
        float expected = store.Soccer.Settings.RunSpeed * 1.5f * pace * 0.1f;
        Check(MathF.Abs(store.Desired[i].Length() - expected) < 1e-3f, $"stepped {store.Desired[i].Length()} m, expected {expected}");

        // A goal while the human stands deep in the opponents' half: it walks, it doesn't jump back.
        store.Position[i] = SoccerFormation.ToWorld(SoccerField, SoccerTeams.Attacks(0), new Vector2(0.8f, 0.5f)) - SoccerOffset;
        store.Soccer.Scored(1);
        foreach (bool ghostCarrying in new[] { true, false })
        {
            store.Soccer.Restart = ghostCarrying ? new SoccerRestartState { Kind = SoccerRestartKind.Centre } : new();
            store.Soccer.HumanInput = new(Vector2.Up, 0f, 3f, false, false);
            SoccerHuman.Step(store, i, SoccerSenses(default), 0.1f, events);
            Check(store.Desired[i].Length() <= expected + 1e-3f, $"the kick-off moved the human {store.Desired[i].Length()} m in one step");
        }
        store.Soccer.BallDropped();
        Check(store.Soccer.Phase == SoccerPhase.Play && store.Soccer.KickOffReady, "the dropped ball did not start play");
    }

    [Test("Soccer rules: a kick's foot stuns a body it meets at the contact, and the human's slide stuns too")]
    private static void SoccerKickAndSlideStun()
    {
        MobKindSettings[] kinds = MobKindSettings.Defaults();
        MobStore store = SlidePair(); // 0 at the origin facing +Y (heading 0 forward), 1 ahead
        Vector2 forward = MobBrain.Forward(store.Heading[0]);
        store.Position[1] = forward * 1.2f;
        store.SwingLength[0] = 0.4f;
        float contact = MobRig.KickContactShare * 0.4f;
        store.SwingLeft[0] = 0.4f - (contact - 0.01f); // just before the contact
        var events = new List<MobEvent>();
        SoccerKick.Hits(store, kinds, 1f / 60f, events);
        Check(store.Action[1] != MobAction.Stunned, "stunned before the contact");
        store.SwingLeft[0] -= 0.02f;
        SoccerKick.Hits(store, kinds, 0.02f, events);
        Check(store.Action[1] == MobAction.Stunned && events.Count == 1, "the kick's foot did not stun the body ahead");

        store = SlidePair();
        store.Position[1] = forward * 6f;
        store.Soccer.HumanId = store.Id[0];
        store.Action[0] = MobAction.Play;
        store.SlideCooldown[0] = 0f;
        Check(SoccerSlide.Begin(store, 0, forward), "no slide");
        Vector2[] before = new Vector2[store.Count];
        events.Clear();
        for (int n = 0; n < 36 && store.Action[1] != MobAction.Stunned; n++)
        {
            store.Position.AsSpan(0, store.Count).CopyTo(before);
            SoccerSlide.Move(store, 0, 1f / 60f);
            store.Position[0] += store.Desired[0];
            SoccerSlide.Hits(store, kinds, default, before, 1f / 60f, events);
        }
        Check(store.Action[1] == MobAction.Stunned, "the human's slide did not stun the body in its path");
    }

    [Test("Soccer rules: at a restart the opponents keep 9.15 m from the ball's spot and team-mates 3 m; only the taker comes close")]
    private static void SoccerRestartDistance()
    {
        Vector2 spot = new(10f, 0f);
        Check(SoccerRestart.KeepAway(new(12f, 0f), spot, 9.15f, Vector2.Left).DistanceTo(new(19.15f, 0f)) < 1e-4f, "a spot inside the ring not pushed out radially");
        Check(SoccerRestart.KeepAway(new(30f, 0f), spot, 9.15f, Vector2.Left) == new Vector2(30f, 0f), "a spot outside the ring moved");
        Check(SoccerRestart.KeepAway(spot, spot, 9.15f, Vector2.Left).DistanceTo(new(0.85f, 0f)) < 1e-4f, "the very spot not pushed along the fallback");

        MobStore store = SoccerTeamsStore();
        MobKindSettings[] kinds = MobKindSettings.Defaults();
        store.Soccer.Phase = SoccerPhase.Play;
        // A kick-in for the zombies near the middle of a touchline, with both teams' players round it.
        var r = SoccerRestart.Plan(SoccerField, SoccerField.Centre, SoccerField.At(0.5f, 1.1f), 0, 7);
        for (int i = 0; i < store.Count; i++)
            if (store.Role[i] >= 0)
                store.Position[i] = r.Spot + SoccerField.Across * -(1f + i % 5) + SoccerField.Along * ((i % 7) - 3f) - SoccerOffset;
        SoccerRestart.Start(store, r, SoccerOffset);
        SoccerRun(store, kinds, SoccerSenses(default), 8f);
        SoccerSettings s = store.Soccer.Settings;
        for (int i = 0; i < store.Count; i++)
        {
            if (store.Role[i] < 0 || store.Id[i] == r.Taker)
                continue;
            float d = (store.Position[i] + SoccerOffset).DistanceTo(r.Spot);
            bool mate = SoccerTeams.TeamOf(store.Kind[i]) == r.Team;
            float keep = mate ? SoccerRestart.MateDistance : s.RestartDistance;
            Check(d >= keep - 1f, $"{(mate ? "a team-mate" : "an opponent")} stands {d:F1} m from the restart spot (keep {keep} m)");
        }
    }

    [Test("Soccer rules: the human slides on the press while running, dribbling or not, as when standing")]
    private static void SoccerHumanSlidesRunning()
    {
        foreach (bool withBall in new[] { false, true })
        foreach (Vector2 move in new[] { Vector2.Zero, Vector2.Up, Vector2.Right })
        {
            MobStore store = SoccerTeamsStore();
            MobKindSettings[] kinds = MobKindSettings.Defaults();
            int i = SoccerHuman.Select(store, 0);
            store.Soccer.Phase = SoccerPhase.Play;
            store.Heading[i] = 0f;
            var ball = withBall
                ? new KickablePumpkin(7, store.Position[i] + MobBrain.Forward(0f) * 1.35f, PumpkinState.Loose)
                : new KickablePumpkin(7, store.Position[i] + new Vector2(40f, 40f), PumpkinState.Resting);
            store.Soccer.HumanInput = new(move, 0f, 3f, false, false);
            SoccerRun(store, kinds, SoccerSenses(ball), 1f);
            store.Soccer.HumanInput = store.Soccer.HumanInput with { SlidePressed = true };
            SoccerRun(store, kinds, SoccerSenses(ball), 1f / 60f);
            Check(store.Action[i] == MobAction.Slide,
                $"no slide moving {move} {(withBall ? "with" : "without")} the ball: {store.Action[i]}, cooldown {store.SlideCooldown[i]}, lift {store.Lift[i]}, flight {store.Flight[i]}, swinging {MobBrain.Swinging(store, i)}");
        }
    }

    [Test("Soccer rules: the human slides again as soon as it is up, and its kick adds its run to the ball's speed")]
    private static void SoccerHumanSlideAgainAndRunningKick()
    {
        MobStore store = SoccerTeamsStore();
        MobKindSettings[] kinds = MobKindSettings.Defaults();
        int i = SoccerHuman.Select(store, 0);
        store.Soccer.Phase = SoccerPhase.Play;
        SoccerSettings s = store.Soccer.Settings;
        Check(SoccerSlide.Begin(store, i, Vector2.Up), "no first slide");
        var far = new KickablePumpkin(7, store.Position[i] + new Vector2(40f, 40f), PumpkinState.Resting);
        store.Soccer.HumanInput = new(Vector2.Up, 0f, 3f, false, false);
        SoccerRun(store, kinds, SoccerSenses(far), s.SlideSeconds + s.SlideGetUpSeconds + 0.1f);
        Check(store.Action[i] != MobAction.Slide, "still sliding");
        store.Soccer.HumanInput = store.Soccer.HumanInput with { SlidePressed = true };
        SoccerRun(store, kinds, SoccerSenses(far), 1f / 60f);
        Check(store.Action[i] == MobAction.Slide, $"no second slide once up (cooldown {store.SlideCooldown[i]} s)");

        // Running at 10 m/s along the kick, a quick tap leaves faster than the runner.
        store = SoccerTeamsStore();
        i = SoccerHuman.Select(store, 0);
        store.Soccer.Phase = SoccerPhase.Play;
        store.Heading[i] = 0f;
        Vector2 forward = MobBrain.Forward(0f);
        store.Velocity[i] = forward * 10f;
        var ball = new KickablePumpkin(7, store.Position[i] + forward * 1.35f, PumpkinState.Loose);
        var events = new List<MobEvent>();
        store.Soccer.HumanInput = new(Vector2.Zero, 0f, 3f, true, false);
        SoccerHuman.Step(store, i, SoccerSenses(ball), 1f / 60f, events);
        store.Soccer.HumanInput = store.Soccer.HumanInput with { KickHeld = false };
        for (int n = 0; n < 60 && events.Count == 0; n++) SoccerHuman.Step(store, i, SoccerSenses(ball), 1f / 60f, events);
        // A tap is a low pass here (a team-mate in front) or else the weakest kick (docs/soccer-polish.md, task 3): either
        // leaves at least that fast plus the run, with no error (task 2).
        Check(events.Count == 1 && events[0].Speed >= SoccerPlay.KickSpeed(0f, s) + 10f - 1e-3f, $"the run did not add to the kick: {(events.Count > 0 ? events[0].Speed : -1f)} m/s");
    }
}

// The human's kicks and restarts, opponent-only kick stuns (docs/soccer-polish.md, task 2).
public partial class TestRunner
{
    [Test("Soccer rules: the human's planned kick goes exactly where and as fast as meant; an NPC's carries its error")]
    private static void SoccerHumanKickNoError()
    {
        MobStore store = SoccerTeamsStore();
        int human = SoccerHuman.Select(store, 0);
        int npc = -1;
        for (int k = 0; k < store.Count && npc < 0; k++)
            if (k != human && store.Role[k] >= 0) npc = k;
        SoccerSettings s = store.Soccer.Settings;
        Check(s.StrengthError > 0f && store.Stats[npc].AimSigmaDegrees(s) > 0f, "no error to leave out");
        bool npcErred = false;
        for (int n = 0; n < 8; n++)
        {
            foreach (int i in new[] { human, npc })
            {
                Vector2 ball = store.Position[i] + MobBrain.Forward(store.Heading[i]);
                Vector2 aim = ball + new Vector2(n - 4f, 25f) + SoccerOffset; // world
                SoccerKick.Plan(store, i, new SoccerKickPlan(SoccerKickKind.Low, aim, 15f), PumpkinKicks.NoHitter, ball, SoccerOffset, s);
                bool exact = store.KickAim[i].DistanceTo(aim - SoccerOffset) < 1e-3f && MathF.Abs(store.KickSpeed[i] - 15f) < 1e-4f;
                if (i == human)
                    Check(exact, $"the human's kick erred: aim {store.KickAim[i]} for {aim - SoccerOffset}, speed {store.KickSpeed[i]}");
                else
                    npcErred |= !exact;
            }
        }
        Check(npcErred, "the NPC's kicks lost their error too");
    }

    [Test("Soccer rules: a kick's foot stuns an opponent at the contact but spares a team-mate")]
    private static void SoccerKickStunsOnlyOpponents()
    {
        MobKindSettings[] kinds = MobKindSettings.Defaults();
        foreach (MobKind other in new[] { MobKind.Zombie, MobKind.Skeleton })
        {
            MobStore store = SlidePair(); // 0 a skeleton at the origin facing +Y, 1 ahead
            store.Kind[1] = other;
            store.Soccer.Dribbler = PumpkinKicks.NoHitter;
            store.Position[1] = MobBrain.Forward(store.Heading[0]) * 1.2f;
            store.SwingLength[0] = 0.4f;
            store.SwingLeft[0] = 0.4f - (MobRig.KickContactShare * 0.4f + 0.01f); // the step that reached the contact
            var events = new List<MobEvent>();
            SoccerKick.Hits(store, kinds, 0.02f, events);
            bool stunned = store.Action[1] == MobAction.Stunned;
            if (other == MobKind.Zombie)
                Check(stunned && events.Count == 1 && store.Soccer.KickBodyHits == 1, "the kick's foot did not stun the opponent ahead");
            else
                Check(!stunned && events.Count == 0 && store.Soccer.KickBodyHits == 0, "the kick's foot stunned a team-mate");
        }
    }

    // A kick-in for the skeletons (team 0) with the human, a skeleton, standing nearest its waiting spot (its taker).
    private static (MobStore Store, int Human, SoccerRestartState Restart) HumanKickIn()
    {
        MobStore store = SoccerTeamsStore();
        int human = SoccerHuman.Select(store, 0);
        store.Soccer.Phase = SoccerPhase.Play;
        var r = SoccerRestart.Plan(SoccerField, SoccerField.Centre, SoccerField.At(0.5f, 1.1f), 1, 7);
        store.Position[human] = r.Waiting + SoccerField.Across * -12f - SoccerOffset; // 12 m inside, nearest of its team
        SoccerRestart.Start(store, r, SoccerOffset);
        return (store, human, r);
    }

    [Test("Soccer rules: A/D orbit the delivered restart ball at a fixed radius while normal movement, slide and jump are disabled")]
    private static void SoccerRestartOrbitControls()
    {
        (MobStore store, int h, SoccerRestartState r) = HumanKickIn();
        r.Delivered = true;
        store.Position[h] = r.Waiting - SoccerOffset;
        store.Heading[h] = MobBrain.HeadingTo(r.Inward, 0f);
        Vector2 start = store.Position[h], ballAt = r.Spot - SoccerOffset;
        var ball = new KickablePumpkin(7, ballAt, PumpkinState.Resting);
        foreach (float turn in new[] { 1f, -1f })
        {
            Vector2 before = MobBrain.Forward(store.Heading[h]);
            store.Soccer.HumanInput = new(Vector2.One, store.Heading[h], 3f, false, true,
                JumpPressed: true, Assisted: true, RestartTurn: turn);
            for (int n = 0; n < 30; n++)
            {
                SoccerHuman.Step(store, h, SoccerSenses(ball), 1f / 60f, null);
                store.Position[h] += store.Desired[h];
                Check(MathF.Abs(store.Position[h].DistanceTo(ballAt) - SoccerRestart.WaitingBehind) < 1e-4f,
                    "orbit changed distance to the ball");
                Check(MobBrain.Forward(store.Heading[h]).Dot((ballAt - store.Position[h]).Normalized()) > 0.999f,
                    "orbit did not face through the ball");
                Check(store.Action[h] != MobAction.Slide && !SoccerHeader.Jumping(store, h), "L or Space escaped restart aiming");
            }
            if (turn > 0f) Check(store.Position[h].DistanceTo(start) > 0.5f, "D did not move around the ball");
            Vector2 screenRight = before.Rotated(Mathf.Pi * 0.5f);
            Check(MobBrain.Forward(store.Heading[h]).Dot(screenRight) * turn > 0.5f,
                "D must aim right and A must aim left from the taker's view");
        }
        Check(store.Position[h].DistanceTo(start) < 1e-3f, "A did not reverse D's orbit");
        store.Soccer.HumanInput = store.Soccer.HumanInput with { RestartTurn = 0f };
        SoccerHuman.Step(store, h, SoccerSenses(ball), 1f / 60f, null);
        Check(store.Desired[h] == Vector2.Zero, "W/S moved the player during restart aiming");
        SoccerRestart.Played(store);
        store.Soccer.HumanInput = store.Soccer.HumanInput with { Move = Vector2.Right, SlidePressed = false, JumpPressed = false };
        SoccerHuman.Step(store, h, SoccerSenses(ball), 1f / 60f, null);
        Check(store.Desired[h].X > 0f, "normal movement did not return after the restart");
        store.Soccer.HumanInput = store.Soccer.HumanInput with { SlidePressed = true };
        SoccerHuman.Step(store, h, SoccerSenses(ball), 1f / 60f, null);
        Check(store.Action[h] == MobAction.Slide, "L did not return after the restart");
    }

    [Test("Soccer rules: before its teleport the human taker is never driven, and an NPC taker heads for its spot")]
    private static void SoccerHumanTakerFree()
    {
        (MobStore store, int i, SoccerRestartState r) = HumanKickIn();
        Check(r.Team == 0 && SoccerRestart.IsTaker(store, i), "the human is not the kick-in's taker");
        // Until delivery, normal movement does not move the human away from the restart setup.
        var ball = new KickablePumpkin(7, r.Spot + SoccerField.Across * 20f - SoccerOffset, PumpkinState.Loose);
        var events = new List<MobEvent>();
        store.Soccer.HumanInput = new(Vector2.Zero, store.Heading[i], 3f, false, false);
        SoccerHuman.Step(store, i, SoccerSenses(ball), 0.1f, events);
        Check(store.Desired[i].LengthSquared() < 1e-8f, $"the idle human taker was driven {store.Desired[i]}");
        store.Soccer.HumanInput = store.Soccer.HumanInput with { Move = -SoccerField.Across };
        SoccerHuman.Step(store, i, SoccerSenses(ball), 0.1f, events);
        Check(store.Desired[i] == Vector2.Zero, "normal movement moved the taker before its restart arrived");

        // The same kick-in with an NPC taker: it is driven to its spot.
        store = SoccerTeamsStore();
        store.Soccer.Phase = SoccerPhase.Play;
        r = SoccerRestart.Plan(SoccerField, SoccerField.Centre, SoccerField.At(0.5f, 1.1f), 1, 7);
        SoccerRestart.Start(store, r, SoccerOffset);
        int taker = SoccerDribble.IndexOf(store, r.Taker);
        Check(taker >= 0 && store.Id[taker] != store.Soccer.HumanId, "an NPC is not the taker");
        store.Position[taker] = r.Waiting + SoccerField.Across * -12f - SoccerOffset;
        Check(!SoccerRestart.Ready(store, SoccerOffset), "an NPC taker away from its spot counts as behind it");
        SoccerRestart.DriveTaker(store, taker, SoccerSenses(default), 0.1f, events);
        Check(store.Desired[taker].Normalized().Dot((r.Waiting - SoccerOffset - store.Position[taker]).Normalized()) > 0.99f, "the NPC taker is not driven to its spot");
    }

    [Test("Soccer rules: the human taker is teleported behind the spot with the ball after 2 s, and its inward kick restarts play")]
    private async Task SoccerHumanTakerRestart()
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
            mobs.SelectHumanTeam(0);
            main.ProcessMode = ProcessModeEnum.Disabled;
            PlayingField f = goals.Field!;
            var body = pumpkins.GetNode<RigidBody3D>("Pumpkin0");
            MobStore store = mobs.Store!;
            Vector2 offset = (Vector2)WorldOrigin.Offset;
            int human = SoccerDribble.IndexOf(store, store.Soccer.HumanId);
            store.Soccer.Phase = SoccerPhase.Play;
            // The ball goes out over the touchline right beside the human (an NPC there would collect it itself).
            Vector2 outAt = f.At(0.5f, 1.1f);
            store.Position[human] = f.At(0.5f, 1f) - f.Across * 1f - offset;
            body.GlobalPosition = WorldOrigin.ToScene(outAt.X, PitchSurface.Current!.Level + PumpkinKicks.Radius, outAt.Y);
            body.LinearVelocity = Vector3.Zero;
            for (int n = 0; n < 30 && !store.Soccer.Restart.Active; n++) pumpkins._PhysicsProcess(1f / 60f);
            SoccerRestartState r = store.Soccer.Restart;
            Check(r.Active && r.Team == 0 && r.Taker == store.Soccer.HumanId, $"the human is not the taker ({r.Kind}, team {r.Team}, taker {r.Taker})");

            // The human walks away and stands: nothing drives it, and after the delay it and the ball are put on the spot.
            store.Position[human] = r.Spot - r.Inward * 15f - offset;
            store.Soccer.HumanInput = new(Vector2.Zero, store.Heading[human], 3f, false, false);
            Vector2 stood = store.Position[human];
            for (int n = 0; n < 60 * 4 && !r.Delivered; n++)
            {
                mobs._Process(1f / 60f);
                pumpkins._Process(1f / 60f);
                pumpkins._PhysicsProcess(1f / 60f);
                ghosts._Process(1f / 60f);
                if (!r.Delivered && !r.Flying) // the taker is put behind the spot when its poof starts, undrawn until it flies in
                    Check(store.Position[human].DistanceTo(stood) < 0.5f, $"the human taker was driven {store.Position[human].DistanceTo(stood):F2} m before its teleport");
            }
            Check(r.Delivered && pumpkins.RestartDestination(r.Ball) is Vector3 spot && body.GlobalPosition.DistanceTo(spot) < 0.01f,
                $"the ball was not put on the spot: {ghosts.Phase}");
            Check((store.Position[human] + offset).DistanceTo(r.Waiting) < 0.05f, "the human taker was not put behind the spot");

            // Facing in, it kicks: play restarts.
            float inward = MobBrain.HeadingTo(r.Inward, store.Heading[human]);
            store.Heading[human] = inward;
            store.Soccer.HumanInput = new(Vector2.Zero, inward, 3f, true, false);
            for (int n = 0; n < 10; n++) mobs._Process(1f / 60f);
            store.Soccer.HumanInput = store.Soccer.HumanInput with { KickHeld = false };
            for (int n = 0; n < 120 && store.Soccer.Restart.Active; n++)
            {
                mobs._Process(1f / 60f);
                pumpkins._Process(1f / 60f);
                pumpkins._PhysicsProcess(1f / 60f);
            }
            Check(!store.Soccer.Restart.Active && store.Soccer.Phase == SoccerPhase.Play, "the human's inward kick did not restart play");
        }
        finally { RemoveChild(main); main.Free(); Input.MouseMode = Input.MouseModeEnum.Visible; }
    }
}

// Tap to pass (docs/soccer-polish.md, task 3).
public partial class TestRunner
{
    // A store with the human (team 0) at the centre spot facing `facing`, the ball just in front, and everyone else
    // out of the way: its team-mates by their own goal line and the opponents by theirs, over 40 m off (no pass, no cut).
    private static (MobStore Store, int Human, KickablePumpkin Ball) SoccerTapStore(Vector2 facing)
    {
        MobStore store = SoccerTeamsStore();
        int human = SoccerHuman.Select(store, 0);
        store.Soccer.Phase = SoccerPhase.Play;
        int k = 0;
        for (int j = 0; j < store.Count; j++)
        {
            if (j == human || SoccerTeams.TeamOf(store.Kind[j]) < 0)
                continue;
            int attacks = SoccerTeams.Attacks(SoccerTeams.TeamOf(store.Kind[j]));
            store.Position[j] = SoccerFormation.ToWorld(SoccerField, attacks, new Vector2(0.03f, 0.1f + 0.035f * (k++ % 20))) - SoccerOffset;
            store.Velocity[j] = Vector2.Zero;
        }
        store.Position[human] = SoccerField.Centre - SoccerOffset;
        store.Velocity[human] = Vector2.Zero;
        store.Heading[human] = MobBrain.HeadingTo(facing, 0f);
        var ball = new KickablePumpkin(7, store.Position[human] + facing * 1.2f, PumpkinState.Resting);
        return (store, human, ball);
    }

    // The human holds LMB `held` seconds, lets go, and steps until its kick's contact (at most a second): that kick.
    private static MobEvent? SoccerHumanPress(MobStore store, int i, KickablePumpkin ball, Vector2 facing, float held)
    {
        const float dt = 1f / 60f;
        var events = new List<MobEvent>();
        float heading = MobBrain.HeadingTo(facing, 0f);
        store.Soccer.HumanInput = new(Vector2.Zero, heading, 12f, true, false);
        for (float t = 0f; t < held - 1e-4f; t += dt) SoccerHuman.Step(store, i, SoccerSenses(ball), dt, events);
        store.Soccer.HumanInput = store.Soccer.HumanInput with { KickHeld = false };
        for (int n = 0; n < 60 && events.Count == 0; n++) SoccerHuman.Step(store, i, SoccerSenses(ball), dt, events);
        return events.Find(e => e.What == MobEventKind.Kicked) is { What: MobEventKind.Kicked } kick ? kick : null;
    }

    // Puts the first free team-mate of mob i (one by its own goal line) at world `at`; its id.
    private static int SoccerPlaceMate(MobStore store, int i, Vector2 at)
    {
        int team = SoccerTeams.TeamOf(store.Kind[i]);
        for (int j = 0; j < store.Count; j++)
            if (j != i && store.Role[j] >= 0 && store.Goal[j] < 0 && SoccerTeams.TeamOf(store.Kind[j]) == team
                && (store.Position[j] + SoccerOffset).DistanceTo(SoccerField.Centre) > 45f)
            {
                store.Position[j] = at - SoccerOffset;
                return store.Id[j];
            }
        return PumpkinKicks.NoHitter;
    }

    [Test("Soccer tap pass: a tap passes to the team-mate in front, not the one behind, led and low, its receiver set")]
    private static void SoccerTapPassesInFront()
    {
        Vector2 facing = SoccerField.Across;
        (MobStore store, int i, KickablePumpkin ball) = SoccerTapStore(facing);
        SoccerSettings s = store.Soccer.Settings;
        Vector2 side = new(-facing.Y, facing.X);
        Vector2 ahead = SoccerField.Centre + facing * 16f + side * 4f, behind = SoccerField.Centre - facing * 12f;
        int front = SoccerPlaceMate(store, i, ahead), back = SoccerPlaceMate(store, i, behind);
        Check(front != PumpkinKicks.NoHitter && back != PumpkinKicks.NoHitter, "no team-mates to place");
        MobEvent? kick = SoccerHumanPress(store, i, ball, facing, 1f / 60f);
        Check(kick is not null, "the tap never kicked");
        MobEvent k = kick!.Value;
        Check(k.Target == front && store.KickAimMob[i] == front, $"the tap passed to {k.Target}, not the mate in front ({front}; behind {back})");
        Check(k.Kick == SoccerKickKind.Low && k.LoftDegrees < 0f, $"an open line's pass should go low as planned ({k.Kick}, loft {k.LoftDegrees})");
        Check(k.Aim.DistanceTo(ahead - SoccerOffset) < 0.5f, $"the pass aims at {k.Aim}, the mate stands at {ahead - SoccerOffset}");
        float meant = SoccerPlay.LowSpeed(ball.Position.DistanceTo(ahead - SoccerOffset), s.PassArriveSpeed, 1.2f);
        Check(MathF.Abs(k.Speed - meant) < 0.5f, $"the pass leaves at {k.Speed} m/s, {meant} meant");
        Check(SoccerPlay.MayKick(store.Position[i], store.Heading[i], ball.Position, k.Aim, s.KickReach, s.ConeDegrees),
            "at the contact the pass's ball or target is outside the kick's cone");

        // A running mate is led: the pass goes to where it will be.
        (store, i, ball) = SoccerTapStore(facing);
        front = SoccerPlaceMate(store, i, ahead);
        int frontIndex = SoccerDribble.IndexOf(store, front);
        store.Velocity[frontIndex] = facing * 4f;
        kick = SoccerHumanPress(store, i, ball, facing, 1f / 60f);
        Check(kick is { Target: var led } && led == front && (kick.Value.Aim - (ahead - SoccerOffset)).Dot(facing) > 3f,
            $"the running mate was not led: aim {kick?.Aim} for {ahead - SoccerOffset}");
    }

    [Test("Soccer tap pass: with nobody in the cone a tap is the weakest kick where the camera looks; a hold charges and kicks by the charge")]
    private static void SoccerTapWeakAndHoldCharges()
    {
        Vector2 facing = SoccerField.Across;
        (MobStore store, int i, KickablePumpkin ball) = SoccerTapStore(facing);
        SoccerSettings s = store.Soccer.Settings;
        Check(s.TapPassConeDegrees < 50f, "the test's mate at 50° should be outside the cone");
        // One mate behind, one 50° off: neither is in the cone.
        SoccerPlaceMate(store, i, SoccerField.Centre - facing * 12f);
        SoccerPlaceMate(store, i, SoccerField.Centre + facing.Rotated(Mathf.DegToRad(50f)) * 15f);
        MobEvent? kick = SoccerHumanPress(store, i, ball, facing, 1f / 60f);
        Check(kick is not null, "the tap never kicked");
        MobEvent k = kick!.Value;
        Check(k.Target == PumpkinKicks.NoHitter && MathF.Abs(k.Speed - SoccerPlay.KickSpeed(0f, s)) < 1e-3f && k.LoftDegrees == 12f,
            $"not the weakest camera kick: target {k.Target}, {k.Speed} m/s (weakest {SoccerPlay.KickSpeed(0f, s)}), loft {k.LoftDegrees}");
        Check((k.Aim - store.Position[i]).Normalized().Dot(facing) > 0.999f, "the weak tap did not go where the camera looks");

        // A hold past the tap charges and kicks by the charge, even with a mate in front.
        (store, i, ball) = SoccerTapStore(facing);
        SoccerPlaceMate(store, i, SoccerField.Centre + facing * 16f);
        float held = 0.3f;
        Check(held > s.TapPassSeconds && held < s.ChargeSeconds, "the hold should be past the tap and short of the full charge");
        kick = SoccerHumanPress(store, i, ball, facing, held);
        Check(kick is not null, "the hold never kicked");
        k = kick!.Value;
        float speed = SoccerPlay.ChargedSpeed(held, s);
        Check(k.Target == PumpkinKicks.NoHitter && MathF.Abs(k.Speed - speed) < 0.05f && k.LoftDegrees == 12f,
            $"the hold did not kick by its charge: target {k.Target}, {k.Speed} m/s ({speed} meant), loft {k.LoftDegrees}");
    }

    [Test("Soccer rules: a poof's trail takes 0.5 to 1 s by distance, arcs from the poof-out to the poof-in and lays puffs on a steady beat")]
    private static void SoccerPoofTrail()
    {
        Check(Math.Abs(PoofTrail.Seconds(0f) - 0.5f) < 1e-5f && Math.Abs(PoofTrail.Seconds(1000f) - 1f) < 1e-5f, "flight time not 0.5 s for a hop and 1 s far");
        Check(PoofTrail.Seconds(10f) > 0.5f && PoofTrail.Seconds(10f) < PoofTrail.Seconds(30f), "flight time does not grow with distance");
        Vector3 a = new(0f, 0f, 0f), b = new(30f, 0f, 0f);
        Check(PoofTrail.At(a, b, 0f).DistanceTo(a) < 1e-4f && PoofTrail.At(a, b, 1f).DistanceTo(b) < 1e-4f, "the arc does not run from the poof-out to the poof-in");
        Vector3 mid = PoofTrail.At(a, b, 0.5f);
        Check(Math.Abs(mid.X - 15f) < 1e-3f && Math.Abs(mid.Y - PoofTrail.ArcShare * 30f) < 1e-3f, $"the arc's middle is {mid}");
        Check(PoofTrail.At(a, new(500f, 0f, 0f), 0.5f).Y <= PoofTrail.MaxArc + 1e-4f, "a far arc rose above its cap");
        Check(PoofTrail.Laid(0f, 1f) == 1 && PoofTrail.Laid(10f, 1f) == PoofTrail.Laid(1f, 1f) && PoofTrail.Laid(1f, 1f) <= 1 + (int)(1f / PoofTrail.Spacing),
            "the trail's puff count is off at the start or past the end");
    }

    [Test("Soccer rules: a restart's taker walks when it gets behind the spot within RestartWalkSeconds at its pace, else (or as the human, or with 0 s) it poofs")]
    private static void SoccerWalkOrPoof()
    {
        var s = new SoccerSettings();
        float speed = s.RunSpeed;
        Check(s.RestartWalkSeconds == 3f, $"the walk limit defaults to {s.RestartWalkSeconds} s, not 3 s");
        Check(SoccerRestart.Arrival(speed * 3f - 0.1f, speed, 3f, false) == TakerArrival.Walk, "just within reach did not walk");
        Check(SoccerRestart.Arrival(0f, speed, 3f, false) == TakerArrival.Walk, "standing on the spot did not walk");
        Check(SoccerRestart.Arrival(speed * 3f + 0.1f, speed, 3f, false) == TakerArrival.Poof, "just out of reach did not poof");
        Check(SoccerRestart.Arrival(speed * 3f + 0.1f, speed * 1.2f, 3f, false) == TakerArrival.Walk, "a faster player did not walk the same distance");
        Check(SoccerRestart.Arrival(1f, speed, 3f, true) == TakerArrival.Poof, "the human did not poof");
        Check(SoccerRestart.Arrival(1f, speed, 0f, false) == TakerArrival.Poof, "0 s did not mean always poof");
        Check(SoccerRestart.Arrival(1f, 0f, 3f, false) == TakerArrival.Poof, "a player at rest did not poof");
    }
}
