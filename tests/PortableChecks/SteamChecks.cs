using DynamicIsland.Core;

internal static class SteamChecks
{
    sealed class Clock : TimeProvider
    {
        internal DateTimeOffset Now = DateTimeOffset.UnixEpoch;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    internal static void Run(Action<bool, string> check)
    {
        var root = Directory.CreateTempSubdirectory("SteamChecks-");
        try
        {
            var clock = new Clock();
            var steamApps = root.CreateSubdirectory("steamapps").FullName;
            var library = root.CreateSubdirectory("Диск Steam");
            var folder = library.CreateSubdirectory("steamapps").FullName;
            var acf = Path.Combine(folder, "appmanifest_42.acf");
            var log = Path.Combine(root.CreateSubdirectory("logs").FullName, "content_log.txt");
            File.WriteAllText(Path.Combine(steamApps, "libraryfolders.vdf"),
                $"\"libraryfolders\"\n{{\n\"0\"\n{{\n\"path\"\t\t\"{library.FullName.Replace(@"\", @"\\")}\"\n}}\n}}\n");
            const string prefix = "[2026-01-01 10:00:00] AppID 42 ";
            const string finish = "finished update, 1 mounted depots (BuildID 99)";
            const string begin = "update started : download 1000000000/10000000000, store 0/0, stage 0/0";
            const string phase = "App update changed : Running Update,Downloading,Staging,";
            void Append(string item) => File.AppendAllText(log, prefix + item + "\r\n");
            void Write(long bytes, int flags = 1282, int build = 50, int updated = 1) =>
                File.WriteAllText(acf, $$"""
                "AppState"
                {
                    "appid" "42"
                    "name" "Море"
                    "StateFlags" "{{flags}}"
                    "BytesToDownload" "10000000000"
                    "BytesDownloaded" "{{bytes}}"
                    "LastUpdated" "{{updated}}"
                    "UpdateResult" "0"
                    "TargetBuildID" "99"
                    "buildid" "{{build}}"
                    "InstalledDepots"
                    {
                        "name" "Ignored"
                    }
                }
                """);
            bool running = true;
            var watch = new SteamDownloads(() => running ? root.FullName : null, clock);
            Write(0, 4);
            Append(begin);
            Append(phase);
            Append(finish);
            check(watch.Poll() is { Active: null, Completed.Length: 0 }, "Steam ignores historical log entries");
            Append(begin);
            Append("Shader update changed : Running Update,Downloading,Staging,");
            Append("Workshop update changed : Running Update,Staging,");
            Append("scheduler finished : removed from schedule (result No Error, state 0xc)");
            check(watch.Poll() is { Active: null, Completed.Length: 0 }, "Steam ignores shader caches and Workshop");
            Write(1_000_000_000);
            Append(begin);
            Append(phase);
            check(watch.Poll().Active is { Name: "Море", AppId: 42, Progress: .1, Remaining: null, Installing: false },
                "Steam reads 64-bit counters from another library without guessing an ETA");
            clock.Now = clock.Now.AddSeconds(5);
            Write(2_000_000_000);
            check(watch.Poll().Active is { Progress: .2, Remaining.TotalSeconds: 40 },
                "Steam ETA uses measured byte deltas");
            clock.Now = clock.Now.AddSeconds(120);
            check(watch.Poll().Active is { Remaining: null }, "Steam hides a stale ETA");
            Append("App update changed : Running Update,Downloading,Staging,Stopping,");
            Append("update canceled : Disabled (Suspended)");
            check(watch.Poll() is { Active: null, Completed.Length: 0 }, "Steam pause never looks like completion");
            Append(begin);
            Append(phase);
            check(watch.Poll().Active is { Progress: .2, Remaining: null }, "Steam resumes without carrying over old speed");
            Append("App update changed : Running Update,Staging,");
            check(watch.Poll() is { Active: { Installing: true, Remaining: null }, Completed.Length: 0 },
                "Steam distinguishes disk installation from completion");
            File.AppendAllText(log, prefix + "finished up");
            check(watch.Poll().Completed.Length == 0, "Steam ignores a partial log line");
            File.AppendAllText(log, "date, 1 mounted depots\r\n");
            Write(10_000_000_000, 4, 99, 2);
            check(watch.Poll() is { Active: null, Completed: ["Море"] } && watch.Poll().Completed.Length == 0,
                "Steam confirms a completed transfer exactly once");
            Append(begin);
            Append(phase);
            Append("update canceled : Disk write failure");
            check(watch.Poll() is { Active: null, Completed.Length: 0 }, "Steam suppresses failed transfers");
            Append(begin);
            Append(phase);
            Append(finish);
            check(watch.Poll().Completed is ["Море"], "Steam recognizes a short download between polls");
            File.WriteAllText(log, prefix + begin + "\n" + prefix + phase + "\n" + prefix + finish + "\n");
            check(watch.Poll() is { Active: null, Completed.Length: 0 }, "Steam log rotation cannot replay old completions");
            Write(4_000_000_000);
            Append(begin);
            Append(phase);
            check(watch.Poll().Active is { Progress: .4 }, "Steam follows downloads after log rotation");
            File.WriteAllText(log, prefix + finish + "\n");
            Write(0, 4, 99, 2);
            check(watch.Poll().Completed is ["Море"], "Steam retains a known download across log rotation");
            File.WriteAllText(log, "");
            var fresh = new SteamDownloads(() => root.FullName, clock);
            fresh.Poll();
            Append(begin);
            Append(phase);
            Append(finish);
            check(fresh.Poll().Completed is ["Море"], "Steam follows the initial append to an empty log");
            Append("App update changed : Running Update,Staging,");
            check(fresh.Poll().Active is { Installing: true, Remaining: null },
                "Steam can attach to disk staging even if the transfer start fell outside the log tail");
            Append(finish);
            check(fresh.Poll().Completed is ["Море"], "Steam confirms a disk-stage attachment on commit");
            File.Delete(log);
            Write(3_000_000_000);
            var fallback = new SteamDownloads(() => running ? root.FullName : null, clock);
            check(fallback.Poll().Active is { Progress: .3 }, "Steam can attach to an in-flight download without logs");
            Write(3_000_000_000, 4);
            check(fallback.Poll() is { Active: null, Completed.Length: 0 }, "Reverting to an old Steam build is not completion");
            Write(3_000_000_000);
            var update = new SteamDownloads(() => running ? root.FullName : null, clock);
            update.Poll();
            Write(0, 4, 99, 2);
            check(update.Poll().Completed is ["Море"], "Steam can verify a newly installed target build without logs");
            Write(3_000_000_000, 1794);
            check(new SteamDownloads(() => root.FullName, clock).Poll().Active == null,
                "A paused Steam manifest cannot activate the overlay on startup");
            running = false;
            check(watch.Poll() is { Active: null, Completed.Length: 0 }, "Steam clears transfers on client shutdown");
            void Frozen(long fetched=0,long staged=0) =>
                File.WriteAllText(acf, $$"""
                "AppState"
                {
                    "appid" "42"
                    "name" "Море"
                    "StateFlags" "1026"
                    "BytesToDownload" "7500000000"
                    "BytesDownloaded" "{{fetched}}"
                    "BytesToStage" "12000000000"
                    "BytesStaged" "{{staged}}"
                }
                """);
            long writes=10_000_000_000;
            Frozen();
            File.WriteAllText(log,"");
            var live=new SteamDownloads(()=>root.FullName,clock,()=>writes);
            live.Poll();
            Append("update started : download 0/3600000000, store 0/0, stage 0/6400000000");
            Append(phase);
            check(live.Poll().Active is { Waiting:true, Remaining:null },"No fake zero while awaiting client data");
            writes+=2_280_000_000;
            clock.Now=clock.Now.AddSeconds(5);
            check(live.Poll().Active is { Estimated:true, Progress:.19, Installing:false, Waiting:false },
                "Frozen manifest advances to 19 percent using staged writes and aggregate depot size");
            clock.Now=clock.Now.AddSeconds(20);
            check(live.Poll().Active is { Progress:.19, Remaining:null },"Stalled Steam writes do not advance with time");
            Frozen(1_500_000_000,2_400_000_000);
            check(live.Poll().Active is { Progress:.2, Estimated:false },"Rebase to Steam checkpoint without counting bytes twice");
            writes+=960_000_000;
            clock.Now=clock.Now.AddSeconds(5);
            check(live.Poll().Active is { Progress:.28, Estimated:true },"Continue measuring after shared depot checkpoint");
            writes+=12_000_000_000;
            check(live.Poll() is { Active: { Progress:.99, Installing:false }, Completed.Length:0 },
                "Never report installation or completion based on process writes alone");
            Append("App update changed : Running Update,Verifying Staged,");
            check(live.Poll() is {Active.Installing:true,Completed.Length:0},"Verification recognized while waiting for commit");
            Append(finish);
            check(live.Poll() is { Active:null,Completed:["Море"] } && live.Poll().Completed.Length==0,"One verified completion after live estimates");
            File.WriteAllText(log,"");
            Append("update started : download 0/3600000000, store 0/0, stage 0/6400000000");
            Append(phase);
            var t=new DateTimeOffset(2026,1,1,10,0,0,TimeZoneInfo.Local.GetUtcOffset(new DateTime(2026,1,1)));
            File.SetLastWriteTimeUtc(acf,t.UtcDateTime);
            clock.Now=t.AddMinutes(1);
            File.AppendAllText(log,"[2026-01-01 10:01:00] Current download rate: 100.000 Mbps\n");
            var late=new SteamDownloads(()=>root.FullName,clock,()=>writes);
            check(late.Poll().Active is {Progress:.3,Estimated:true},"Mid-depot restart uses a measured Steam rate after the checkpoint");
            check(new SteamDownloads(()=>root.FullName,clock).Poll().Active is {Progress:.2,Estimated:false},
                "A 1026 manifest supersedes the parent download total without process access");
        }
        finally
        {
            root.Delete(true);
        }
    }
}
