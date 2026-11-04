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
    /// Hop once on the spot, startled by a player jump nearby (<see cref="MobBrain"/>);
    /// <see cref="MobStore.Left"/> is the time to go (s), from <see cref="MobKindSettings.HopSeconds"/>.
    /// </summary>
    Startled,
    /// <summary>
    /// The skeleton copies the player standing within <see cref="MobKindSettings.MimicRadius"/>:
    /// it stands, turns to face the player (<see cref="MobStore.TargetHeading"/>) and
    /// squashes while the player crouches; <see cref="MobStore.Left"/> is the squash now
    /// (0 … <see cref="MobKindSettings.MimicSquash"/>, eased), not a time. The copied jump is
    /// the startle hop (<see cref="Startled"/>).
    /// </summary>
    Mimic,
    /// <summary>
    /// The zombie chases the player it saw (<see cref="MobBrain.SeesPlayer"/>): it turns toward
    /// the player and shambles after it at <see cref="MobKindSettings.ChaseSpeed"/>;
    /// <see cref="MobStore.Left"/> is the time (s) until it gives up (<see cref="Confused"/>).
    /// </summary>
    Chase,
    /// <summary>
    /// The zombie gave up its chase: it stands, spins slowly and wobbles;
    /// <see cref="MobStore.Left"/> is the time to go (s). From the give-up on it ignores the
    /// player for <see cref="MobKindSettings.IgnoreSeconds"/> (<see cref="MobStore.Cooldown"/>).
    /// </summary>
    Confused,
    /// <summary>
    /// The zombie reached the player (within <see cref="MobKindSettings.HugRadius"/>): it stands,
    /// faces the player and bumps against it until the player leaves; <see cref="MobStore.Left"/>
    /// is the time (s) into the current bump (<see cref="MobPose.Of"/>), not a time to go.
    /// </summary>
    Hug,
    /// <summary>
    /// The mummy walked into a boulder: a short backward tilt (the bonk, the first
    /// <see cref="MobKindSettings.BonkSeconds"/>), then it stands spinning and wobbling, then
    /// it turns to a new heading away from the boulder. <see cref="MobStore.Left"/> is the time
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
    /// The tree creeps towards the player while nobody watches it (<see cref="MobBrain.Watched"/>),
    /// within <see cref="MobKindSettings.CreepRadius"/>: it turns to face the player and moves
    /// straight at it at <see cref="MobKindSettings.CreepSpeed"/>, stopping
    /// <see cref="MobKindSettings.CreepStopDistance"/> away. Watched, it freezes (this action
    /// and any other). <see cref="MobStore.Left"/> is unused (0).
    /// </summary>
    Creep,
    /// <summary>
    /// The skeleton was hit by the player's attack (<see cref="MobSenses.Attack"/>): knocked back
    /// (<see cref="MobStore.Flight"/>) it lands and stands, doesn't turn, copy or wander, and shakes as if hit by electricity
    /// (<see cref="MobPose.ShockAt"/>, the rig's shock layer). <see cref="MobStore.Left"/> is the time
    /// to go (s), from <see cref="MobKindSettings.StunSeconds"/>; a new hit starts it again.
    /// </summary>
    Stunned,
    /// <summary>
    /// The skeleton the player landed on (<see cref="MobBrain.Stomped"/>), "squashed" by name only: it
    /// breaks apart, its head, torso, arms and legs flying off (<see cref="MobRig.Shatter"/>), no moves, no body for the collisions
    /// (<see cref="MobBody.Has"/>), deaf to everything (the stomp beats a stun; an attack, a jump or the
    /// player near do nothing). <see cref="MobStore.Left"/> is the time to go (s), from
    /// <see cref="MobKindSettings.SquashedSeconds"/>, down to 0; then it is <see cref="MobBrain.Gone"/> and the
    /// spawner removes it (<see cref="MobSpawning.Respawn"/>). It never draws another action.
    /// </summary>
    Squashed,
    /// <summary>
    /// The skeleton kicks a pumpkin at the player (<see cref="MobUtility"/> picks it,
    /// <see cref="MobBrain"/> runs it): it runs round to the far side of the pumpkin
    /// (<see cref="MobStore.KickSpot"/>, kept up to date by the planner) at
    /// <see cref="MobKindSettings.KickRunSpeed"/>, faces the player and plays the kick
    /// (<see cref="MobAct.Kick"/>, <see cref="MobStore.ActLeft"/> counting down), telling the
    /// contact (<see cref="MobEventKind.Kicked"/>). <see cref="MobStore.Cooldown"/> is the time left
    /// (s) to get there before it gives up, <see cref="MobStore.Left"/> unused (0). A hit or a
    /// stomp ends it as any other action; the player near doesn't turn it to copying.
    /// </summary>
    Kick,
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
    /// <summary>Who the mob is: its number among the mobs added since the last <see cref="Clear"/>, kept as the store reorders (a pumpkin's last kicker, <see cref="KickablePumpkin.LastHitter"/>).</summary>
    public readonly int[] Id;
    /// <summary>
    /// The step (XZ, m) each mob wants this frame, written by
    /// <see cref="MobBrain.Decide"/>; zero for a mob that isn't walking.
    /// </summary>
    public readonly Vector2[] Desired;
    /// <summary>
    /// Time (s) the mob still ignores the player: a zombie that gave up a chase doesn't
    /// chase or hug again until it has run out. The brain counts it down to 0 in every
    /// step that advances time; <see cref="Add"/> starts it at 0.
    /// </summary>
    public readonly float[] Cooldown;
    /// <summary>
    /// The XZ velocity (m/s) each mob moved at in the last step, written by the
    /// node after the world had its say (boulders, the step's length); the rig
    /// animates from it. <see cref="Add"/> starts it at zero.
    /// </summary>
    public readonly Vector2[] Velocity;
    /// <summary>
    /// Where in its kind's echo delay range (<see cref="MobKindSettings.EchoDelayMinSeconds"/> …
    /// <see cref="MobKindSettings.EchoDelayMaxSeconds"/>) the mob plays the player's moves: uniform in
    /// [0, 1), drawn once by <see cref="Add"/> from a copy of the mob's stream, so the
    /// stream itself (its kind, its actions) is the same as without it.
    /// </summary>
    public readonly float[] EchoDelay;
    /// <summary>
    /// A copying skeleton's own XZ velocity (m/s) from the player's inputs it plays
    /// (<see cref="MobBrain.Echo"/>), eased toward what they ask as the player's is;
    /// zero when it begins to copy. The brain's state, unlike <see cref="Velocity"/>.
    /// </summary>
    public readonly Vector2[] MimicVelocity;
    /// <summary>
    /// Where in its kind's mirror distance ranges a copying skeleton keeps to the player
    /// (<see cref="MobKindSettings.MimicNearMinMeters"/> …, <see cref="MobBrain.Echo"/>): x for the
    /// nearest, y for the farthest, each uniform in [0, 1), drawn once by <see cref="Add"/> after
    /// <see cref="EchoDelay"/> from the same copy of the mob's stream.
    /// </summary>
    public readonly Vector2[] MimicSpacing;
    /// <summary>
    /// The feet's lift (m) of a copying skeleton's jump or a struck one's flight, and the crouch
    /// before a jump (0 … 1, the anticipation), written by the brain; 0 for everyone else.
    /// </summary>
    public readonly float[] Lift;
    public readonly float[] Anticipation;
    /// <summary>
    /// A struck mob flying (m/s; x and z scene XZ, y up): knocked back, falling until it lands
    /// (<see cref="MobBrain"/>, a stunned skeleton's <see cref="Lift"/> follows it). Zero on the ground.
    /// </summary>
    public readonly Vector3[] Flight;
    /// <summary>The pumpkin a kicking skeleton goes for (<see cref="MobAction.Kick"/>): its id (<see cref="Pumpkins"/>), and where it lies (scene XZ).</summary>
    public readonly int[] KickPumpkin;
    /// <summary>The utility's scratch per ball (<see cref="MobUtility.Choose(MobStore, MobKindSettings[], in MobSenses)"/>), grown as more balls come.</summary>
    public int[] BallScratch = [];
    public readonly Vector2[] KickSpot;
    /// <summary>Whether its ball will be low enough for the foot when it meets it (<see cref="PumpkinKicks.LowAt"/>): set by the utility, the kick swings only then.</summary>
    public readonly bool[] KickReady;
    /// <summary>
    /// Where a kicking mob kicks its ball to (scene XZ, the utility's <see cref="MobUtility.Choose(MobStore, MobKindSettings[], in MobSenses)"/>):
    /// the player, a pass landing in front of another mob, or a punt; who that is
    /// (<see cref="KickAimMob"/>: <see cref="PumpkinKicks.PlayerHitter"/>, a mob's <see cref="Id"/>, or
    /// <see cref="PumpkinKicks.NoHitter"/> for a punt), and that mob's index when last found (a cache).
    /// </summary>
    public readonly Vector2[] KickAim;
    public readonly int[] KickAimMob;
    public readonly int[] KickAimIndex;
    /// <summary>The rig's springs and walk cycle (<see cref="MobRig"/>); <see cref="Add"/> starts them at rest.</summary>
    public readonly RigState[] Rig;
    /// <summary>
    /// The act a mirroring skeleton plays in front of the player (<see cref="MobActs"/>), picked by the
    /// brain; <see cref="MobAct.None"/> between acts and for everyone else.
    /// </summary>
    public readonly MobAct[] Act;
    /// <summary>
    /// The time (s) the act has left, or without one the gap before the next;
    /// <see cref="MobActs.NoGap"/> while the mob may not act (no gap drawn yet).
    /// </summary>
    public readonly float[] ActLeft;
    /// <summary>The act's whole length (s), drawn when it began: the rig plays it from <see cref="MobActs.TimeIn"/>.</summary>
    public readonly float[] ActLength;

    /// <summary>The stream of <see cref="SpawnRng"/>: negative, so no mob's spawn number shares it.</summary>
    public const int SpawnStream = -1;

    /// <summary>
    /// The spawner's random state (<see cref="MobSpawning"/>: where new mobs
    /// appear and which way they face), restarted with the mobs' streams by
    /// <see cref="Clear"/>.
    /// </summary>
    public uint SpawnRng;

    /// <summary>
    /// The teams the spawner added (<see cref="MobSpawning"/>) since the caller last emptied this:
    /// <see cref="Mobs"/> tells them (<see cref="Mobs.TeamSpawned"/>) and empties it every frame. It holds
    /// at most <see cref="Capacity"/> (a team has a mob at least), made that large at the start, so
    /// spawning never allocates; teams past that, never emptied, aren't kept.
    /// </summary>
    public readonly List<MobTeam> NewTeams;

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
        Id = new int[capacity];
        Desired = new Vector2[capacity];
        Cooldown = new float[capacity];
        Velocity = new Vector2[capacity];
        EchoDelay = new float[capacity];
        MimicVelocity = new Vector2[capacity];
        MimicSpacing = new Vector2[capacity];
        Lift = new float[capacity];
        Anticipation = new float[capacity];
        Flight = new Vector3[capacity];
        NewTeams = new List<MobTeam>(capacity);
        KickPumpkin = new int[capacity];
        KickSpot = new Vector2[capacity];
        KickReady = new bool[capacity];
        KickAim = new Vector2[capacity];
        KickAimMob = new int[capacity];
        KickAimIndex = new int[capacity];
        Rig = new RigState[capacity];
        Act = new MobAct[capacity];
        ActLeft = new float[capacity];
        ActLength = new float[capacity];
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
        Desired[i] = Vector2.Zero;
        Cooldown[i] = 0f;
        Velocity[i] = Vector2.Zero;
        uint delayRng = Rng[i] ^ 0x9e3779b9u;
        EchoDelay[i] = MobRandom.Next01(ref delayRng);
        MimicSpacing[i] = new Vector2(MobRandom.Next01(ref delayRng), MobRandom.Next01(ref delayRng));
        MimicVelocity[i] = Vector2.Zero;
        Lift[i] = 0f;
        Anticipation[i] = 0f;
        Flight[i] = Vector3.Zero;
        KickPumpkin[i] = -1;
        KickSpot[i] = Vector2.Zero;
        KickReady[i] = false;
        KickAim[i] = Vector2.Zero;
        KickAimMob[i] = PumpkinKicks.NoHitter;
        KickAimIndex[i] = -1;
        Rig[i] = default;
        Act[i] = MobAct.None;
        ActLeft[i] = MobActs.NoGap;
        ActLength[i] = 0f;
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
        Velocity[i] = Velocity[last];
        EchoDelay[i] = EchoDelay[last];
        MimicSpacing[i] = MimicSpacing[last];
        MimicVelocity[i] = MimicVelocity[last];
        Lift[i] = Lift[last];
        Anticipation[i] = Anticipation[last];
        Flight[i] = Flight[last];
        KickPumpkin[i] = KickPumpkin[last];
        KickSpot[i] = KickSpot[last];
        KickReady[i] = KickReady[last];
        KickAim[i] = KickAim[last];
        KickAimMob[i] = KickAimMob[last];
        KickAimIndex[i] = KickAimIndex[last];
        Rig[i] = Rig[last];
        Act[i] = Act[last];
        ActLeft[i] = ActLeft[last];
        ActLength[i] = ActLength[last];
    }

    /// <summary>Removes every mob and starts the random streams (the spawner's too) again from <paramref name="seed"/>.</summary>
    public void Clear(int seed)
    {
        Count = 0;
        Seed = seed;
        _spawned = 0;
        NextTeam = 0;
        NewTeams.Clear();
        SpawnRng = MobRandom.Seed(seed, SpawnStream);
    }
}

/// <summary>A team the spawner added: its kind, centre (scene XZ) and the radius (m) its mobs are spread over.</summary>
public readonly record struct MobTeam(MobKind Kind, Vector2 Centre, float Spread);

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
