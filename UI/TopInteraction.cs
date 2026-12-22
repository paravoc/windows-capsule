using System.Diagnostics;
using System.IO;
using System.Media;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;

namespace DynamicIsland.UI;

public partial class TopWindow
{
    MouseHook? outsideCallback;
    nint outsideHook;
    bool outsideClickPending;
    int outsideGeneration;
    SoundPlayer? openSound;
    long lastOpenSound;

    void WatchOutsideClicks(bool open)
    {
        if (!open)
        {
            outsideGeneration++;
            outsideClickPending = false;
            if (outsideHook != 0) UnhookWindowsHookEx(outsideHook);
            outsideHook = 0;
            return;
        }

        // WH_MOUSE_LL runs the callback on this dispatcher. It is installed only
        // while the panel is open and neither intercepts nor records user input.
        if (outsideHook != 0 || App.Checking || host == null || closed) return;
        outsideCallback ??= HandleOutsideMouse;
        outsideHook = SetWindowsHookEx(14, outsideCallback, GetModuleHandle(null), 0);
    }

    nint HandleOutsideMouse(int code, nint message, nint input)
    {
        const int leftDown = 0x0201, rightDown = 0x0204, middleDown = 0x0207, extraDown = 0x020B;
        if (code >= 0 && (int)message is leftDown or rightDown or middleDown or extraDown &&
            !outsideClickPending && form == Form.Open && !Miniature && !hidden &&
            host is { } source && IsWindowEnabled(source.Handle))
        {
            // The first field of MSLLHOOKSTRUCT is the cursor's screen position.
            var mouse = Marshal.PtrToStructure<MousePoint>(input);
            var position = Crop.PointFromScreen(new Point(mouse.X, mouse.Y));
            bool inside = new Rect(Crop.RenderSize).Contains(position) &&
                (Crop.Clip?.FillContains(position) ?? true);
            if (!inside && !satellites.Values.Any(part=>part.Contains(new Point(mouse.X,mouse.Y))))
            {
                outsideClickPending = true;
                int generation = outsideGeneration;
                Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
                {
                    if (generation != outsideGeneration) return;
                    outsideClickPending = false;
                    if (!closed && form == Form.Open && !Miniature && !hidden) ClosePanel();
                });
            }
        }
        return CallNextHookEx(0, code, message, input);
    }

    void PlayOpeningSound()
    {
        if (S.OpenSound) PlaySoftSound();
    }

    void PlaySoftSound()
    {
        if (App.Checking || Quiet) return;
        if (lastOpenSound != 0 && Stopwatch.GetElapsedTime(lastOpenSound).TotalMilliseconds < 420) return;
        lastOpenSound = Stopwatch.GetTimestamp();
        try
        {
            openSound ??= new SoundPlayer(CreateOpenSound());
            openSound.Play();
        }
        catch (InvalidOperationException) { }
    }

    static MemoryStream CreateOpenSound()
    {
        const int sampleRate = 24000, samples = 2400;
        var sound = new MemoryStream(44 + samples * 2);
        using var writer = new BinaryWriter(sound, System.Text.Encoding.ASCII, leaveOpen: true);
        writer.Write("RIFF"u8);
        writer.Write(36 + samples * 2);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(sampleRate);
        writer.Write(sampleRate * 2);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(samples * 2);
        for (int i = 0; i < samples; i++)
        {
            const int gap = 760, tapLength = 500;
            int tap = i / gap;
            int offset = i % gap;
            double sample = 0;
            if (tap < 3 && offset < tapLength)
            {
                double seconds = offset / (double)sampleRate;
                double attack = Math.Min(1, offset / 20d);
                double release = Math.Cos(offset * Math.PI / (2 * tapLength));
                double envelope = attack * release * release * Math.Exp(-seconds * 210);
                double fundamental = Math.Sin(seconds * 2 * Math.PI * (158 + 7 * tap));
                double strike = Math.Sin(seconds * 2 * Math.PI * 378) * Math.Exp(-seconds * 190);
                sample = (fundamental + strike * .24) * envelope * (1250 - 300 * tap);
            }
            writer.Write((short)sample);
        }
        sound.Position = 0;
        return sound;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct MousePoint { public int X, Y; }

    delegate nint MouseHook(int code, nint message, nint input);
    [DllImport("user32.dll", EntryPoint = "SetWindowsHookExW", SetLastError = true)]
    static extern nint SetWindowsHookEx(int type, MouseHook callback, nint module, uint thread);
    [DllImport("user32.dll")]
    static extern bool UnhookWindowsHookEx(nint hook);
    [DllImport("user32.dll")]
    static extern nint CallNextHookEx(nint hook, int code, nint message, nint input);
    [DllImport("user32.dll")]
    static extern bool IsWindowEnabled(nint window);
    [DllImport("kernel32.dll", EntryPoint = "GetModuleHandleW", CharSet = CharSet.Unicode)]
    static extern nint GetModuleHandle(string? name);
}
