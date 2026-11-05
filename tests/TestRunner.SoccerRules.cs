using System;
using System.Collections.Generic;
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

    [Test("Soccer rules: restart taker moves outside and only that player may kick after the ghost places the ball")]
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
        Check(events.Count == 0 && store.Charge[i] >= 0.99f, "holding the kick fired early");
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

    [Test("Soccer rules: the ghost delivers an out ball to a waiting taker, then returns the same scored ball to centre")]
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
            Vector2 outAt = f.At(0.5f, 1.1f);
            Vector3 scene = WorldOrigin.ToScene(outAt.X, PitchSurface.Current!.Level + PumpkinKicks.Radius, outAt.Y);
            body.GlobalPosition = scene;
            for (int n = 0; n < 3; n++) pumpkins._PhysicsProcess(1f / 60f);
            Check(store.Soccer.Restart.Active, "out ball did not create a restart");
            int id = store.Soccer.Restart.Ball;
            Vector3 original = body.GlobalPosition;
            for (int n = 0; n < 60 * 60 && !store.Soccer.Restart.Delivered; n++)
            {
                int taker = SoccerDribble.IndexOf(store, store.Soccer.Restart.Taker);
                SoccerRestart.DriveTaker(store, taker, SoccerSenses(default) with { Field = f, WorldOffset = (Vector2)WorldOrigin.Offset }, 1f / 60f, null);
                store.Position[taker] += store.Desired[taker];
                pumpkins._Process(1f / 60f);
                ghosts._Process(1f / 60f);
            }
            Check(store.Soccer.Restart.Delivered, $"ghost did not deliver: {ghosts.Phase}");
            Vector3 destination = pumpkins.RestartDestination(id)!.Value;
            Check(body.GlobalPosition.DistanceTo(destination) < 0.01f && pumpkins.BallPosition(id) != null && body.Freeze, "delivered ball lost identity/position/protection");
            Check(ghosts.GhostNode!.FindChildren("*", nameof(GhostVoice), true, false).Count == 0, "ghost still sings");
            for (int n = 0; n < 600 && store.Soccer.Restart.Active; n++)
            {
                pumpkins._Process(1f / 60f);
                mobs._Process(1f / 60f);
            }
            Check(!store.Soccer.Restart.Active, "NPC never kicked the delivered restart back into play");
            // Force a valid goal through the real score path; do not let any fade/teleport replace it.
            SoccerRestart.Played(store);
            body.Freeze = false;
            (Vector2 line, Vector2 inward) = MobGoalie.GoalOf(f, 0);
            Vector3 before = WorldOrigin.ToScene(line.X + inward.X * 2f, PitchSurface.Current.Level + 1f, line.Y + inward.Y * 2f);
            body.GlobalPosition = before;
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
            Check(pumpkins.BallPosition(id) is Vector3 same && same.DistanceTo(centre) < 0.01f && store.Soccer.Phase == SoccerPhase.KickOff,
                "goal ball disappeared, changed id or did not return to centre for kick-off");
        }
        finally { GameTime.Frozen = false; RemoveChild(main); main.Free(); Input.MouseMode = Input.MouseModeEnum.Visible; }
    }
}
