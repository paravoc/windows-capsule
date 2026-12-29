using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace DynamicIsland.Core;

internal sealed record ClipboardPreview(string Title, string Text, BitmapSource? Image,
    string App, bool IsImage, bool IsScreenshot);

// No clipboard history, keyboard hooks or writes. Only process new Windows events.
// Image decoding and retries run outside the UI thread, including for a hidden island.
internal sealed class ClipboardStatus : IDisposable
{
    const int ClipboardUpdate = 0x031D;
    const uint Dib = 8, UnicodeText = 13, Drop = 15, DibV5 = 17;
    static readonly uint Exclude = RegisterClipboardFormat("ExcludeClipboardContentFromMonitorProcessing");
    static readonly uint History = RegisterClipboardFormat("CanIncludeInClipboardHistory");
    static readonly uint Cloud = RegisterClipboardFormat("CanUploadToCloudClipboard");
    static readonly uint Png = RegisterClipboardFormat("PNG");
    static readonly string[] ProtectedApps = ["keepass", "1password", "bitwarden", "dashlane", "keeper",
        "enpass", "lastpass", "roboform", "nordpass", "protonpass", "proton pass", "pwsafe", "safeincloud",
        "credentialuibroker", "passwordsafe", "authenticator", "kpm", "passbolt"];
    static readonly string[] ScreenApps = ["snippingtool", "screenclippinghost", "screensketch", "sharex",
        "greenshot", "lightshot", "flameshot", "snipaste", "picpick", "gyazo", "sniptool", "screenpresso"];

    readonly nint window;
    readonly HwndSource? host;
    readonly Dispatcher dispatcher;
    readonly Action<ClipboardPreview> receive;
    readonly Func<CaptureStatus> capture;
    readonly PasteSequence paste = new();
    FileSystemWatcher? watcher;
    uint sequence;
    volatile bool disposed;
    long privacyVersion;
    long pairedAt;
    bool fromFolder;
    string dimensions = "";
    bool mask;
    public bool Private
    {
        get => mask;
        set { if (mask != value) { mask = value; privacyVersion++; } }
    }

    public ClipboardStatus(nint hwnd, Action<ClipboardPreview> receive, Func<CaptureStatus> capture)
    {
        this.receive = receive;
        this.capture = capture;
        window = hwnd;
        dispatcher = Dispatcher.CurrentDispatcher;
        host = HwndSource.FromHwnd(hwnd);
        sequence = GetClipboardSequenceNumber();
        if (host != null && AddClipboardFormatListener(hwnd)) host.AddHook(Hook);
        try { WatchScreenshots(ScreenshotPath()); }
        catch (Exception) { /* Moving or disabling Pictures should not disable clipboard updates. */ }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        watcher?.Dispose();
        if (host == null || host.IsDisposed) return;
        RemoveClipboardFormatListener(window);
        host.RemoveHook(Hook);
    }

    nint Hook(nint hwnd, int message, nint w, nint l, ref bool handled)
    {
        if (message == ClipboardUpdate && !disposed)
        {
            uint number = GetClipboardSequenceNumber();
            if (sequence == number) return 0;
            sequence = number;
            var owner = GetClipboardOwner();
            var kind = paste.Next(number, Environment.TickCount64, owner == 0 ? null : Source(owner),
                IsClipboardFormatAvailable(UnicodeText), capture(), DateTime.Now);
            if (kind != PasteKind.Restore) ReadChange(number, kind == PasteKind.Dictation);
        }
        return 0;
    }

    // Handy temporarily writes a transcript, pastes it, then restores the old
    // clipboard. Some versions publish without an owner HWND. Scope that case
    // to the existing microphone signal. No previous clipboard data is kept.
    internal enum PasteKind { Normal, Dictation, Restore }
    internal sealed class PasteSequence
    {
        internal uint PreviewNumber { get; private set; }
        long? writtenAt;

        internal PasteKind Next(uint number, long ticks, string? owner, bool hasText, CaptureStatus mic, DateTime now)
        {
            bool handy = string.Equals(owner, "handy", StringComparison.OrdinalIgnoreCase);
            bool recent = mic.Microphones.Contains("Handy", StringComparer.OrdinalIgnoreCase) ||
                (mic.RecentMic == "Handy" && (now - mic.MicStopped).TotalSeconds is >= 0 and <= 15);
            bool restore = writtenAt is long first && ticks - first is >= 0 and <= 850 && (owner == null || handy);
            writtenAt = null;
            if (restore) return PasteKind.Restore;
            PreviewNumber = number;
            if (!hasText || !(handy || owner == null && recent)) return PasteKind.Normal;
            writtenAt = ticks;
            return PasteKind.Dictation;
        }
    }

    async void ReadChange(uint number, bool dictation)
    {
        long version = privacyVersion;
        bool hide = mask;
        ClipboardPreview? result = null;
        try
        {
            // A single Ctrl+C can publish multiple formats and sequence numbers.
            // Read a temporary transcript promptly, while Handy still owns it.
            if (!dictation) await Task.Delay(45);
            for (int attempt = 0; attempt < 5; attempt++)
            {
                if (disposed || version != privacyVersion || number != paste.PreviewNumber) return;
                var read = await Task.Run(() => TryRead(number, hide));
                if (read.ready) { result = read.preview; break; }
                await Task.Delay(35);
            }
        }
        catch (Exception) { return; } // Owner exited or supplied an unreadable format.
        // A restoration may have arrived after TryRead copied the transcript
        // but before its dispatcher continuation. A real copy supersedes it.
        if (number == paste.PreviewNumber) Publish(result, version, false);
    }

    void Publish(ClipboardPreview? item, long version, bool disk)
    {
        if (disposed || item == null || version != privacyVersion) return;
        // A snip is often announced twice: by Pictures and by the clipboard.
        // Match only the opposite source, so two real snips of the same size both show.
        if (item.IsImage)
        {
            string size = item.Text.Split('·')[0].TrimEnd();
            long now = Environment.TickCount64;
            if (fromFolder != disk && dimensions == size && now - pairedAt < 1750)
            {
                dimensions = "";
                return;
            }
            pairedAt = now;
            dimensions = size;
            fromFolder = disk;
        }
        receive(item);
    }

    static string Source(nint window)
    {
        if (window == 0) return "";
        GetWindowThreadProcessId(window, out uint pid);
        if (pid == 0) return "";
        try { using var process = Process.GetProcessById((int)pid); return process.ProcessName; }
        catch (Exception) { return ""; }
    }

    static bool Matches(string name, string[] list) =>
        list.Any(prefix => name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));

    static bool Denied(uint format)
    {
        if (!IsClipboardFormatAvailable(format)) return false;
        // Only an explicit DWORD 1 permits preview when the marker is present.
        nint handle = GetClipboardData(format);
        if (handle == 0 || GlobalSize(handle) < 4) return true;
        nint data = GlobalLock(handle);
        if (data == 0) return true;
        try { return Marshal.ReadInt32(data) != 1; }
        finally { GlobalUnlock(handle); }
    }

    static (bool ready, ClipboardPreview? preview) TryRead(uint number, bool hide)
    {
        if (GetClipboardSequenceNumber() != number) return (true, null);
        if (!OpenClipboard(0)) return (false, null);
        byte[]? png = null;
        string? file = null;
        string app;
        bool shot;
        try
        {
            if (GetClipboardSequenceNumber() != number || IsClipboardFormatAvailable(Exclude)) return (true, null);
            app = Source(GetClipboardOwner());
            if (Matches(app, ProtectedApps) || Matches(Source(GetForegroundWindow()), ProtectedApps) ||
                Denied(History) || Denied(Cloud)) return (true, null);
            shot = Matches(app, ScreenApps);
            if (hide) app = "";
            if (IsClipboardFormatAvailable(Drop))
            {
                var files = GetClipboardData(Drop);
                var path = new StringBuilder(32768);
                if (files == 0 || DragQueryFile(files, 0, path, (uint)path.Capacity) == 0) return (true, null);
                file = path.ToString();
            }
            else if (IsClipboardFormatAvailable(Dib) || IsClipboardFormatAvailable(DibV5))
            {
                // Sample a DIB directly: no full-size desktop bitmap is retained.
                var picture = Locked(Dib, (ptr, len) => Sample(ptr, len, hide, app, shot))
                    ?? Locked(DibV5, (ptr, len) => Sample(ptr, len, hide, app, shot));
                if (picture != null) return (true, picture);
            }
            if (file == null && IsClipboardFormatAvailable(Png))
            {
                png = Locked(Png, (ptr, len) =>
                {
                    if (len is < 24 or > 33554432) return null;
                    var bytes = new byte[hide ? 24 : len];
                    Marshal.Copy(ptr, bytes, 0, bytes.Length);
                    return bytes;
                });
                if (hide && png != null)
                {
                    int width = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16));
                    int height = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20));
                    return (true, ValidSize(width, height) ? Picture(width, height, 0, null, "", shot) : null);
                }
            }
            else if (file == null && IsClipboardFormatAvailable(UnicodeText))
            {
                string? text = hide ? "Содержимое скрыто" : Locked(UnicodeText, (ptr, len) =>
                    Clean(Marshal.PtrToStringUni(ptr, Math.Min(len / 2, 360)) ?? ""));
                if (!string.IsNullOrWhiteSpace(text))
                    return (true, new ClipboardPreview("Скопировано", text, null, app, false, false));
            }
        }
        finally { CloseClipboard(); }
        if (file != null) return (true, ReadFile(file, hide, app, false));
        if (png == null) return (true, null);
        using var buffer = new MemoryStream(png, false);
        return (true, Decode(buffer, hide, app, shot));
    }

    static T? Locked<T>(uint format, Func<nint, int, T?> read) where T : class
    {
        var handle = GetClipboardData(format);
        if (handle == 0) return null;
        nuint size = GlobalSize(handle);
        if (size == 0 || size > int.MaxValue) return null;
        var data = GlobalLock(handle);
        if (data == 0) return null;
        try { return read(data, (int)size); }
        finally { GlobalUnlock(handle); }
    }

    static string Clean(string text)
    {
        int end = text.IndexOf('\0');
        if (end >= 0) text = text[..end];
        var line = new StringBuilder();
        bool space = false;
        foreach (char ch in text)
        {
            if (char.IsWhiteSpace(ch)) { space = line.Length > 0; continue; }
            if (char.IsControl(ch) || ch is >= '\u202A' and <= '\u202E' or >= '\u2066' and <= '\u2069') continue;
            if (space) line.Append(' ');
            space = false;
            line.Append(ch);
            if (line.Length >= 142 && !char.IsHighSurrogate(ch)) return line.Append('…').ToString();
        }
        return line.ToString();
    }

    static ClipboardPreview Picture(int width, int height, long bytes, BitmapSource? image, string app, bool shot)
    {
        string size = $"{width} × {height} пикс.";
        if (bytes > 0) size += bytes switch
        {
            >= 1048576 => $"  ·  {bytes / 1048576d:0.#} МБ",
            >= 1024 => $"  ·  {bytes / 1024d:0.#} КБ",
            _ => $"  ·  {bytes} Б"
        };
        return new ClipboardPreview(shot ? "Снимок экрана" : "Изображение", size, image, app, true, shot);
    }

    static bool ValidSize(int w, int h) => w > 0 && h > 0 && (long)w * h <= 100_000_000;

    static ClipboardPreview? Sample(nint ptr, int length, bool hide, string app, bool shot)
    {
        if (length < 40) return null;
        int header = Marshal.ReadInt32(ptr);
        if (header is not (40 or 52 or 56 or 108 or 124) || header > length) return null;
        int w = Marshal.ReadInt32(ptr, 4), signedHeight = Marshal.ReadInt32(ptr, 8);
        if (signedHeight == int.MinValue) return null;
        int h = Math.Abs(signedHeight);
        if (!ValidSize(w, h)) return null;
        int bits = Marshal.ReadInt16(ptr, 14), mode = Marshal.ReadInt32(ptr, 16);
        if (bits is not (24 or 32) || mode is not (0 or 3)) return null;
        int offset = header + (header == 40 && mode == 3 ? 12 : 0);
        int bpp = bits / 8, stride = (w * bpp + 3) & ~3;
        if ((long)stride * h + offset > length) return null;
        if (hide) return Picture(w, h, length, null, app, shot);
        double scale = Math.Min(1, 144d / Math.Max(w, h));
        int tw = Math.Max(1, (int)(w * scale)), th = Math.Max(1, (int)(h * scale));
        byte[] pixels = new byte[tw * th * 3];
        int dest = 0;
        for (int y = 0; y < th; y++)
        {
            int row = (int)((y + .5) * h / th);
            int start = offset + (signedHeight > 0 ? h - row - 1 : row) * stride;
            for (int x = 0; x < tw; x++)
            {
                int pos = start + (int)((x + .5) * w / tw) * bpp;
                pixels[dest++] = Marshal.ReadByte(ptr, pos);
                pixels[dest++] = Marshal.ReadByte(ptr, pos + 1);
                pixels[dest++] = Marshal.ReadByte(ptr, pos + 2);
            }
        }
        var image = BitmapSource.Create(tw, th, 96, 96, PixelFormats.Bgr24, null, pixels, tw * 3);
        image.Freeze();
        return Picture(w, h, length, image, app, shot);
    }

    static ClipboardPreview? Decode(Stream stream, bool hide, string app, bool shot)
    {
        const BitmapCreateOptions options = BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile;
        var info = BitmapFrame.Create(stream, options, BitmapCacheOption.None);
        int width = info.PixelWidth, height = info.PixelHeight;
        if (!ValidSize(width, height)) return null;
        if (hide) return Picture(width, height, stream.Length, null, "", shot);
        stream.Position = 0;
        var image = new BitmapImage();
        image.BeginInit();
        image.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
        image.StreamSource = stream;
        image.CacheOption = BitmapCacheOption.OnLoad;
        if (width >= height) image.DecodePixelWidth = Math.Min(width, 144);
        else image.DecodePixelHeight = Math.Min(height, 144);
        image.EndInit();
        image.Freeze();
        return Picture(width, height, stream.Length, image, app, shot);
    }

    static ClipboardPreview? ReadFile(string path, bool hide, string app, bool shot)
    {
        if (Path.GetExtension(path).ToLowerInvariant() is not (".png" or ".jpg" or ".jpeg" or ".gif" or ".bmp" or ".webp" or ".tiff")) return null;
        // Never follow a network path or fetch an offline cloud placeholder for a thumbnail.
        if (!Path.IsPathFullyQualified(path) || !char.IsAsciiLetter(path[0]) ||
            new DriveInfo(Path.GetPathRoot(path)!).DriveType != DriveType.Fixed ||
            (File.GetAttributes(path) & (FileAttributes.Offline | FileAttributes.ReparsePoint | (FileAttributes)0x400000)) != 0) return null;
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        return Decode(stream, hide, app, shot);
    }

    static string ScreenshotPath()
    {
        var folder = new Guid("b7bede81-df94-4682-a7d8-57a52620b86f");
        int hr = SHGetKnownFolderPath(ref folder, 0x4000, 0, out nint value);
        try
        {
            if (hr >= 0 && Marshal.PtrToStringUni(value) is { Length: > 0 } path) return path;
        }
        finally { Marshal.FreeCoTaskMem(value); }
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Screenshots");
    }

    void WatchScreenshots(string folder)
    {
        if (folder.StartsWith(@"\\") || !Path.IsPathFullyQualified(folder) ||
            new DriveInfo(Path.GetPathRoot(folder)!).DriveType != DriveType.Fixed) return;
        bool exists = Directory.Exists(folder);
        var root = exists ? folder : Path.GetDirectoryName(folder);
        if (!Directory.Exists(root)) return;
        watcher = new FileSystemWatcher(root)
        {
            IncludeSubdirectories = !exists,
            NotifyFilter = NotifyFilters.FileName
        };
        void OnFile(object sender, FileSystemEventArgs e)
        {
            if (disposed || !string.Equals(Path.GetDirectoryName(e.FullPath), folder, StringComparison.OrdinalIgnoreCase)) return;
            dispatcher.BeginInvoke(() => ReadShot(e.FullPath));
        }
        watcher.Created += OnFile;
        watcher.Renamed += OnFile;
        watcher.EnableRaisingEvents = true;
    }

    async void ReadShot(string path)
    {
        long version = privacyVersion;
        bool hide = mask;
        for (int i = 0; i < 5; i++)
        {
            await Task.Delay(i == 0 ? 180 : 120);
            if (disposed || version != privacyVersion) return;
            ClipboardPreview? item;
            try { item = await Task.Run(() => ReadFile(path, hide, "", true)); }
            catch (Exception) { continue; } // The snipping tool may still be encoding its PNG.
            Publish(item, version, true);
            return;
        }
    }

    [DllImport("user32")] static extern bool AddClipboardFormatListener(nint hwnd);
    [DllImport("user32")] static extern bool RemoveClipboardFormatListener(nint hwnd);
    [DllImport("user32")] static extern uint GetClipboardSequenceNumber();
    [DllImport("user32")] static extern bool OpenClipboard(nint hwnd);
    [DllImport("user32")] static extern bool CloseClipboard();
    [DllImport("user32")] static extern nint GetClipboardOwner();
    [DllImport("user32")] static extern nint GetForegroundWindow();
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(nint hwnd, out uint pid);
    [DllImport("user32")] static extern nint GetClipboardData(uint format);
    [DllImport("user32")] static extern bool IsClipboardFormatAvailable(uint format);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern uint RegisterClipboardFormat(string name);
    [DllImport("kernel32")] static extern nuint GlobalSize(nint memory);
    [DllImport("kernel32")] static extern nint GlobalLock(nint memory);
    [DllImport("kernel32")] static extern bool GlobalUnlock(nint memory);
    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern uint DragQueryFile(nint drop, uint index, StringBuilder file, uint capacity);
    [DllImport("shell32")] static extern int SHGetKnownFolderPath(ref Guid id, uint flags, nint token, out nint path);
}
