using System;
using System.Threading.Tasks;
using Godot;

namespace Meadow.Tests;

// The goalie holds and punts (docs/soccer-polish.md, task 4).
public partial class TestRunner
{
    [Test("Soccer goalie: the catch is sure below the sure speed, falls linearly and is none from the max")]
    private static void SoccerKeeperCatchChance()
    {
        var s = new SoccerSettings { KeeperCatchSure = 8f, KeeperCatchMax = 16f };
        Check(MobGoalie.CatchChance(0f, s) == 1f && MobGoalie.CatchChance(8f, s) == 1f, "a slow ball is not sure to be caught");
        Check(MathF.Abs(MobGoalie.CatchChance(12f, s) - 0.5f) < 1e-5f, $"halfway the chance is {MobGoalie.CatchChance(12f, s)}");
        Check(MobGoalie.CatchChance(16f, s) == 0f && MobGoalie.CatchChance(25f, s) == 0f, "a hard shot can be caught");
        s.KeeperCatchMax = 4f; // below the sure speed: a step at the sure speed
        Check(MobGoalie.CatchChance(8f, s) == 1f && MobGoalie.CatchChance(8.1f, s) == 0f, "a max below the sure speed is not a step");
    }

    // The match scene in open play, its own processing off (the test steps it), the goalie of goal 0 at its home facing the
    // field, every field player but the far ones out of the way.
    private sealed record KeeperScene(Node Main, Mobs Mobs, Pumpkins Pumpkins, MobStore Store, PlayingField Field, RigidBody3D Body,
        int Goalie, Vector2 Offset)
    {
        public Vector2 Inward => MobGoalie.GoalOf(Field, 0).Inward;
        public bool Held => Store.Soccer.Keeper == Store.Id[Goalie];

        // One step of the game: the brain, the balls' senses, then the physics step (the ball moved by hand at `velocity`
        // when given: the scene's physics doesn't run while the test steps it).
        public void Step(Vector3? velocity = null)
        {
            const float dt = 1f / 60f;
            Mobs._Process(dt);
            Pumpkins._Process(dt);
            if (velocity is Vector3 v && Body.CollisionLayer != 0)
            {
                Body.GlobalPosition += v * dt;
                Body.LinearVelocity = v;
            }
            Pumpkins._PhysicsProcess(dt);
        }
    }

    private async Task<KeeperScene> SoccerKeeperScene()
    {
        Node main = GD.Load<PackedScene>("res://scenes/main.tscn").Instantiate();
        AddChild(main);
        var mobs = main.GetNode<Mobs>("Mobs");
        var pumpkins = main.GetNode<Pumpkins>("Mobs/Pumpkins");
        var goals = main.GetNode<Goals>("Goals");
        for (int n = 0; n < 12 && (pumpkins.Count == 0 || mobs.Store?.Count == 0); n++) await NextFrame();
        main.ProcessMode = ProcessModeEnum.Disabled;
        MobStore store = mobs.Store!;
        PlayingField f = goals.Field!;
        Vector2 offset = (Vector2)WorldOrigin.Offset;
        store.Soccer.Phase = SoccerPhase.Play;
        int g = Array.FindIndex(store.Goal, goal => goal == 0);
        store.Position[g] = MobGoalie.Home(f, 0) - offset;
        store.Heading[g] = MobBrain.HeadingTo(MobGoalie.GoalOf(f, 0).Inward, 0f);
        // Everyone else to the far half, so nobody but the goalie reaches the ball in the test's seconds.
        for (int j = 0; j < store.Count; j++)
            if (store.Role[j] >= 0)
                store.Position[j] = MobGoalie.At(f, 1, 20f, (j % 10 - 4.5f) * 4f) - offset;
        return new KeeperScene(main, mobs, pumpkins, store, f, pumpkins.GetNode<RigidBody3D>("Pumpkin0"), g, offset);
    }

    private void FreeKeeperScene(KeeperScene scene)
    {
        RemoveChild(scene.Main);
        scene.Main.Free();
        Input.MouseMode = Input.MouseModeEnum.Visible;
    }

    // Rolls the ball along the ground at the goalie at `speed` from `depth` m out (its centre `height` m up): the steps until
    // it is held, −1 if never within two seconds.
    private static int SoccerRollAtKeeper(KeeperScene s, float speed, float depth, float height = PumpkinKicks.Radius)
    {
        Vector2 from = MobGoalie.At(s.Field, 0, depth, 0f);
        s.Body.GlobalPosition = WorldOrigin.ToScene(from.X, PitchSurface.Current!.Level + height, from.Y);
        Vector3 v = new Vector3(-s.Inward.X, 0f, -s.Inward.Y) * speed;
        for (int n = 0; n < 120; n++)
        {
            s.Step(v);
            if (s.Held)
                return n;
        }
        return -1;
    }

    [Test("Soccer goalie: a slow ball reaching its hands is caught, held in front at chest height for the hold, then punted upfield as a lob")]
    private async Task SoccerKeeperCatchesAndPunts()
    {
        KeeperScene s = await SoccerKeeperScene();
        try
        {
            SoccerSettings settings = s.Store.Soccer.Settings;
            MobEvent? punt = null;
            Vector3 launch = Vector3.Zero, from = Vector3.Zero;
            s.Pumpkins.SoccerKicked += kick =>
            {
                punt = kick;
                launch = s.Body.LinearVelocity;
                from = s.Body.GlobalPosition;
            };
            Check(SoccerRollAtKeeper(s, 5f, 9f) >= 0, "a ball rolling at 5 m/s was not caught");
            Check(s.Body.CollisionLayer == 0, "the held ball still collides");
            int steps = 0;
            for (; steps < 60 * 6 && s.Held; steps++)
            {
                float held = s.Store.Soccer.KeeperHeld;
                Vector2 hands = MobGoalie.HoldPoint(s.Store, s.Goalie);
                Vector3 p = s.Body.GlobalPosition;
                if (!MobBrain.Swinging(s.Store, s.Goalie))
                    Check(p.Y > PitchSurface.Current!.Level + 1f && new Vector2(p.X, p.Z).DistanceTo(hands) < 0.01f,
                        $"the held ball is not in front of the goalie's chest ({p.Y - PitchSurface.Current.Level:F2} m up)");
                if (held < settings.KeeperHoldSeconds - 0.05f)
                    Check(s.Store.KickKind[s.Goalie] == SoccerKickKind.None, $"the goalie winds up its punt after {held:F2} s");
                s.Step();
            }
            float seconds = steps / 60f;
            Check(!s.Held && seconds >= settings.KeeperHoldSeconds, $"the goalie let go after {seconds:F2} s, the hold is {settings.KeeperHoldSeconds} s");
            Check(seconds < settings.KeeperHoldSeconds + 2f, $"the goalie held the ball {seconds:F2} s");
            Check(punt is MobEvent kick && kick.Mob == s.Store.Id[s.Goalie] && kick.Kick == SoccerKickKind.Lob, "the release was not the goalie's lob");
            Check(s.Body.CollisionLayer != 0 && launch.Y > 0f, "the punted ball does not fly with its body back");
            var level = new Vector2(launch.X, launch.Z);
            Check(level.Normalized().Dot(s.Inward) > 0.9f, $"the punt does not go upfield ({level.Normalized().Dot(s.Inward):F2})");
            // Where it comes down (gravity alone): about ClearanceMeters on, inside the field.
            float gravity = (float)ProjectSettings.GetSetting("physics/3d/default_gravity");
            float h = from.Y - PitchSurface.Current!.Level - PumpkinKicks.Radius;
            float t = (launch.Y + MathF.Sqrt(launch.Y * launch.Y + 2f * gravity * MathF.Max(0f, h))) / gravity;
            Vector2 land = WorldOrigin.ToWorld(from) + level * t;
            float depth = MobGoalie.Local(s.Field, 0, land).Depth;
            Check(depth > 0.6f * settings.ClearanceMeters && depth < settings.ClearanceMeters + 15f && s.Field.Contains(land),
                $"the punt comes down {depth:F1} m out, {(s.Field.Contains(land) ? "inside" : "outside")} the field");
        }
        finally { FreeKeeperScene(s); }
    }

    [Test("Soccer goalie: a hard shot reaching its hands is not caught")]
    private async Task SoccerKeeperFastShot()
    {
        KeeperScene s = await SoccerKeeperScene();
        try
        {
            float speed = s.Store.Soccer.Settings.KeeperCatchMax + 4f;
            Check(SoccerRollAtKeeper(s, speed, 14f, 1f) < 0, $"a shot at {speed} m/s was caught");
            Check(s.Store.Soccer.KeeperCatches == 0 && s.Body.CollisionLayer != 0, "the shot was held");
        }
        finally { FreeKeeperScene(s); }
    }

    [Test("Soccer goalie: the held ball can't be kicked, tackled or dribbled, gives the goalie's team the ball, and can't go out or score")]
    private async Task SoccerKeeperHeldBall()
    {
        KeeperScene s = await SoccerKeeperScene();
        try
        {
            Check(SoccerRollAtKeeper(s, 4f, 9f) >= 0, "a ball rolling at 4 m/s was not caught");
            SoccerMatch match = s.Store.Soccer;
            // The human, an opponent, right at the ball facing it: it kicks, then slides.
            s.Mobs.SelectHumanTeam(1);
            int human = SoccerDribble.IndexOf(s.Store, match.HumanId);
            Vector2 hands = MobGoalie.HoldPoint(s.Store, s.Goalie);
            s.Store.Position[human] = hands + s.Inward * 1.2f;
            float facing = MobBrain.HeadingTo(-s.Inward, 0f);
            s.Store.Heading[human] = facing;
            for (int n = 0; n < 120; n++)
            {
                match.KeeperHeld = 0f; // holding on for the test
                bool kick = n < 30, slide = n == 70;
                match.HumanInput = new SoccerHumanInput(Vector2.Zero, facing, 10f, kick, slide);
                s.Step();
                Check(s.Held && s.Body.CollisionLayer == 0, $"the held ball was taken at step {n}");
                Check(match.Dribbler == PumpkinKicks.NoHitter, $"{match.Dribbler} dribbles the held ball at step {n} (human {match.HumanId}, goalie {s.Store.Id[s.Goalie]})");
                Check(match.Possession.Team == 0, $"the goalie's team doesn't have the ball ({match.Possession.Team})");
                Check(match.Chaser[0] == PumpkinKicks.NoHitter && match.Chaser[1] == PumpkinKicks.NoHitter, "someone chases the held ball");
            }
            // Held over the goal line, it neither scores nor goes out.
            int scored = match.Score[0] + match.Score[1];
            s.Store.Position[s.Goalie] = MobGoalie.At(s.Field, 0, -0.5f, 0f) - s.Offset;
            s.Store.Heading[s.Goalie] = MobBrain.HeadingTo(-s.Inward, 0f);
            for (int n = 0; n < 60; n++)
                s.Pumpkins._PhysicsProcess(1f / 60f);
            Check(s.Held && MobGoalie.Local(s.Field, 0, WorldOrigin.ToWorld(s.Body.GlobalPosition)).Depth < 0f, "the held ball was not behind the line");
            Check(!match.Restart.Active && match.Score[0] + match.Score[1] == scored, "the held ball went out or scored");
        }
        finally { FreeKeeperScene(s); }
    }

    [Test("Soccer goalie: a stunned goalie drops the ball it holds")]
    private async Task SoccerKeeperStunnedDrops()
    {
        KeeperScene s = await SoccerKeeperScene();
        try
        {
            Check(SoccerRollAtKeeper(s, 4f, 9f) >= 0, "a ball rolling at 4 m/s was not caught");
            float up = s.Body.GlobalPosition.Y;
            s.Store.Action[s.Goalie] = MobAction.Stunned;
            s.Store.Left[s.Goalie] = 2f;
            s.Pumpkins._PhysicsProcess(1f / 60f);
            Check(!s.Held && s.Store.Soccer.Keeper == PumpkinKicks.NoHitter, "the stunned goalie still holds the ball");
            Check(s.Body.CollisionLayer != 0 && !s.Body.Freeze && s.Body.GlobalPosition.Y >= up - 0.01f, "the dropped ball doesn't fall from the hands");
        }
        finally { FreeKeeperScene(s); }
    }
}
