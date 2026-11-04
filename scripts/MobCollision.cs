using System;
using Godot;

namespace Meadow;

/// <summary>
/// A walker's body as the collisions see it (docs/spooky-mobs.md, task 18): an upright
/// capsule, taken as a circle of <see cref="Radius"/> about <see cref="Centre"/> (scene XZ)
/// over the height span <see cref="Bottom"/> … <see cref="Top"/> (scene Y). A skeleton's
/// spans its <see cref="MobKindSettings.Height"/> over its feet, lifted with its hop; the
/// player's its eye height over its feet. Two bodies touch where their circles and their
/// spans both overlap, so a player jumping above a skull passes over it.
/// </summary>
public readonly record struct MobBody(Vector2 Centre, float Radius, float Bottom, float Top)
{
    /// <summary>
    /// Mob <paramref name="i"/>'s body with its feet at <paramref name="position"/> (scene XZ):
    /// <paramref name="kind"/>'s <see cref="MobKindSettings.Radius"/>, from its ground lifted by its
    /// hop (<see cref="MobPose.Of"/>) up its <see cref="MobKindSettings.Height"/>, both scaled by its
    /// <see cref="MobStore.Scale"/>.
    /// </summary>
    public static MobBody Of(MobStore store, int i, MobKindSettings kind, Vector2 position)
    {
        float bottom = store.GroundHeight[i] + MobPose.Of(store, i, kind).Hop;
        float size = store.Scale[i];
        return new MobBody(position, kind.Radius * size, bottom, bottom + kind.Height * size);
    }

    /// <summary>
    /// Whether mob <paramref name="i"/> has a body for the collisions now: its kind
    /// <see cref="MobKindSettings.Collides"/> and it isn't <see cref="MobAction.Squashed"/> (flat, it
    /// neither pushes nor is pushed, and the player drops through it to the ground).
    /// </summary>
    public static bool Has(MobStore store, int i, MobKindSettings kind) => kind.Collides && store.Action[i] != MobAction.Squashed;

    /// <summary>True when the two height spans overlap (touching ends don't).</summary>
    public bool SpansOverlap(in MobBody other) => Bottom < other.Top && other.Bottom < Top;

    /// <summary>True when the circles overlap (closer than the two radii) and the spans do.</summary>
    public bool Overlaps(in MobBody other)
    {
        float reach = Radius + other.Radius;
        return SpansOverlap(other) && Centre.DistanceSquaredTo(other.Centre) < reach * reach;
    }
}

/// <summary>
/// Keeps the mobs' bodies apart (docs/spooky-mobs.md, task 18), without physics:
/// each frame <see cref="MobMotion"/> <see cref="Add"/>s the near mobs of the kinds that
/// collide (<see cref="MobKindSettings.Collides"/>) where they moved to, and
/// <see cref="Separate"/> pushes overlapping pairs apart along the line between
/// them, half each, and any mob out of the player, all of it. Every push goes through
/// the boulders' <see cref="IObstacles.Slide"/>, so it never puts a mob inside a
/// boulder (one pinned against a boulder may keep overlapping). The pairs come from
/// a <see cref="MobGrid"/> rebuilt each frame (cells of twice the largest radius plus
/// <see cref="Margin"/>), not from every pair of mobs. A few passes (<see cref="Passes"/>)
/// settle chains of contacts; what a crowd leaves over, the next frames settle.
///
/// The player's side is <see cref="SlideAround"/>: the player slides round the bodies
/// as it does along the boulders (<see cref="Mobs"/> is its <see cref="IBodies"/>).
/// Both sides together keep either out of the other.
///
/// Scratch arrays grow with the number of mobs and are reused: no allocation per frame.
/// </summary>
public sealed class MobCollision
{
    /// <summary>Passes over the pairs and the player per frame (each settles what the last one pushed into contact).</summary>
    public const int Passes = 4;

    /// <summary>
    /// Pairs up to this much (m) farther apart than their two radii are checked in every
    /// pass too, so one pushed into another during the passes is caught the same frame.
    /// </summary>
    public const float Margin = 0.1f;

    /// <summary>Overlaps shallower than this (m) are left alone: two bodies pushed to touch stay put.</summary>
    public const float Tolerance = 1e-5f;

    /// <summary>The grid of this frame's members (rebuilt by <see cref="Separate"/>).</summary>
    public MobGrid Grid { get; } = new();

    /// <summary>The members added since <see cref="Clear"/>.</summary>
    public int Count => _count;
    /// <summary>Each member's mob (its index in the store).</summary>
    public ReadOnlySpan<int> Mobs => _mob.AsSpan(0, _count);
    /// <summary>Each member's feet (scene XZ): where <see cref="Add"/> put it, then where <see cref="Separate"/> pushed it.</summary>
    public ReadOnlySpan<Vector2> Positions => _position.AsSpan(0, _count);
    /// <summary>Whether <see cref="Separate"/> moved the member (its ground may have changed).</summary>
    public ReadOnlySpan<bool> Pushed => _pushed.AsSpan(0, _count);

    private int _count;
    private int[] _mob = [];
    private Vector2[] _position = [];
    private float[] _radius = [], _ground = [], _bottom = [], _top = [];
    private bool[] _pushed = [];
    private int[] _pairs = [];

    /// <summary>Forgets the members, keeping the arrays.</summary>
    public void Clear() => _count = 0;

    /// <summary>
    /// Adds mob <paramref name="mob"/>'s <paramref name="body"/> (<see cref="MobBody.Of"/>), standing
    /// on ground at <paramref name="ground"/> (scene Y, for the boulders' step test).
    /// </summary>
    public void Add(int mob, in MobBody body, float ground)
    {
        if (_count == _mob.Length)
        {
            int size = Math.Max(16, 2 * _count);
            Array.Resize(ref _mob, size);
            Array.Resize(ref _position, size);
            Array.Resize(ref _radius, size);
            Array.Resize(ref _ground, size);
            Array.Resize(ref _bottom, size);
            Array.Resize(ref _top, size);
            Array.Resize(ref _pushed, size);
        }
        int k = _count++;
        _mob[k] = mob;
        _position[k] = body.Centre;
        _radius[k] = Math.Max(0f, body.Radius);
        _ground[k] = ground;
        _bottom[k] = body.Bottom;
        _top[k] = body.Top;
        _pushed[k] = false;
    }

    /// <summary>
    /// Pushes the members apart and out of <paramref name="player"/>'s body (which doesn't
    /// move): overlapping pairs half each along the line between them (one the boulders
    /// stop leaves the rest to the other), a member in the player all of it; on the same
    /// spot, along a direction drawn from the two mobs' indices. Every push slides along
    /// <paramref name="obstacles"/> (a body of the member's radius on its ground, stepping
    /// up at most <paramref name="stepHeight"/>). Up to <see cref="Passes"/> passes, fewer
    /// once nothing overlaps; the player's push comes last in each, so no member that the
    /// boulders let out stays in the player.
    /// </summary>
    public void Separate(in MobBody player, IObstacles obstacles, float stepHeight)
    {
        int count = _count;
        if (count == 0)
            return;
        float largest = 0f;
        for (int k = 0; k < count; k++)
            largest = Math.Max(largest, _radius[k]);
        Grid.Build(Positions, 2f * largest + Margin);
        int found = Grid.CandidatePairs(ref _pairs);
        // Keep the pairs that can touch: the spans overlap (they don't change during the
        // passes) and the circles are within the margin.
        int pairs = 0;
        for (int p = 0; p < found; p++)
        {
            int a = _pairs[2 * p], b = _pairs[2 * p + 1];
            float reach = _radius[a] + _radius[b] + Margin;
            if (_bottom[a] < _top[b] && _bottom[b] < _top[a] && _position[a].DistanceSquaredTo(_position[b]) < reach * reach)
            {
                _pairs[2 * pairs] = a;
                _pairs[2 * pairs + 1] = b;
                pairs++;
            }
        }
        for (int pass = 0; pass < Passes; pass++)
        {
            bool pushed = false;
            for (int p = 0; p < pairs; p++)
                pushed |= PushApart(_pairs[2 * p], _pairs[2 * p + 1], obstacles, stepHeight);
            for (int k = 0; k < count; k++)
                pushed |= PushOut(k, player, obstacles, stepHeight);
            if (!pushed)
                break;
        }
    }

    // Members a and b overlapping: a moves half the overlap away from b, b the rest away from a.
    private bool PushApart(int a, int b, IObstacles obstacles, float stepHeight)
    {
        Vector2 d = _position[b] - _position[a];
        float reach = _radius[a] + _radius[b];
        float distanceSquared = d.LengthSquared();
        if (distanceSquared >= reach * reach)
            return false;
        float distance = MathF.Sqrt(distanceSquared);
        float need = reach - distance;
        if (need <= Tolerance)
            return false;
        Vector2 direction = distance > 1e-6f ? d / distance : Apart(_mob[a], _mob[b]);
        Vector2 movedA = Move(a, direction * (-0.5f * need), obstacles, stepHeight);
        Move(b, direction * (need + movedA.Dot(direction)), obstacles, stepHeight);
        return true;
    }

    // Member k inside the player's body: it moves all the way out.
    private bool PushOut(int k, in MobBody player, IObstacles obstacles, float stepHeight)
    {
        if (!(_bottom[k] < player.Top && player.Bottom < _top[k]))
            return false;
        Vector2 d = _position[k] - player.Centre;
        float reach = _radius[k] + player.Radius;
        float distanceSquared = d.LengthSquared();
        if (distanceSquared >= reach * reach)
            return false;
        float distance = MathF.Sqrt(distanceSquared);
        float need = reach - distance;
        if (need <= Tolerance)
            return false;
        Vector2 direction = distance > 1e-6f ? d / distance : Apart(_mob[k], -1);
        Move(k, direction * need, obstacles, stepHeight);
        return true;
    }

    // Moves member k by delta as far as the boulders let it; returns how far it went.
    private Vector2 Move(int k, Vector2 delta, IObstacles obstacles, float stepHeight)
    {
        Vector2 from = _position[k];
        var feet = new Vector3(from.X, _ground[k], from.Y);
        Vector3 slid = obstacles.Slide(feet, feet + new Vector3(delta.X, 0f, delta.Y), _radius[k], stepHeight);
        var to = new Vector2(slid.X, slid.Z);
        if (to != from)
        {
            _position[k] = to;
            _pushed[k] = true;
        }
        return to - from;
    }

    /// <summary>A unit direction to part two bodies on the same spot: fixed per pair of mobs, different between pairs.</summary>
    private static Vector2 Apart(int a, int b)
    {
        unchecked
        {
            uint h = (uint)a * 0x9E3779B9u ^ (uint)b * 0x85EBCA6Bu;
            h ^= h >> 15;
            h *= 0x2C1B3C6Du;
            h ^= h >> 12;
            (float sin, float cos) = MathF.SinCos((h >> 8) * (MathF.Tau / 16777216f));
            return new Vector2(cos, sin);
        }
    }

    /// <summary>
    /// Where a walker of <paramref name="radius"/>, feet at <paramref name="from"/>, ends up
    /// moving toward <paramref name="to"/> among <paramref name="bodies"/>: <paramref name="to"/>
    /// pushed out of every body its circle would overlap, if their height spans overlap
    /// (its own from <paramref name="to"/>'s Y up <paramref name="height"/>), so it slides
    /// round them. A walker already inside a body at <paramref name="from"/> (one pushed into
    /// it against a boulder) may step out, but not deeper. Y stays <paramref name="to"/>'s.
    /// </summary>
    public static Vector3 SlideAround(ReadOnlySpan<MobBody> bodies, Vector3 from, Vector3 to, float radius, float height)
    {
        if (bodies.IsEmpty)
            return to;
        var walker = new MobBody(new Vector2(to.X, to.Z), radius, to.Y, to.Y + height);
        var start = new Vector2(from.X, from.Z);
        Vector2 p = walker.Centre;
        // A few passes, for a walker wedged between two bodies.
        for (int pass = 0; pass < Passes; pass++)
        {
            bool moved = false;
            foreach (MobBody body in bodies)
            {
                if (!walker.SpansOverlap(body))
                    continue;
                float reach = radius + body.Radius;
                Vector2 d = p - body.Centre;
                float distanceSquared = d.LengthSquared();
                if (distanceSquared >= reach * reach)
                    continue;
                float limit = MathF.Min(reach, start.DistanceTo(body.Centre));
                float distance = MathF.Sqrt(distanceSquared);
                if (distance >= limit)
                    continue;
                Vector2 away = start - body.Centre;
                Vector2 direction = distance > 1e-6f ? d / distance
                    : away.LengthSquared() > 1e-12f ? away.Normalized() : Vector2.Right;
                p = body.Centre + direction * limit;
                moved = true;
            }
            if (!moved)
                break;
        }
        return p == walker.Centre ? to : to with { X = p.X, Z = p.Y };
    }
}
