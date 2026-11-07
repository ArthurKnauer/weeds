using System;
using System.Threading.Tasks;
using Godot;

namespace Meadow.Tests;

// Physics-side tests (docs/soccer-polish.md, task 6): the real ball's rigid body against the players' bodies.
//
// Why the physics engine steps here, unlike in the goalie tests (which move the ball by hand): catching and the ball's
// stun come from the engine's contact (Pumpkins.OnContact, the ball's BodyEntered on a player's capsule), and where a
// header or a slide sends the ball only shows once it flies on under the engine, off the header's own capsule or the
// slider's body. So the Pumpkins node (the ball, its ground patch and the players' capsules are its children) stays in the
// physics space while the rest of the scene is disabled, and the test steps everything from the tree's physics_frame
// signal, which fires once per physics tick just before the engine steps: Pumpkins' frame step (the stuns of the last
// contacts, the balls' senses), the mobs' step (their events reach the ball), then Pumpkins' physics step (the players'
// capsules, rolling), as the game runs them at 60 FPS. Awaiting process frames between steps instead would not be
// deterministic (the physics ticks per process frame vary with the machine's load); this way every run takes the same
// ticks. Between runs the physics server is switched off, so the ball never moves unstepped.
public partial class TestRunner
{
    private sealed class PhysicsScene
    {
        public required Node Main;
        public required Mobs Mobs;
        public required Pumpkins Pumpkins;
        public required MobStore Store;
        public required PlayingField Field;
        public required RigidBody3D Body;
        public required Vector2 Offset;
        private Func<int, bool>? _tick;
        private int _ticks, _limit;
        private TaskCompletionSource<int>? _done;

        public static float Dt => 1f / Engine.PhysicsTicksPerSecond;
        public static float Level => PitchSurface.Current!.Level;
        public SoccerSettings Settings => Store.Soccer.Settings;
        public static float Gravity => (float)ProjectSettings.GetSetting("physics/3d/default_gravity");

        // One physics tick of the game (see the file's comment); the engine steps after this signal.
        public void OnPhysicsFrame()
        {
            if (_done == null || _done.Task.IsCompleted)
                return;
            bool over;
            try
            {
                Pumpkins._Process(Dt);
                Mobs._Process(Dt);
                Pumpkins._PhysicsProcess(Dt);
                over = _tick?.Invoke(_ticks) ?? false;
            }
            catch (Exception e)
            {
                PhysicsServer3D.SetActive(false);
                _done.SetException(e); // a failed check inside a tick fails the test (a signal would swallow it)
                return;
            }
            _ticks++;
            if (over || _ticks >= _limit)
            {
                PhysicsServer3D.SetActive(false); // the engine steps no more without us
                _done.SetResult(_ticks);
            }
        }

        /// <summary>Runs up to <paramref name="limit"/> ticks, <paramref name="tick"/> after each (its number; true stops); the ticks run.</summary>
        public Task<int> Run(int limit, Func<int, bool>? tick = null)
        {
            _tick = tick;
            _ticks = 0;
            _limit = limit;
            _done = new TaskCompletionSource<int>();
            PhysicsServer3D.SetActive(true);
            return _done.Task;
        }

        /// <summary>Scene position of the ball's centre <paramref name="height"/> m above the pitch at world XZ <paramref name="world"/>.</summary>
        public static Vector3 Above(Vector2 world, float height = PumpkinKicks.Radius) => WorldOrigin.ToScene(world.X, Level + height, world.Y);

        /// <summary>
        /// Puts the ball at <paramref name="at"/> (scene), lets one tick pass with it lying there, then sends it off at
        /// <paramref name="velocity"/>, rolling (spinning as it would on the ground) and nobody's. The tick places the
        /// players' capsules where they now stand first: one left where the scene's last frame had it could overlap the
        /// teleported ball and throw it.
        /// </summary>
        public async Task Send(Vector3 at, Vector3 velocity)
        {
            Body.Freeze = false;
            Body.GlobalPosition = at;
            Body.LinearVelocity = Body.AngularVelocity = Vector3.Zero;
            await Run(1);
            Body.GlobalPosition = at;
            Body.LinearVelocity = velocity;
            Body.AngularVelocity = Vector3.Up.Cross(velocity with { Y = 0f }) / PumpkinKicks.Radius;
            Body.Sleeping = false;
        }

        /// <summary>Mob <paramref name="i"/> standing at world XZ <paramref name="world"/>, facing <paramref name="facing"/>.</summary>
        public void Place(int i, Vector2 world, Vector2 facing)
        {
            Store.Position[i] = world - Offset;
            Store.Heading[i] = Store.TargetHeading[i] = MobBrain.HeadingTo(facing, 0f);
            Store.Velocity[i] = Store.Desired[i] = Vector2.Zero;
            Store.GroundHeight[i] = Level;
        }

        /// <summary>The ball's centre, world XZ.</summary>
        public Vector2 Ball => WorldOrigin.ToWorld(Body.GlobalPosition);

        /// <summary>A field player of team 1 (never the human's, team 0) standing at the centre spot, facing along the field.</summary>
        public int CentreNpc()
        {
            for (int i = 0; i < Store.Count; i++)
                if (Store.Role[i] >= 0 && Store.Goal[i] < 0 && SoccerTeams.TeamOf(Store.Kind[i]) == 1)
                {
                    Place(i, Field.Centre, Field.Along);
                    return i;
                }
            throw new Exception("no field player of team 1");
        }
    }

    // The match scene in open play, its processing off but for the ball's physics (above), the human on team 0, and every
    // field player at the far end (40 m and more from the centre spot, where the tests play), so nobody but the players a
    // test places reaches the ball within its seconds.
    private async Task<PhysicsScene> SoccerPhysicsScene()
    {
        Node main = GD.Load<PackedScene>("res://scenes/main.tscn").Instantiate();
        AddChild(main);
        var mobs = main.GetNode<Mobs>("Mobs");
        var pumpkins = main.GetNode<Pumpkins>("Mobs/Pumpkins");
        var goals = main.GetNode<Goals>("Goals");
        for (int n = 0; n < 12 && (pumpkins.Count == 0 || mobs.Store?.Count == 0); n++) await NextFrame();
        mobs.SelectHumanTeam(0);
        PhysicsServer3D.SetActive(false);
        pumpkins.ProcessMode = ProcessModeEnum.Always; // its bodies stay in the physics space; the test steps it
        pumpkins.SetProcess(false);
        pumpkins.SetPhysicsProcess(false);
        main.ProcessMode = ProcessModeEnum.Disabled;
        var scene = new PhysicsScene
        {
            Main = main, Mobs = mobs, Pumpkins = pumpkins, Store = mobs.Store!, Field = goals.Field!,
            Body = pumpkins.GetNode<RigidBody3D>("Pumpkin0"), Offset = (Vector2)WorldOrigin.Offset,
        };
        scene.Store.Soccer.Phase = SoccerPhase.Play;
        for (int j = 0; j < scene.Store.Count; j++)
            if (scene.Store.Role[j] >= 0 && scene.Store.Goal[j] < 0)
                scene.Place(j, scene.Field.At(0.92f, 0.1f + 0.04f * (j % 20)), -scene.Field.Along);
        GetTree().PhysicsFrame += scene.OnPhysicsFrame;
        return scene;
    }

    private void FreePhysicsScene(PhysicsScene scene)
    {
        GetTree().PhysicsFrame -= scene.OnPhysicsFrame;
        PhysicsServer3D.SetActive(true);
        RemoveChild(scene.Main);
        scene.Main.Free();
        Input.MouseMode = Input.MouseModeEnum.Visible;
    }

    [Test("Soccer physics: a ball at the feet still bouncing is not taken into a dribble; once it moves up and down slowly it is")]
    private static void SoccerBouncingBallNotTaken()
    {
        MobStore store = SoccerTeamsStore();
        store.Soccer.Phase = SoccerPhase.Play;
        int i = FieldPlayer(store, 1);
        store.Soccer.Chaser[1] = store.Id[i];
        store.Action[i] = MobAction.Chase;
        Vector2 forward = MobBrain.Forward(store.Heading[i]);
        var ball = new KickablePumpkin(7, store.Position[i] + forward * 1.2f, PumpkinState.Loose, LastHitter: 999) { Height = 0.1f, RiseSpeed = -4f };
        SoccerDribble.Update(store, true, ball, SoccerField, SoccerOffset);
        Check(store.Soccer.Dribbler == PumpkinKicks.NoHitter, "a ball falling at 4 m/s at the feet was taken: it bounces out of the dribble again");
        SoccerDribble.Update(store, true, ball with { RiseSpeed = 1f }, SoccerField, SoccerOffset);
        Check(store.Soccer.Dribbler == store.Id[i], "a ball at the feet rising at 1 m/s was not taken");
    }

    [Test("Soccer physics: a lob dropping just in front of a field player's feet, drifting away, is trapped on its first bounce and becomes its dribble, not bounced off out of reach")]
    private async Task SoccerPhysicsLobCushioned()
    {
        PhysicsScene s = await SoccerPhysicsScene();
        try
        {
            int i = s.CentreNpc();
            int id = s.Store.Id[i];
            Vector2 along = s.Field.Along;
            // Falling from 3 m it lands at about 7.7 m/s; keeping 75 % a bounce, it rose 1.7 m and drifted 2.4 m on, beyond the reach.
            await s.Send(PhysicsScene.Above(s.Field.Centre + along * 1.2f, 3f), new Vector3(along.X * 2f, 0f, along.Y * 2f));
            float highest = 0f;
            bool landed = false;
            int took = -1;
            await s.Run(180, n =>
            {
                float up = s.Body.GlobalPosition.Y - PumpkinKicks.Radius - PhysicsScene.Level;
                landed |= up < 0.1f;
                if (landed && took < 0)
                    highest = MathF.Max(highest, up);
                if (took < 0 && s.Store.Soccer.Dribbler == id)
                    took = n;
                return took >= 0 && n >= took + 30;
            });
            Check(highest < 0.4f, $"after landing the ball bounced {highest:F2} m up before it was taken");
            Check(took >= 0, "the lob dropping in front of the feet never became the player's dribble");
            Check(s.Store.Soccer.Dribbler == id, "the dribble was lost within half a second");
        }
        finally { FreePhysicsScene(s); }
    }

    [Test("Soccer physics: a ball coming gently at a field player's front, rolling or at its chest, is caught without a stun and becomes its dribble")]
    private async Task SoccerPhysicsCatch()
    {
        foreach (bool chest in new[] { false, true })
        {
            PhysicsScene s = await SoccerPhysicsScene();
            try
            {
                int i = s.CentreNpc();
                int id = s.Store.Id[i];
                // Faster than the ball's stun speed, so meeting the body without a catch would stun it.
                const float speed = 8f;
                Check(speed > s.Pumpkins.StunSpeed && speed < s.Settings.ControlSpeed, "the test's speed is not between the stun and the control speed");
                Vector2 along = s.Field.Along;
                // Rolling, the player (the ball's chaser) takes it into its dribble within its control reach, before it
                // meets the body; at its chest (too high to take) the ball meets the body first (Pumpkins.Catches), drops,
                // and is taken once it has stopped bouncing at the feet (SoccerDribble.Settled: about 3 s, the ball keeps
                // 75 % of its speed a bounce). Taken on the first bounce, it was lost again on the next (the bug this found).
                float distance = chest ? 5f : 8f, height = chest ? 1.3f : PumpkinKicks.Radius, rise = chest ? 3f : 0f;
                await s.Send(PhysicsScene.Above(s.Field.Centre + along * distance, height), new Vector3(-along.X * speed, rise, -along.Y * speed));
                int touches = s.Store.Soccer.SeenTouches, took = -1, touchedFirst = -1;
                bool stunned = false;
                await s.Run(360, n =>
                {
                    stunned |= s.Store.Action[i] == MobAction.Stunned;
                    if (touchedFirst < 0 && s.Store.Soccer.SeenTouches != touches)
                        touchedFirst = n;
                    if (took < 0 && s.Store.Soccer.Dribbler == id)
                        took = n;
                    if (took >= 0)
                    {
                        Vector2 at = s.Ball - (s.Store.Position[i] + s.Offset);
                        Check(s.Store.Soccer.Dribbler == id, $"{(chest ? "chest" : "rolling")}: the dribble was lost {n - took} ticks after the take "
                            + $"(ball {at.Length():F2} m off, {Mathf.RadToDeg(MobBrain.Forward(s.Store.Heading[i]).AngleTo(at)):F0}°, {s.Body.GlobalPosition.Y - PhysicsScene.Level:F2} m up, "
                            + $"{s.Store.Action[i]}, last hitter {s.Store.Soccer.DribbleHitter}, touches {s.Store.Soccer.SeenTouches})");
                    }
                    return stunned || (took >= 0 && n >= took + 30); // half a second of dribbling
                });
                string what = chest ? "a ball at the chest" : "a rolling ball";
                Check(!stunned, $"{what} at {speed} m/s in front stunned the player");
                Check(took >= 0, $"{what} never became the player's dribble");
                if (chest)
                {
                    Check(touchedFirst >= 0 && touchedFirst <= took, "the ball at the chest was taken without meeting the body: the catch was not tested");
                    // The catch traps it (Pumpkins.Trapped): it settles and becomes the dribble within a second, not after bouncing on.
                    Check(took - touchedFirst <= 60, $"the caught ball became the dribble {(took - touchedFirst) / 60f:F2} s after the catch");
                }
                Vector2 off = s.Ball - (s.Store.Position[i] + s.Offset);
                Check(off.Length() < s.Settings.ControlReach * s.Store.Scale[i] && off.Dot(MobBrain.Forward(s.Store.Heading[i])) > 0f,
                    $"{what}: half a second into the dribble the ball is {off.Length():F2} m off, not in front within the control reach");
            }
            finally { FreePhysicsScene(s); }
        }
    }

    [Test("Soccer physics: the same ball fast at a field player's front, or gentle at its back, stuns it")]
    private async Task SoccerPhysicsStuns()
    {
        // (what, where the ball comes from: the angle off the player's facing, how far, at what speed). Not from the side:
        // a player turns to the ball at 360°/s and takes a gentle one within its control reach once it is in its front
        // half, so a ball from the side is a race between the turn and the ball (and became a dribble at 110°, 1.6 m and
        // 9 m/s). From behind the ball meets the body well before a quarter turn; the test checks it was still behind.
        foreach ((string what, float degrees, float distance, float speed) in new[] { ("fast at its front", 0f, 8f, 16f), ("at its back", 180f, 2f, 8f) })
        {
            PhysicsScene s = await SoccerPhysicsScene();
            try
            {
                int i = s.CentreNpc();
                Vector2 from = s.Field.Along.Rotated(Mathf.DegToRad(degrees));
                await s.Send(PhysicsScene.Above(s.Field.Centre + from * distance), new Vector3(-from.X, 0f, -from.Y) * speed);
                int hits = 0;
                void OnHit(Vector3 _) => hits++;
                s.Pumpkins.SkeletonHit += OnHit;
                bool dribbled = false;
                float angle = float.NaN;
                await s.Run(90, n =>
                {
                    dribbled |= s.Store.Soccer.Dribbler == s.Store.Id[i];
                    if (s.Store.Action[i] != MobAction.Stunned)
                        angle = MathF.Abs(Mathf.RadToDeg(MobBrain.Forward(s.Store.Heading[i]).AngleTo(s.Ball - (s.Store.Position[i] + s.Offset))));
                    return s.Store.Action[i] == MobAction.Stunned;
                });
                s.Pumpkins.SkeletonHit -= OnHit;
                Check(s.Store.Action[i] == MobAction.Stunned && hits == 1 && !dribbled,
                    $"a ball {what} at {speed} m/s: stunned {s.Store.Action[i] == MobAction.Stunned}, {hits} hits, dribbled {dribbled} (the ball {angle:F0}° off its facing just before)");
                if (degrees > 0f)
                    Check(angle > 90f, $"a ball {what} met the player {angle:F0}° off its facing, in its front half: it turned first");
            }
            finally { FreePhysicsScene(s); }
        }
    }

    [Test("Soccer physics: a jumping NPC meets a lob with its head and the ball flies off to the header's aim")]
    private async Task SoccerPhysicsHeader()
    {
        PhysicsScene s = await SoccerPhysicsScene();
        try
        {
            int i = s.CentreNpc();
            SoccerSettings settings = s.Settings;
            float scale = s.Store.Scale[i];
            float top = MobBody.Of(s.Store, i, s.Mobs.KindSettings(s.Store.Kind[i]), s.Store.Position[i]).Top - PhysicsScene.Level;
            // A lob coming from 10 m in front at 9 m/s, its centre where the head will be at the jump's top as it arrives.
            float head = top - SoccerHeader.HeadBelowTop * scale + settings.JumpHeight * scale;
            const float distance = 10f, speed = 9f, from = 1.5f;
            float t = distance / speed, g = PhysicsScene.Gravity;
            float rise = (head - from + 0.5f * g * t * t) / t;
            Vector2 along = s.Field.Along;
            await s.Send(PhysicsScene.Above(s.Field.Centre + along * distance, from), new Vector3(-along.X * speed, rise, -along.Y * speed));
            MobEvent? header = null;
            Vector3 launch = Vector3.Zero, at = Vector3.Zero;
            void OnHappened(MobEvent e)
            {
                if (e.What != MobEventKind.Headed)
                    return;
                header = e;
                launch = s.Body.LinearVelocity; // Pumpkins launched it just before (it listens first)
                at = s.Body.GlobalPosition;
            }
            s.Mobs.Happened += OnHappened;
            bool jumped = false;
            int headed = -1;
            Vector3 after = Vector3.Zero;
            Vector2? landed = null;
            await s.Run(240, n =>
            {
                jumped |= SoccerHeader.Jumping(s.Store, i);
                if (header != null && headed < 0)
                    headed = n;
                if (headed >= 0 && n == headed + 6)
                    after = s.Body.LinearVelocity; // a tenth of a second on: not knocked off course by its own head
                // Where it first comes down after the header (its centre back at its radius above the ground).
                if (headed >= 0 && n > headed && s.Body.LinearVelocity.Y < 0f && s.Body.GlobalPosition.Y < PhysicsScene.Level + PumpkinKicks.Radius + 0.05f)
                    landed = s.Ball;
                return landed != null;
            });
            s.Mobs.Happened -= OnHappened;
            Check(jumped, "the NPC did not jump for the lob");
            Check(header is MobEvent e0 && e0.Mob == s.Store.Id[i], "the jumping NPC did not head the lob");
            MobEvent e = header!.Value;
            Vector2 aim = WorldOrigin.ToWorld(new Vector3(e.Aim.X, 0f, e.Aim.Y)), start = WorldOrigin.ToWorld(at);
            Vector2 way = (aim - start).Normalized();
            float off = MathF.Abs(Mathf.RadToDeg(way.AngleTo(new Vector2(launch.X, launch.Z))));
            Check(off < 1f && launch.Y > 0f, $"the header was launched {off:F1}° off its aim");
            float drift = MathF.Abs(Mathf.RadToDeg(way.AngleTo(new Vector2(after.X, after.Z))));
            Check(drift < 3f && new Vector2(after.X, after.Z).Length() > 0.8f * new Vector2(launch.X, launch.Z).Length(),
                $"a tenth of a second after the header the ball flies {drift:F1}° off its aim at {new Vector2(after.X, after.Z).Length():F1} m/s (launched at {new Vector2(launch.X, launch.Z).Length():F1}): knocked off course");
            Check(landed is Vector2, "the headed ball never came down within 4 s");
            float range = start.DistanceTo(aim), miss = landed!.Value.DistanceTo(aim);
            Check(miss < 1f + 0.1f * range, $"the headed ball came down {miss:F1} m from its aim {range:F1} m away");
        }
        finally { FreePhysicsScene(s); }
    }

    [Test("Soccer physics: a slide's foot knocks the real ball on along the slide")]
    private async Task SoccerPhysicsSlide()
    {
        PhysicsScene s = await SoccerPhysicsScene();
        try
        {
            int i = s.CentreNpc();
            Vector2 along = s.Field.Along;
            await s.Send(PhysicsScene.Above(s.Field.Centre + along * 2.5f), Vector3.Zero);
            s.Place(i, s.Field.Centre, along); // as it stood: the tick may have turned or moved it
            Check(SoccerSlide.Begin(s.Store, i, along), "the slide did not begin");
            int tackles = 0, hit = -1;
            Vector2 from = Vector2.Zero;
            void OnHappened(MobEvent e)
            {
                if (e.What == MobEventKind.TackledBall && e.Mob == s.Store.Id[i])
                    tackles++;
            }
            s.Mobs.Happened += OnHappened;
            await s.Run(90, n =>
            {
                if (tackles > 0 && hit < 0)
                {
                    hit = n;
                    from = s.Ball;
                }
                return hit >= 0 && n >= hit + 30;
            });
            s.Mobs.Happened -= OnHappened;
            Check(tackles == 1 && s.Store.Soccer.SlideBallHits == 1, $"{tackles} tackles of the ball, {s.Store.Soccer.SlideBallHits} counted");
            Vector2 moved = s.Ball - from;
            float off = MathF.Abs(Mathf.RadToDeg(along.AngleTo(moved)));
            // Knocked at SlideBallSpeed within ±SlideSpreadDegrees: half a second on it has gone well over 2 m that way.
            Check(moved.Length() > 2f && off < s.Settings.SlideSpreadDegrees + 3f,
                $"half a second after the tackle the ball went {moved.Length():F1} m, {off:F0}° off the slide");
            Check(s.Store.Action[i] != MobAction.Stunned, "the slider was stunned by the ball it knocked");
        }
        finally { FreePhysicsScene(s); }
    }

    // The human's kick on the real ball (gravity, the body's linear damping, the ground): the human stands at `fromU` of the
    // field facing along it, the ball at its feet, and the contact of a kick held `held` seconds at camera loft `loftDegrees`
    // is told to the ball as SoccerKick.Step tells it (so Pumpkins sets the speed cap and launches like in the game; the speed
    // is the human's charge, SoccerHuman's own is covered elsewhere). Returns where the ball first comes back to the ground
    // (m from where it left), its height and speed when it has flown `probe` m (NaN when it never got that far in the air)
    // and its launch speed.
    private static async Task<(float Landing, float HeightAtProbe, float SpeedAtProbe, float Launch)> FlyBall(PhysicsScene s, float fromU, float held, float loftDegrees, float probe)
    {
        SoccerMatch match = s.Store.Soccer;
        int h = SoccerDribble.IndexOf(s.Store, match.HumanId);
        Vector2 along = s.Field.Along, start = s.Field.At(fromU, 0.5f);
        for (int j = 0; j < s.Store.Count; j++)
            if (s.Store.Goal[j] >= 0)
                s.Place(j, s.Field.At(0.5f, 0.95f), along); // the goalies off the line of fire
        s.Place(h, start + s.Field.Across * 15f, along); // out of the way while the ball settles on the ground
        await s.Send(PhysicsScene.Above(start + along * 1.3f), Vector3.Zero);
        await s.Run(45);
        float rest = s.Body.GlobalPosition.Y, speed = SoccerPlay.ChargedSpeed(held, s.Settings), launched = 0f;
        Vector2 from = s.Ball;
        float landing = float.NaN, height = float.NaN, atSpeed = float.NaN;
        bool rose = false;
        var happened = (Action<MobEvent>?)typeof(Mobs).GetField("Happened", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(s.Mobs);
        await s.Run(60 * 10, n =>
        {
            float y = s.Body.GlobalPosition.Y;
            if (n == 0)
            {
                s.Place(h, start, along);
                happened!(MobEvent.Of(s.Store, h, MobEventKind.Kicked) with
                {
                    Pumpkin = 0, Mob = match.HumanId, Target = PumpkinKicks.NoHitter, Aim = start + along * 40f - s.Offset,
                    Kick = SoccerKickKind.Low, Speed = speed, LoftDegrees = loftDegrees,
                });
                return false;
            }
            if (n == 1)
                launched = s.Body.LinearVelocity.Length();
            float away = (s.Ball - from).Dot(along);
            if (float.IsNaN(height) && away >= probe)
            {
                height = y - rest;
                atSpeed = s.Body.LinearVelocity.Length();
            }
            rose |= y > rest + 0.3f;
            if (rose && y <= rest + 0.05f && s.Body.LinearVelocity.Y <= 0f)
            {
                landing = away;
                return true;
            }
            return false;
        });
        return (landing, height, atSpeed, launched);
    }

    [Test("Soccer physics: the real ball's flight: a full charge at its best loft goes about 3/4 of the field, the quickest charged kick scores from 25 m, strength grows smoothly between")]
    private async Task SoccerPhysicsKickRange()
    {
        PhysicsScene s = await SoccerPhysicsScene();
        try
        {
            SoccerSettings cfg = s.Settings;
            float full = SoccerPlay.ChargedSpeed(cfg.ChargeSeconds, cfg), longer = SoccerPlay.ChargedSpeed(cfg.ChargeSeconds + 2f, cfg);
            float quick = SoccerPlay.ChargedSpeed(cfg.TapPassSeconds, cfg), early = SoccerPlay.ChargedSpeed(0f, cfg);
            Check(MathF.Abs(full - cfg.MaxKickSpeed) < 1e-4f && MathF.Abs(longer - full) < 1e-4f, $"a full charge kicks at {full} m/s, not the strongest {cfg.MaxKickSpeed}");
            Check(MathF.Abs(quick - cfg.QuickKickSpeed) < 1e-4f && MathF.Abs(early - quick) < 1e-4f, $"the quickest charged kick is {quick} m/s, not {cfg.QuickKickSpeed}");
            float last = quick;
            for (float held = cfg.TapPassSeconds + 0.01f; held <= cfg.ChargeSeconds; held += 0.01f)
            {
                float v = SoccerPlay.ChargedSpeed(held, cfg);
                Check(v >= last - 1e-4f && v - last < 0.1f * (cfg.MaxKickSpeed - cfg.QuickKickSpeed), $"strength jumps from {last} to {v} m/s at {held:F2} s");
                last = v;
            }
            // The full charge at the best of the lofts the camera can give (0 to 50 degrees): the ball's first landing.
            float field = s.Field.Length, best = 0f, bestLoft = 0f;
            for (float loft = 34f; loft <= 50f; loft += 2f)
            {
                var (landing, _, _, launched) = await FlyBall(s, 0.04f, cfg.ChargeSeconds, loft, 1000f);
                Check(!float.IsNaN(landing), $"the full charge at {loft}° never came down");
                Check(MathF.Abs(launched - full) < 1f, $"the full charge left at {launched:F1} m/s, not {full}");
                if (landing > best)
                    (best, bestLoft) = (landing, loft);
            }
            Check(best > 0.70f * field && best < 0.80f * field,
                $"a full charge ({full} m/s) flew {best:F1} m at its best loft ({bestLoft}°), a field is {field:F0} m: not about 3/4");
            Check(bestLoft < 50f, $"the best loft ({bestLoft}°) is at the camera's limit");
            // The quickest charged kick, the camera level (loft + 20 degrees): at 25 m it is low enough to go in, and too fast to be caught.
            var shot = await FlyBall(s, 0.04f, cfg.TapPassSeconds + 1f / Engine.PhysicsTicksPerSecond, 20f, 25f);
            Check(!float.IsNaN(shot.HeightAtProbe) && shot.HeightAtProbe > 0.5f && shot.HeightAtProbe < GoalLayout.Height - 0.5f,
                $"the quick kick is {shot.HeightAtProbe:F2} m above the ground at 25 m (it must still be flying, not on the ground, and below the crossbar) ({GoalLayout.Height} m)");
            Check(shot.SpeedAtProbe > cfg.KeeperCatchMax, $"the quick kick arrives at {shot.SpeedAtProbe:F1} m/s, a goalie may catch it (under {cfg.KeeperCatchMax})");
            GD.Print($"    kick range: full {full} m/s lands {best:F1} m at {bestLoft}° (field {field:F0} m); quick {quick} m/s at 25 m: {shot.HeightAtProbe:F2} m high, {shot.SpeedAtProbe:F1} m/s");
        }
        finally { FreePhysicsScene(s); }
    }

    [Test("Soccer physics: a kick whose contact finds the ball out of reach leaves it where it lies and raises one air kick")]
    private async Task SoccerPhysicsAirKick()
    {
        PhysicsScene s = await SoccerPhysicsScene();
        try
        {
            SoccerMatch match = s.Store.Soccer;
            int h = SoccerDribble.IndexOf(s.Store, match.HumanId);
            Vector2 along = s.Field.Along;
            s.Place(h, s.Field.Centre, along);
            // The ball lies in front, beyond the kick's reach at the contact (KickReach, from the feet).
            float reach = MathF.Max(s.Settings.ControlReach, s.Settings.KickReach) * s.Store.Scale[h];
            await s.Send(PhysicsScene.Above(s.Field.Centre + along * (reach + 1.5f)), Vector3.Zero);
            await s.Run(30); // settled on the ground
            Vector3 lay = s.Body.GlobalPosition;
            int air = 0, kicked = 0, swings = 0;
            void OnAir(Vector3 _) => air++;
            void OnKicked(Vector3 _) => kicked++;
            void OnHappened(MobEvent e)
            {
                if (e.What == MobEventKind.Kicked && e.Mob == match.HumanId)
                    swings++;
            }
            s.Pumpkins.AirKicked += OnAir;
            s.Pumpkins.Kicked += OnKicked;
            s.Mobs.Happened += OnHappened;
            float heading = MobBrain.HeadingTo(along, 0f);
            // Held 0.3 s (a charged kick, not a tap's pass), released, and the swing played out.
            await s.Run(90, n =>
            {
                match.HumanInput = new SoccerHumanInput(Vector2.Zero, heading, 10f, n < 18, false);
                Check(s.Body.GlobalPosition.DistanceTo(lay) < 1e-3f, $"the ball moved {s.Body.GlobalPosition.DistanceTo(lay):F3} m at tick {n}");
                return false;
            });
            s.Pumpkins.AirKicked -= OnAir;
            s.Pumpkins.Kicked -= OnKicked;
            s.Mobs.Happened -= OnHappened;
            Check(swings == 1, $"the human's swing reached its contact {swings} times");
            Check(air == 1 && kicked == 0, $"{air} air kicks and {kicked} kicks of the ball out of reach");
            Check(s.Body.LinearVelocity.Length() < 0.05f, $"the ball out of reach moves at {s.Body.LinearVelocity.Length():F2} m/s");
        }
        finally { FreePhysicsScene(s); }
    }
}
