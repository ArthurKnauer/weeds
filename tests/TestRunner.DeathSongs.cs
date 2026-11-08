using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Meadow.Tests;

// Death's music (scripts/DeathSongs.cs): the order its songs play in. Marked [Test], run by TestRunner (`--test-filter=death's songs`).
public partial class TestRunner
{
    [Test("Death's songs: a random order of all songs, each once a round; the next round a new order not starting with the song just heard; a reset (a new match) a new order from its start; deterministic by seed")]
    private static void DeathSongsOrder()
    {
        const int count = 8;
        var playlist = new DeathPlaylist(count, 7u);
        Check(playlist.Order.ToArray().OrderBy(k => k).SequenceEqual(Enumerable.Range(0, count)), "the order is not every song once");
        Check(playlist.Position == 0 && playlist.Current == playlist.Order[0], "the first song is not the order's first");

        var heard = new List<int> { playlist.Current };
        var orders = new HashSet<string>();
        for (int n = 1; n < count * 20; n++)
        {
            int before = playlist.Current;
            int song = playlist.Next();
            Check(song != before, $"song {song} played twice running (at {n})");
            heard.Add(song);
            if (n % count == count - 1)
            {
                List<int> round = heard.GetRange(n - count + 1, count);
                Check(round.OrderBy(k => k).SequenceEqual(Enumerable.Range(0, count)), $"round {n / count} is not every song once: {string.Join(",", round)}");
                orders.Add(string.Join(",", round));
            }
        }
        Check(orders.Count > 15, $"only {orders.Count} different orders in 20 rounds");

        var a = new DeathPlaylist(count, 3u);
        var b = new DeathPlaylist(count, 3u);
        Check(a.Order.SequenceEqual(b.Order), "the same seed gave two orders");
        string first = string.Join(",", a.Order.ToArray());
        a.Next();
        a.Next();
        a.Reset();
        Check(a.Position == 0 && string.Join(",", a.Order.ToArray()) != first, "a reset did not start a new order from its start");

        Check(new DeathPlaylist(0, 1u).Current == -1 && new DeathPlaylist(0, 1u).Next() == -1, "no songs: a song");
        var one = new DeathPlaylist(1, 1u);
        Check(one.Current == 0 && one.Next() == 0, "one song: it does not play again");
        Check(DeathSongs.Files.Length == count && DeathSongs.Files.All(f => ResourceLoader.Exists(f)), "a song file is missing");
    }
}
