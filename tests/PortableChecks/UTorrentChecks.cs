using System.Text;
using DynamicIsland.Core;

internal static class UTorrentChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var path = Path.GetTempFileName();
        try
        {
            long tick = 0;
            bool running = true;
            var monitor = new UTorrentDownloads(() => running ? path : null);
            static string Bytes(string text) => $"{text.Length}:{text}";
            static string Job(string id, long downloaded, string extra = "", int started = 2) =>
                $"{Bytes(id + ".torrent")}d7:startedi{started}e10:downloadedi{downloaded}e{extra}e";
            UTorrentSnapshot Read(string jobs, int age = 0)
            {
                var text = "d5:otherld3:keyi10eee" + jobs + "e";
                File.WriteAllBytes(path, Encoding.Latin1.GetBytes(text));
                File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(-age).AddMilliseconds(++tick));
                return monitor.Poll();
            }
            const string done = "12:completed_oni123e";
            const string total = "4:sizei10000000000e";
            check(Read(Job("a", 100, done) + Job("b", 200)) is { Active: null, Completed: 0 },
                "Classic ignores historical completions and idle queued jobs");
            check(Read(Job("b", 2_500_000_000, total)) is { Active: { Progress: .25, Waiting: false, Count: 1 } },
                "Classic reads 64-bit counters from a changed resume file");
            check(monitor.Poll().Active?.Progress == .25, "Classic retains progress between autosaves");
            check(Read(Job("b", 2_500_000_000, total)).Active == null, "Classic drops inactive transfers");
            check(Read(Job("b", 2_500_000_001, "6:pausedi1e") + Job("c", 1, started: 0)
                + Job("d", 1, started: 4) + Job("e", 1, "17:is_update_torrenti1e")).Active == null,
                "Classic suppresses paused, stopped, failed and client update jobs");
            string bits = "4:have" + Bytes(new string('\xff', 16)) +
                "6:hashed" + Bytes(new string('\xff', 8) + new string('\0', 8));
            check(Read(Job("a", 1, bits, 1)).Active is { Progress: .5, Waiting: false },
                "Classic estimates progress from verified pieces without opening a torrent");
            check(Read(Job("a", 2, bits) + Job("b", 2_500_000_000, total)).Active is { Progress: .375, Count: 2 },
                "Classic shows the mean of simultaneous transfers");
            check(Read(Job("a", 3, bits + "4:prio2:\x08\0")).Active is { Waiting: true },
                "Classic never guesses a percentage for selective downloads");
            check(Read(Job("a", 4)).Active is { Waiting: true }, "Classic supports unknown size");
            File.WriteAllText(path, "d9:a.torrentd999999999999:");
            check(monitor.Poll() is { Active.Waiting: true, Completed: 0 }, "Classic tolerates a partial save");
            check(Read(Job("a", 4, done, 0)).Completed == 1 && monitor.Poll().Completed == 0,
                "Classic only reports completion once");
            check(Read(Job("b", 7), 15).Active == null, "Classic drops stale files");
            Read(Job("b", 8));
            running = false;
            check(monitor.Poll().Active == null, "Classic clears state when the client exits");
        }
        finally { File.Delete(path); }
    }
}
