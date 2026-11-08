using System;
using System.Collections.Generic;
using Godot;

namespace Meadow;

/// <summary>What a mob is doing (<see cref="MobBrain"/>).</summary>
public enum MobAction : byte
{
    /// <summary>Walk along the heading; <see cref="MobStore.Left"/> is the distance to go (m).</summary>
    Walk,
    /// <summary>Turn toward <see cref="MobStore.TargetHeading"/> at the turn rate; <see cref="MobStore.Left"/> is unused (0).</summary>
    Turn,
    /// <summary>Stand still; <see cref="MobStore.Left"/> is the time to go (s).</summary>
    Wait,
    /// <summary>
    /// Hop once on the spot, startled by a player jump nearby (<see cref="MobBrain"/>; the mummy);
    /// <see cref="MobStore.Left"/> is the time to go (s), from <see cref="MobKindSettings.HopSeconds"/>.
    /// </summary>
    Startled,
    /// <summary>
    /// The mummy walked into a boulder: a short backward tilt (the bonk, the first
    /// <see cref="MobKindSettings.BonkSeconds"/>), then it stands spinning and wobbling, then
    /// it turns to a new heading away from what stopped it. <see cref="MobStore.Left"/> is the time
    /// (s) since the bonk and <see cref="MobStore.Cooldown"/> the time to go (both counted, so
    /// the pose knows where it is); <see cref="MobStore.TargetHeading"/> keeps the heading it
    /// bonked on.
    /// </summary>
    Dizzy,
    /// <summary>
    /// The mummy naps lying flat on its back, standing still; <see cref="MobStore.Left"/> is the
    /// time (s) since it lay down and <see cref="MobStore.Cooldown"/> the time to go. The player
    /// coming within <see cref="MobKindSettings.WakeRadius"/> wakes it (<see cref="Woken"/>); a
    /// jump farther off doesn't.
    /// </summary>
    Nap,
    /// <summary>
    /// The mummy was woken from its nap by the player close by: it jumps up (a hop that also
    /// stands it up) and turns away from the player (<see cref="MobStore.TargetHeading"/>), then
    /// walks off that way. <see cref="MobStore.Left"/> is the time to go (s), from
    /// <see cref="MobKindSettings.WakeSeconds"/>.
    /// </summary>
    Woken,
    /// <summary>
    /// The skeleton was hit by the player's attack (<see cref="MobSenses.Attack"/>): knocked back
    /// (<see cref="MobStore.Flight"/>) it lands and stands, doesn't turn, play or wander, and shakes as if hit by electricity
    /// (<see cref="MobPose.ShockAt"/>, the rig's shock layer). <see cref="MobStore.Left"/> is the time
    /// to go (s), from <see cref="MobKindSettings.StunSeconds"/>; a new hit starts it again.
    /// </summary>
    Stunned,
    /// <summary>
    /// A goalie clears the ball in its zone (<see cref="MobGoalie.Clear"/>): it runs at it (its run kept in the zone)
    /// and, once near, plans a pass to a free defender or midfielder or a long lob upfield (<see cref="SoccerPlay.Clearance"/>)
    /// and kicks it on the run (<see cref="SoccerKick"/>). <see cref="MobStore.KickPumpkin"/> is the ball, <see cref="MobStore.Left"/> unused (0).
    /// </summary>
    Clear,
    /// <summary>
    /// A skeleton or zombie strayed beyond the playing field: walk back until safely inside,
    /// before playing ball again. Hits still interrupt it.
    /// </summary>
    Return,
    /// <summary>
    /// A goalie (<see cref="MobStore.Goal"/>) keeps its box in front of its goal (<see cref="MobGoalie"/>):
    /// it steps into the way of the ball coming at the goal, and jumps at one coming in high. A ball in
    /// its zone it clears (<see cref="Clear"/>). <see cref="MobStore.Left"/> unused (0).
    /// </summary>
    Guard,
    /// <summary>
    /// A field player in its team's shape (<see cref="SoccerTeams"/>, docs/soccer.md): it goes to its spot
    /// (<see cref="MobStore.Spot"/>: home, kick-off, pressing, or where a ball in the air comes down), forwards,
    /// sideways or backwards as it faces the ball (<see cref="SoccerTeams.Move"/>). <see cref="MobStore.Left"/> is 1
    /// while it stands settled on its spot, else 0.
    /// </summary>
    Play,
    /// <summary>A ground burst followed by getting up; Left is elapsed seconds.</summary>
    Slide,
    /// <summary>
    /// Its team's chaser runs to meet the ball (<see cref="SoccerDribble.Chase"/>: where it gets to it first, a flying one
    /// where it comes down), facing it; reaching it, low and in front, it becomes the dribbler (<see cref="SoccerTeams"/>).
    /// <see cref="MobStore.Left"/> unused (0).
    /// </summary>
    Chase,
    /// <summary>
    /// The dribbler runs with the ball (<see cref="SoccerDribble.Dribble"/>): touches it on, decides (<see cref="SoccerPlay.Decide"/>),
    /// passes and shoots on the run (<see cref="SoccerKick"/>). <see cref="MobStore.Left"/> unused (0).
    /// </summary>
    Dribble,
}

/// <summary>
/// The wandering mobs as data: one array per field, indexed by mob, sized to
/// <see cref="Capacity"/> once and reused, so stepping them allocates nothing
/// (docs/mobs.md, *Data layout*). There is no object per mob: plain functions
/// (<see cref="MobBrain"/>) loop over the first <see cref="Count"/> entries.
/// <see cref="RemoveAt"/> moves the last mob into the freed slot, so the
/// arrays stay dense and a mob's index can change.
///
/// Positions are scene XZ (<see cref="Vector2.Y"/> is Z). The heading is an
/// angle about +Y in (−π, π]: heading 0 faces +Z, the mesh's front, and
/// heading h faces (sin h, cos h), as <c>new Basis(Vector3.Up, h)</c> turns +Z.
///
/// Each mob draws from its own random stream (<see cref="Rng"/>, one
/// <c>uint</c> of <see cref="MobRandom"/> state), seeded from <see cref="Seed"/>
/// and the mob's spawn number, so a mob's choices don't depend on the others
/// and a respawn in a freed slot doesn't repeat the previous mob's. The
/// spawner (<see cref="MobSpawning"/>) draws where mobs appear from one more
/// stream, <see cref="SpawnRng"/>, which no spawn number reaches, and each
/// mob's <see cref="Kind"/> from the mob's own stream.
/// </summary>
public sealed class MobStore
{
    public int Capacity { get; }
    /// <summary>The mobs in use: entries 0 … Count − 1 of every array.</summary>
    public int Count { get; private set; }
    public int Seed { get; private set; }

    /// <summary>Feet position in scene XZ (m).</summary>
    public readonly Vector2[] Position;
    /// <summary>
    /// Height of the ground under the feet (scene Y, m), the node's to fill:
    /// the brain and the spawner leave it alone, and <see cref="Add"/> starts it at 0.
    /// Kept here, not in the node, so it moves with its mob when <see cref="RemoveAt"/>
    /// reorders the slots (far mobs keep it between their staggered height lookups).
    /// </summary>
    public readonly float[] GroundHeight;
    /// <summary>What each mob is; set by <see cref="Add"/> (the spawner draws it from the mob's stream).</summary>
    public readonly MobKind[] Kind;
    /// <summary>Facing, radians about +Y; 0 faces +Z.</summary>
    public readonly float[] Heading;
    public readonly MobAction[] Action;
    /// <summary>
    /// What the current action has left: metres for a walk, seconds for a wait, a hop or a chase,
    /// 0 for a turn (a few actions keep something else here: see <see cref="MobAction"/>).
    /// </summary>
    public readonly float[] Left;
    /// <summary>The heading a turn ends at; the current heading for the other actions.</summary>
    public readonly float[] TargetHeading;
    /// <summary>Each mob's random state (<see cref="MobRandom"/>).</summary>
    public readonly uint[] Rng;
    /// <summary>
    /// A goalie's hesitation for the shot it guards against (<see cref="MobGoalie.Sway"/>): the ball's id (−1 none), the
    /// sway's phase (rad), its rate (cycles per second of the ball's flight left) and its width (m), drawn from <see cref="Rng"/> once per shot.
    /// </summary>
    public readonly int[] SwayBall;
    /// <inheritdoc cref="SwayBall"/>
    public readonly Vector3[] Sway;
    /// <summary>Who the mob is: its number among the mobs added since the last <see cref="Clear"/>, kept as the store reorders (a pumpkin's last kicker, <see cref="KickablePumpkin.LastHitter"/>).</summary>
    public readonly int[] Id;
    /// <summary>
    /// The step (XZ, m) each mob wants this frame, written by
    /// <see cref="MobBrain.Decide"/>; zero for a mob that isn't walking.
    /// </summary>
    public readonly Vector2[] Desired;
    /// <summary>
    /// A second timer (s) some actions keep (a nap's or a dizzy spell's time to go; a field player that lost
    /// the ball can't take it again until it runs out, <see cref="SoccerSettings.RegainSeconds"/>). The brain counts it down to 0 in every step that advances time;
    /// <see cref="Add"/> starts it at 0.
    /// </summary>
    public readonly float[] Cooldown;
    /// <summary>Tackle cooldown and post-stun immunity (seconds), independent of ball-control cooldown.</summary>
    public readonly float[] SlideCooldown, SlideImmune;
    /// <summary>The ball already struck by this slide; prevents repeated hits.</summary>
    public readonly int[] SlideBall;
    /// <summary>Seconds into a jump (0 on the ground), until it may jump again, and whether this jump headed the ball (<see cref="SoccerHeader"/>).</summary>
    public readonly float[] Jump, JumpCooldown;
    public readonly bool[] JumpHeaded;
    /// <summary>
    /// The XZ velocity (m/s) each mob moved at in the last step, written by the
    /// node after the world had its say (boulders, the step's length); the rig
    /// animates from it. <see cref="Add"/> starts it at zero.
    /// </summary>
    public readonly Vector2[] Velocity;
    /// <summary>
    /// A fixed number per mob, uniform in [0, 1), drawn once by <see cref="Add"/> from a copy of the mob's
    /// stream, so the stream itself (its kind, its actions) is the same as without it: it offsets the clock
    /// of its rig's shock (<see cref="RigDrive.ShockSeed"/>), so mobs stunned together don't shake in step.
    /// </summary>
    public readonly float[] ShockSeed;
    /// <summary>The feet's lift (m) of a struck mob's flight or a goalie's jump, written by the brain; 0 on the ground.</summary>
    public readonly float[] Lift;
    /// <summary>
    /// A struck mob flying (m/s; x and z scene XZ, y up): knocked back, falling until it lands
    /// (<see cref="MobBrain"/>, a stunned skeleton's <see cref="Lift"/> follows it). Zero on the ground.
    /// </summary>
    public readonly Vector3[] Flight;
    /// <summary>The ball a goalie clears (<see cref="MobAction.Clear"/>): its id (<see cref="Pumpkins"/>).</summary>
    public readonly int[] KickPumpkin;
    /// <summary>
    /// A planned kick on the run (<see cref="SoccerKick"/>; <see cref="SoccerKickKind.None"/>: none): how, where to
    /// (scene XZ, with the kicker's aim error), at what launch speed (m/s), to whom (<see cref="KickAimMob"/>: a mob's
    /// <see cref="Id"/>, or <see cref="PumpkinKicks.NoHitter"/>), the seconds charged so far (<see cref="Charge"/>, from 0)
    /// and the wind-up it needs (<see cref="ChargeLength"/>).
    /// </summary>
    public readonly SoccerKickKind[] KickKind;
    public readonly Vector2[] KickAim;
    public readonly float[] KickSpeed;
    /// <summary>Human camera launch angle; -1 selects the NPC low/lob calculation.</summary>
    public readonly float[] KickAngle;
    /// <summary>Locked timed shot height in scene/world Y; null for ordinary kicks and passes.</summary>
    public readonly float?[] KickTargetHeight;
    public readonly int[] KickAimMob;
    /// <summary>
    /// A planned shot an NPC may re-aim at the contact (<see cref="SoccerKickPlan.Shot"/>): its aim error (radians; the
    /// re-picked aim is turned by it as the first was), and whether the kick is one.
    /// </summary>
    public readonly float[] KickError;
    public readonly bool[] KickShot;
    public readonly bool[] KickSafePass;
    public readonly float[] Charge;
    public readonly float[] ChargeLength;
    /// <summary>Each mob's own ways as a field player (<see cref="SoccerStats"/>), drawn by <see cref="Add"/> from a copy of its stream.</summary>
    public readonly SoccerStats[] Stats;
    /// <summary>The rig's springs and walk cycle (<see cref="MobRig"/>); <see cref="Add"/> starts them at rest.</summary>
    public readonly RigState[] Rig;
    /// <summary>
    /// A kicking mob's leg swing (<see cref="SoccerKick"/>): the time (s) it has left, 0 while it doesn't
    /// swing (<see cref="MobBrain.Swinging"/>), and its whole length (s), set when it began: the rig plays it
    /// from <see cref="MobBrain.SwingTime"/>. Any action begun ends it.
    /// </summary>
    public readonly float[] SwingLeft;
    public readonly float[] SwingLength;
    /// <summary>The mob's size against its kind's (1; a goalie <see cref="MobGoalie.Scale"/>): drawn, body and kick reach.</summary>
    public readonly float[] Scale;
    /// <summary>Which goal the mob keeps (<see cref="MobGoalie"/>: 0 the one ahead, 1 behind), or −1: a field player.</summary>
    public readonly int[] Goal;
    /// <summary>
    /// A field player's role in its team, for good (<see cref="SoccerRole"/>; from 10 on a second player of role
    /// <c>Role % 10</c>), set by the spawner (<see cref="MobSpawning.FillField"/>); −1: none (a goalie, a mummy, a mob off the field).
    /// </summary>
    public readonly int[] Role;
    /// <summary>Where a field player goes (world XZ, <see cref="MobAction.Play"/>): kept up to date by the team brain (<see cref="SoccerTeams"/>).</summary>
    public readonly Vector2[] Spot;
    /// <summary>What each player does after the last goal (<see cref="SoccerCelebration"/>): jumping jacks, its head hung, or nothing.</summary>
    public readonly Celebration[] Celebration;
    /// <summary>The match the field players play (<see cref="SoccerTeams"/>), started anew by <see cref="Clear"/>.</summary>
    public readonly SoccerMatch Soccer = new();

    /// <summary>The stream of <see cref="SpawnRng"/>: negative, so no mob's spawn number shares it.</summary>
    public const int SpawnStream = -1;

    /// <summary>
    /// The spawner's random state (<see cref="MobSpawning"/>: where new mobs
    /// appear and which way they face), restarted with the mobs' streams by
    /// <see cref="Clear"/>.
    /// </summary>
    public uint SpawnRng;

    /// <summary>The size of the team the spawner adds next (<see cref="MobSpawning"/>); 0: not drawn yet. Kept until it fits.</summary>
    public int NextTeam;

    // Mobs added since the last Clear: each one's random stream.
    private int _spawned;

    public MobStore(int capacity, int seed)
    {
        if (capacity < 0)
            throw new ArgumentOutOfRangeException(nameof(capacity), capacity, "a store holds zero mobs or more");
        Capacity = capacity;
        Seed = seed;
        Position = new Vector2[capacity];
        GroundHeight = new float[capacity];
        Kind = new MobKind[capacity];
        Heading = new float[capacity];
        Action = new MobAction[capacity];
        Left = new float[capacity];
        TargetHeading = new float[capacity];
        Rng = new uint[capacity];
        SwayBall = new int[capacity];
        Sway = new Vector3[capacity];
        Id = new int[capacity];
        Desired = new Vector2[capacity];
        Cooldown = new float[capacity];
        SlideCooldown = new float[capacity];
        SlideImmune = new float[capacity];
        SlideBall = new int[capacity];
        Jump = new float[capacity];
        JumpCooldown = new float[capacity];
        JumpHeaded = new bool[capacity];
        Velocity = new Vector2[capacity];
        ShockSeed = new float[capacity];
        Lift = new float[capacity];
        Flight = new Vector3[capacity];
        KickPumpkin = new int[capacity];
        KickKind = new SoccerKickKind[capacity];
        KickAim = new Vector2[capacity];
        KickSpeed = new float[capacity];
        KickAngle = new float[capacity];
        KickTargetHeight = new float?[capacity];
        KickAimMob = new int[capacity];
        KickError = new float[capacity];
        KickShot = new bool[capacity];
        KickSafePass = new bool[capacity];
        Charge = new float[capacity];
        ChargeLength = new float[capacity];
        Stats = new SoccerStats[capacity];
        Rig = new RigState[capacity];
        SwingLeft = new float[capacity];
        SwingLength = new float[capacity];
        Scale = new float[capacity];
        Goal = new int[capacity];
        Role = new int[capacity];
        Spot = new Vector2[capacity];
        Celebration = new Celebration[capacity];
        SpawnRng = MobRandom.Seed(seed, SpawnStream);
    }

    /// <summary>
    /// Adds a <paramref name="kind"/> at <paramref name="position"/> facing <paramref name="heading"/>
    /// and returns its index. It starts with a finished wait, so it draws its
    /// first action on the next <see cref="MobBrain.Decide"/> that advances time.
    /// </summary>
    public int Add(Vector2 position, float heading, MobKind kind = MobKind.Skeleton)
    {
        if (Count == Capacity)
            throw new InvalidOperationException($"the mob store is full ({Capacity})");
        int i = Count++;
        heading = MobBrain.WrapAngle(heading);
        Position[i] = position;
        GroundHeight[i] = 0f;
        Kind[i] = kind;
        Heading[i] = heading;
        Action[i] = MobAction.Wait;
        Left[i] = 0f;
        TargetHeading[i] = heading;
        Id[i] = _spawned;
        Rng[i] = MobRandom.Seed(Seed, _spawned++);
        SwayBall[i] = -1;
        Sway[i] = Vector3.Zero;
        Desired[i] = Vector2.Zero;
        Cooldown[i] = 0f;
        SlideCooldown[i] = SlideImmune[i] = 0f;
        SlideBall[i] = int.MinValue;
        Jump[i] = JumpCooldown[i] = 0f;
        JumpHeaded[i] = false;
        Velocity[i] = Vector2.Zero;
        uint seedRng = Rng[i] ^ 0x9e3779b9u;
        ShockSeed[i] = MobRandom.Next01(ref seedRng);
        Lift[i] = 0f;
        Flight[i] = Vector3.Zero;
        KickPumpkin[i] = -1;
        KickKind[i] = SoccerKickKind.None;
        KickAim[i] = Vector2.Zero;
        KickSpeed[i] = 0f;
        KickAngle[i] = -1f;
        KickTargetHeight[i] = null;
        KickAimMob[i] = PumpkinKicks.NoHitter;
        KickError[i] = 0f;
        KickShot[i] = false;
        KickSafePass[i] = false;
        Charge[i] = 0f;
        ChargeLength[i] = 0f;
        Stats[i] = SoccerStats.Draw(Rng[i]);
        Rig[i] = default;
        SwingLeft[i] = 0f;
        SwingLength[i] = 0f;
        Scale[i] = 1f;
        Goal[i] = -1;
        Role[i] = -1;
        Spot[i] = Vector2.Zero;
        Celebration[i] = default;
        return i;
    }

    /// <summary>Removes mob <paramref name="i"/>: the last mob moves into its slot, with all its state.</summary>
    public void RemoveAt(int i)
    {
        if ((uint)i >= (uint)Count)
            throw new ArgumentOutOfRangeException(nameof(i), i, $"no mob {i} of {Count}");
        int last = --Count;
        if (i == last)
            return;
        Position[i] = Position[last];
        GroundHeight[i] = GroundHeight[last];
        Kind[i] = Kind[last];
        Heading[i] = Heading[last];
        Action[i] = Action[last];
        Left[i] = Left[last];
        TargetHeading[i] = TargetHeading[last];
        Rng[i] = Rng[last];
        Id[i] = Id[last];
        Desired[i] = Desired[last];
        Cooldown[i] = Cooldown[last];
        SlideCooldown[i] = SlideCooldown[last];
        SlideImmune[i] = SlideImmune[last];
        SlideBall[i] = SlideBall[last];
        Jump[i] = Jump[last];
        JumpCooldown[i] = JumpCooldown[last];
        JumpHeaded[i] = JumpHeaded[last];
        Velocity[i] = Velocity[last];
        ShockSeed[i] = ShockSeed[last];
        Lift[i] = Lift[last];
        Flight[i] = Flight[last];
        KickPumpkin[i] = KickPumpkin[last];
        KickKind[i] = KickKind[last];
        KickAim[i] = KickAim[last];
        KickSpeed[i] = KickSpeed[last];
        KickAngle[i] = KickAngle[last];
        KickTargetHeight[i] = KickTargetHeight[last];
        KickAimMob[i] = KickAimMob[last];
        KickError[i] = KickError[last];
        KickShot[i] = KickShot[last];
        KickSafePass[i] = KickSafePass[last];
        Charge[i] = Charge[last];
        ChargeLength[i] = ChargeLength[last];
        Stats[i] = Stats[last];
        Rig[i] = Rig[last];
        SwingLeft[i] = SwingLeft[last];
        SwingLength[i] = SwingLength[last];
        Scale[i] = Scale[last];
        Goal[i] = Goal[last];
        Role[i] = Role[last];
        Spot[i] = Spot[last];
        Celebration[i] = Celebration[last];
        SwayBall[i] = SwayBall[last];
        Sway[i] = Sway[last];
    }

    /// <summary>Removes every mob and starts the random streams (the spawner's too) again from <paramref name="seed"/>.</summary>
    public void Clear(int seed)
    {
        Count = 0;
        Seed = seed;
        _spawned = 0;
        NextTeam = 0;
        SpawnRng = MobRandom.Seed(seed, SpawnStream);
        Soccer.Reset();
    }
}

/// <summary>
/// A small random generator on one <c>uint</c> of state, kept in an array per
/// mob (<see cref="MobStore.Rng"/>) instead of a <see cref="System.Random"/>
/// object: a PCG step (LCG plus the RXS-M-XS output permutation; O'Neill 2014,
/// as in Jarzynski and Olano's "pcg_hash"). Any state, 0 included, is valid.
/// </summary>
public static class MobRandom
{
    /// <summary>The next 32 random bits.</summary>
    public static uint Next(ref uint state)
    {
        unchecked
        {
            state = state * 747796405u + 2891336453u;
            uint word = ((state >> (int)((state >> 28) + 4u)) ^ state) * 277803737u;
            return (word >> 22) ^ word;
        }
    }

    /// <summary>Uniform in [0, 1).</summary>
    public static float Next01(ref uint state) => (Next(ref state) >> 8) * (1f / 16777216f);

    /// <summary>Uniform in [<paramref name="from"/>, <paramref name="to"/>).</summary>
    public static float Range(ref uint state, float from, float to) => from + (to - from) * Next01(ref state);

    /// <summary>
    /// A start state for stream <paramref name="stream"/> of <paramref name="seed"/>:
    /// a bijective hash, so the streams of one seed all start at different
    /// states, and neighbouring streams far apart on the generator's cycle.
    /// </summary>
    public static uint Seed(int seed, int stream)
    {
        unchecked
        {
            uint state = (uint)seed * 2654435761u ^ (uint)stream * 2246822519u;
            return Next(ref state);
        }
    }
}
