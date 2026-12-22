using System.Buffers.Text;
using System.Diagnostics;
using System.IO;
using System.Numerics;

namespace DynamicIsland.Core;

internal sealed record UTorrentDownload(double Progress, bool Waiting, int Count);
internal sealed record UTorrentSnapshot(UTorrentDownload? Active, int Completed)
{
    internal static readonly UTorrentSnapshot Empty = new(null, 0);
}

// Classic periodically replaces its bencoded resume.dat. No WebUI, tracker access,
// .torrent files or payload paths. Only keep anonymous counters between saves.
internal sealed class UTorrentDownloads(Func<string?>? locate = null, TimeProvider? clock = null)
{
    readonly record struct Job(long Downloaded, bool Complete, bool Running, double? Fraction, long LastActive);
    Dictionary<int, Job> previous = [];
    (DateTime Written, long Length) lastRead;
    UTorrentDownload? active;
    static readonly TimeSpan Freshness = TimeSpan.FromMinutes(5);

    static string? LocalFile()
    {
        if (!OperatingSystem.IsWindows()) return null;
        var folder = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        if (!Path.IsPathFullyQualified(folder) || folder.StartsWith(@"\\") ||
            new DriveInfo(folder).DriveType is not (DriveType.Fixed or DriveType.Removable)) return null;
        var clients = Process.GetProcessesByName("uTorrent");
        foreach (var client in clients) client.Dispose();
        return clients.Length > 0 ? Path.Combine(folder, "uTorrent", "resume.dat") : null;
    }

    UTorrentSnapshot Reset()
    {
        previous.Clear();
        lastRead = default;
        active = null;
        return UTorrentSnapshot.Empty;
    }

    internal UTorrentSnapshot Poll()
    {
        var now = (clock ?? TimeProvider.System).GetUtcNow();
        UTorrentSnapshot Cached() => active != null && now.UtcDateTime - lastRead.Written < Freshness
            ? new(active, 0) : UTorrentSnapshot.Empty;
        try
        {
            string? path = locate == null ? LocalFile() : locate();
            if (path == null) return Reset();
            var file = new FileInfo(path);
            if (!file.Exists) return Cached();
            if (file.Length is < 2 or > 64 * 1024 * 1024) return Reset();
            var stamp = (file.LastWriteTimeUtc, file.Length);
            if (stamp == lastRead) return Cached();
            using var stream = file.Open(FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var buffer = new byte[(int)file.Length];
            stream.ReadExactly(buffer);
            var jobs = new Reader(buffer).Read();
            file.Refresh();
            if (!file.Exists || stamp != (file.LastWriteTimeUtc, file.Length)) return Cached();

            int count = 0, finished = 0;
            double sum = 0;
            bool waiting = false;
            foreach (var (id, job) in jobs)
            {
                bool existed = previous.TryGetValue(id, out var old);
                bool moved = job.Downloaded > old.Downloaded;
                if (job.Complete)
                {
                    if (existed && !old.Complete && old.Running) finished++;
                    continue;
                }
                // Started also includes queued jobs. Require transferred bytes, not
                // just a changing piece map (which can mean a local recheck).
                if (!job.Running || !moved) continue;
                if (!existed && lastRead == default &&
                    now.ToUnixTimeSeconds() - job.LastActive is not (>= 0 and <= 60)) continue;
                count++;
                if (job.Fraction is > 0 and < 1) sum += job.Fraction.Value;
                else waiting = true;
            }
            previous = jobs;
            lastRead = stamp;
            active = count == 0 ? null : new(waiting ? 0 : sum / count, waiting, count);
            if (now.UtcDateTime - lastRead.Written >= Freshness) return UTorrentSnapshot.Empty;
            return new(active, finished);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException
            or ArgumentException or NotSupportedException or System.ComponentModel.Win32Exception
            or System.Security.SecurityException or InvalidOperationException)
        {
            // A concurrent save can temporarily leave a partial or locked file.
            return Cached();
        }
    }

    ref struct Reader(ReadOnlySpan<byte> data)
    {
        ReadOnlySpan<byte> rest = data;
        byte Peek => rest.IsEmpty ? throw new InvalidDataException() : rest[0];
        void Take(byte expected)
        {
            if (Peek != expected) throw new InvalidDataException();
            rest = rest[1..];
        }
        ReadOnlySpan<byte> Bytes()
        {
            if (Peek is < 48 or > 57 || !Utf8Parser.TryParse(rest, out int size, out int n))
                throw new InvalidDataException();
            rest = rest[n..];
            Take((byte)':');
            if (size > rest.Length) throw new InvalidDataException();
            var bytes = rest[..size];
            rest = rest[size..];
            return bytes;
        }
        long Number()
        {
            Take((byte)'i');
            if (!Utf8Parser.TryParse(rest, out long value, out int n)) throw new InvalidDataException();
            rest = rest[n..];
            Take((byte)'e');
            return value;
        }
        void Skip(int depth = 0)
        {
            if (depth > 32) throw new InvalidDataException();
            if (Peek == 'i') { Number(); return; }
            if (Peek != 'l' && Peek != 'd') { Bytes(); return; }
            bool dictionary = Peek == 'd';
            rest = rest[1..];
            while (Peek != 'e')
            {
                if (dictionary) Bytes();
                Skip(depth + 1);
            }
            rest = rest[1..];
        }

        internal Dictionary<int, Job> Read()
        {
            var result = new Dictionary<int, Job>();
            Take((byte)'d');
            while (Peek != 'e')
            {
                var name = Bytes();
                if (!name.EndsWith(".torrent"u8) || Peek != 'd') { Skip(); continue; }
                var key = new HashCode();
                key.AddBytes(name);
                result[key.ToHashCode()] = ReadJob();
            }
            rest = rest[1..];
            if (!rest.IsEmpty) throw new InvalidDataException();
            return result;
        }

        Job ReadJob()
        {
            long downloaded = 0, size = 0, started = 0, lastActive = 0;
            bool complete = false, skip = false, selective = false;
            ReadOnlySpan<byte> have = default, hashed = default;
            Take((byte)'d');
            while (Peek != 'e')
            {
                var field = Bytes();
                if (field.SequenceEqual("started"u8)) started = Number();
                else if (field.SequenceEqual("downloaded"u8)) downloaded = Number();
                else if (field.SequenceEqual("size"u8)) size = Number();
                else if (field.SequenceEqual("last_active"u8)) lastActive = Number();
                else if (field.SequenceEqual("completed_on"u8)) complete = Number() > 0;
                else if (field.SequenceEqual("paused"u8) || field.SequenceEqual("is_update_torrent"u8)
                    || field.SequenceEqual("outofspace"u8)) skip |= Number() != 0;
                else if (field.SequenceEqual("visible"u8)) skip |= Number() == 0;
                else if (field.SequenceEqual("dl_error"u8)) skip |= !Bytes().IsEmpty;
                else if (field.SequenceEqual("prio"u8)) selective = Bytes().Contains((byte)0);
                else if (field.SequenceEqual("have"u8)) have = Bytes();
                else if (field.SequenceEqual("hashed"u8)) hashed = Bytes();
                else Skip();
            }
            rest = rest[1..];
            double? fraction = null;
            // Classic often omits size. Its bitfields include up to seven padding
            // bits. With deselected files there is no reliable denominator.
            if (!selective && !complete)
            {
                if (size > 0 && downloaded < size) fraction = (double)downloaded / size;
                else if (have.Length >= 8 && (hashed.IsEmpty || hashed.Length == have.Length))
                {
                    int pieces = 0;
                    for (int i = 0; i < have.Length; i++)
                        pieces += BitOperations.PopCount((uint)(hashed.IsEmpty ? have[i] : have[i] & hashed[i]));
                    fraction = (double)pieces / (8 * have.Length);
                }
            }
            return new(downloaded, complete, !skip && started is 1 or 2, fraction, lastActive);
        }
    }
}
