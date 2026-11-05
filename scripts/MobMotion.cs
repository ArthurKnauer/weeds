using System;
using System.Collections.Generic;
using Godot;

namespace Meadow;

/// <summary>
/// Moves the mobs each frame (docs/mobs.md, *Near/far movement*; the collisions from
/// docs/spooky-mobs.md, task 18): the brain decides (<see cref="MobBrain.Decide(MobStore, MobKindSettings[], in MobSenses, float)"/>),
/// then each mob takes its wanted step as far as the world lets it. Within
/// <see cref="MobMotionSettings.NearRadius"/> of the player a mob slides along the boulders
/// (<see cref="IObstacles"/>) and stands on <c>ground</c> (the boulders' node, so it
/// climbs low ones); the near mobs of the kinds that collide then push each other
/// apart and out of the player (<see cref="MobCollision"/>), and only then does
/// <see cref="MobBrain.Resolve(MobStore, int, Vector2, MobKindSettings)"/> take where each
/// ended up, so a walk that another mob stops ends like one a boulder stops. Farther
/// away a mob moves freely and looks up the <c>terrain</c> height only, every
/// <see cref="MobMotionSettings.FarUpdateInterval"/> frames in staggered groups. Near or far, a mob of a kind
/// that keeps off the pitch (<see cref="MobKinds.KeepsOffPitch"/>, the mummy) finds walls round the field
/// (<see cref="PitchWall"/>, <see cref="PitchOuterWall"/>): a step across one is blocked and it turns away
/// (<see cref="MobBrain.HitWall"/>).
///
/// No nodes: the world comes in as interfaces, so the tests drive it with flat ground
/// and fake walls. <see cref="Mobs"/> owns one and passes its settings through.
/// </summary>
public sealed class MobMotion(IGround ground, IObstacles obstacles, IGround terrain, MobMotionSettings? settings = null)
{
    /// <summary>The radii and intervals, read every step (<see cref="Mobs"/> passes its exports through to them).</summary>
    public MobMotionSettings Settings { get; } = settings ?? new MobMotionSettings();

    /// <summary>
    /// The walls round the pitch for the kinds that keep off it (<see cref="MobKinds.KeepsOffPitch"/>, docs/soccer.md):
    /// the field widened by <see cref="PitchWall"/> m, which they never step into, and widened by
    /// <see cref="PitchOuterWall"/> m, which they never step out of, so they stay round the pitch (their spawn
    /// band, <see cref="MobSpawnSettings.FieldOutsideFrom"/>, lies between). A mob already on the wrong side of
    /// one moves freely, so it walks out again.
    /// </summary>
    public const float PitchWall = 2f, PitchOuterWall = 40f;

    /// <summary>The bodies of this frame's near colliding mobs, as they ended up.</summary>
    public MobCollision Collision { get; } = new();

    private ulong _frame;
    /// <summary>Where each near mob got to, then where the collisions pushed it (by store index; this frame's only).</summary>
    private Vector2[] _moved = [], _previous = [];

    /// <summary>
    /// Advances every mob by <paramref name="dt"/> (above 0): decides, moves, collides and
    /// resolves, and writes each mob's <see cref="MobStore.Velocity"/> (what it really moved,
    /// pushes included). The player is <paramref name="senses"/>' (its feet are the centre
    /// of the near disc, its body <see cref="MobSenses.PlayerBody"/>), and so is the field the walls stand
    /// round. Adds the stuns and the kicks' contacts to <paramref name="events"/> (when given).
    /// </summary>
    public void Step(MobStore store, MobKindSettings[] kinds, in MobSenses senses, float dt, List<MobEvent>? events = null)
    {
        if (!(dt > 0f))
        {
            MobBrain.Decide(store, kinds, senses, dt, events);
            return;
        }
        if (_previous.Length < store.Count)
            _previous = new Vector2[store.Capacity];
        Array.Copy(store.Position, _previous, store.Count);
        MobBrain.Decide(store, kinds, senses, dt, events);
        Vector2 centre = senses.Player;
        float nearSquared = Settings.NearRadius * Settings.NearRadius;
        int interval = Math.Max(1, Settings.FarUpdateInterval);
        float stepHeight = Settings.StepHeight;
        int phase = (int)(_frame++ % (ulong)interval);
        if (_moved.Length < store.Count)
            _moved = new Vector2[store.Capacity];
        Vector2[] position = store.Position, desired = store.Desired, moved = _moved;
        float[] groundHeight = store.GroundHeight;
        MobKind[] kind = store.Kind;
        MobCollision collision = Collision;
        collision.Clear();
        for (int i = 0; i < store.Count; i++)
        {
            Vector2 from = position[i], step = desired[i];
            if (from.DistanceSquaredTo(centre) < nearSquared) // the far ones move below
            {
                MobKindSettings settings = kinds[(int)kind[i]];
                Vector2 to = from;
                // Standing still, it keeps the ground under its feet.
                if (step != Vector2.Zero)
                {
                    var feet = new Vector3(from.X, groundHeight[i], from.Y);
                    Vector3 slid = obstacles.Slide(feet, feet + new Vector3(step.X, 0f, step.Y), settings.Radius, stepHeight);
                    // Asked from a step above the feet, so a low boulder is ground to stand on.
                    if (ground.TryGetHeight(slid + Vector3.Up * stepHeight, out float height))
                        groundHeight[i] = height;
                    to = new Vector2(slid.X, slid.Z);
                    if (Walled(store, i, settings, senses, from, to))
                        to = from; // stays, turning away (MobBrain.HitWall)
                }
                moved[i] = to;
                if (settings.Collides)
                    collision.Add(i, MobBody.Of(store, i, settings, to), groundHeight[i]);
            }
        }

        collision.Separate(senses.PlayerBody, obstacles, stepHeight);
        ReadOnlySpan<int> members = collision.Mobs;
        ReadOnlySpan<Vector2> pushedTo = collision.Positions;
        ReadOnlySpan<bool> pushed = collision.Pushed;
        for (int k = 0; k < members.Length; k++)
        {
            if (!pushed[k])
                continue;
            int i = members[k];
            moved[i] = pushedTo[k];
            if (ground.TryGetHeight(new Vector3(pushedTo[k].X, groundHeight[i] + stepHeight, pushedTo[k].Y), out float height))
                groundHeight[i] = height;
        }

        for (int i = 0; i < store.Count; i++)
        {
            // Each mob's position changes only here, after its own near test: the same test as above.
            Vector2 from = position[i];
            if (from.DistanceSquaredTo(centre) >= nearSquared)
            {
                // Free of boulders and of each other; the height (a few cm off between lookups) in staggered groups.
                Vector2 actual = from + desired[i];
                if (desired[i] != Vector2.Zero && Walled(store, i, kinds[(int)kind[i]], senses, from, actual))
                {
                    store.Velocity[i] = Vector2.Zero;
                    continue;
                }
                if ((phase + i) % interval == 0 && terrain.TryGetHeight(new Vector3(actual.X, groundHeight[i], actual.Y), out float height))
                    groundHeight[i] = height;
                position[i] = actual;
                store.Velocity[i] = desired[i] / dt;
                continue;
            }
            // A mob that stands still or moves its whole wanted step can't be blocked, so
            // MobBrain.Resolve would only store the position: done here directly, it saves
            // a third of the step at thousands of mobs.
            if (moved[i] == from)
            {
                store.Velocity[i] = Vector2.Zero;
                continue;
            }
            if (moved[i] == from + desired[i])
                position[i] = moved[i];
            else
                MobBrain.Resolve(store, i, moved[i], kinds[(int)kind[i]]);
            store.Velocity[i] = (position[i] - from) / dt;
        }
        SoccerSlide.Hits(store, kinds, senses, _previous, dt, events);
        SoccerKick.Hits(store, kinds, dt, events);
        SoccerHeader.Step(store, kinds, senses, dt, events);
    }

    /// <summary>
    /// Whether a step of mob <paramref name="i"/> from <paramref name="from"/> to <paramref name="to"/> (scene XZ)
    /// crosses a wall round the pitch in <paramref name="senses"/> (<see cref="WallCrossed"/>) for its kind (one that
    /// keeps off the pitch, <see cref="MobKinds.KeepsOffPitch"/>): then it stays at <paramref name="from"/> and turns
    /// away (<see cref="MobBrain.HitWall"/>).
    /// </summary>
    private static bool Walled(MobStore store, int i, MobKindSettings kind, in MobSenses senses, Vector2 from, Vector2 to)
    {
        if (senses.Field is not PlayingField field || !MobKinds.KeepsOffPitch(kind.Kind))
            return false;
        if (!WallCrossed(field, from + senses.WorldOffset, to + senses.WorldOffset, out Vector2 into))
            return false;
        MobBrain.HitWall(store, i, kind, from, into);
        return true;
    }

    /// <summary>
    /// Whether a step from <paramref name="from"/> to <paramref name="to"/> (world XZ) crosses one of the walls round
    /// <paramref name="field"/>: into the field widened by <see cref="PitchWall"/>, or out of it widened by
    /// <see cref="PitchOuterWall"/> (rectangles). A step from the wrong side of a wall moves freely. The way into the
    /// wall it met is <paramref name="into"/> (unit XZ): at the inner one towards the nearest point of the widened field,
    /// so every heading in the half-plane away from it leads away from the field (it is convex); at the outer one
    /// away from the nearest point of the field.
    /// </summary>
    public static bool WallCrossed(PlayingField field, Vector2 from, Vector2 to, out Vector2 into)
    {
        into = default;
        if (field.Contains(to, -PitchWall) && !field.Contains(from, -PitchWall))
        {
            into = (field.Nearest(from, PitchWall) - from).Normalized();
            return true;
        }
        if (!field.Contains(to, -PitchOuterWall) && field.Contains(from, -PitchOuterWall))
        {
            Vector2 outward = from - field.Nearest(from);
            into = outward.LengthSquared() > 1e-8f ? outward.Normalized() : (from - field.Centre).Normalized();
            return true;
        }
        return false;
    }
}

/// <summary>
/// How the mobs move near and far (<see cref="MobMotion"/>): a class with settable
/// properties, like <see cref="MobSpawnSettings"/>, so <see cref="Mobs"/>' exports and the
/// tuning panel change them and the next step reads them.
/// </summary>
public sealed class MobMotionSettings
{
    /// <summary>Mobs closer than this (m) to the player collide (boulders, each other, the player) and update their height every frame.</summary>
    public float NearRadius { get; set; } = 40f;
    /// <summary>Far mobs look up their ground height every this many frames, in staggered groups.</summary>
    public int FarUpdateInterval { get; set; } = 4;
    /// <summary>Highest ledge (m) a near mob walks (or is pushed) up onto; higher boulders block it.</summary>
    public float StepHeight { get; set; } = 0.3f;
}
