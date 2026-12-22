using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace DynamicIsland.Core;

internal static class GameHud
{
    [DllImport("user32")] static extern nint GetForegroundWindow();
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(nint window,out uint pid);
    [DllImport("user32")] static extern bool GetClientRect(nint window,out Rect bounds);
    [DllImport("user32")] static extern bool ClientToScreen(nint window,ref Point point);
    [StructLayout(LayoutKind.Sequential)] struct Rect { public int Left,Top,Right,Bottom; }

    internal static Rectangle Client(uint game)
    {
        var window=GetForegroundWindow();
        GetWindowThreadProcessId(window,out uint pid);
        var topLeft=new Point();
        if(game==0 || pid!=game || !GetClientRect(window,out var bounds) || !ClientToScreen(window,ref topLeft))
            return Rectangle.Empty;
        return new(topLeft.X,topLeft.Y,bounds.Right,bounds.Bottom);
    }

    internal static Rectangle Region(Rectangle bounds, double[] a)
    {
        if(bounds.IsEmpty || !GamePing.Valid(a))return Rectangle.Empty;
        var box=new Rectangle(bounds.Left+(int)(a[0]*bounds.Width),bounds.Top+(int)(a[1]*bounds.Height),
            (int)Math.Round(a[2]*bounds.Width),(int)Math.Round(a[3]*bounds.Height));
        return bounds.Contains(box) && GamePing.Fits(box.Width,box.Height)?box:Rectangle.Empty;
    }

    // Called only for a rectangle the user explicitly marked for this game.
    // No full-screen buffer and no path to disk, clipboard or a remote OCR service.
    internal static async Task<int?> Sample(uint game,double[] area)
    {
        var client=Client(game);
        var box=Region(client,area);
        if(box.IsEmpty)return null;
        using var source=new Bitmap(box.Width,box.Height,PixelFormat.Format32bppArgb);
        using(var g=Graphics.FromImage(source))
        {
            if(client!=Client(game))return null;
            g.CopyFromScreen(box.Location,Point.Empty,box.Size,CopyPixelOperation.SourceCopy);
        }
        return client==Client(game)?await Recognize(source):null;
    }

    static readonly Lazy<OcrEngine?> engine=new(() =>
        OcrEngine.TryCreateFromLanguage(new Windows.Globalization.Language("en-US")) ?? OcrEngine.TryCreateFromUserProfileLanguages());
    internal static bool Available
    {
        get {try{return engine.Value!=null;}catch(Exception){return false;}}
    }
    internal static async Task<int?> Recognize(Bitmap source)
    {
        if(!Available)return null;
        var first=await ReadDigits(source,false);
        if(!string.IsNullOrWhiteSpace(first))return GamePing.FromRegion(first);
        // Windows sometimes ignores an isolated digit. Extend the empty margin
        // with a unit (never a number), only if the first pass found no text.
        return GamePing.FromRegion(await ReadDigits(source,true));
    }

    static async Task<string> ReadDigits(Bitmap source,bool addUnit)
    {
        int zoom=Math.Clamp(72/source.Height,1,5);
        int w=source.Width*zoom+32+(addUnit?96:0),h=source.Height*zoom+24;
        using var image=new Bitmap(w,h,PixelFormat.Format32bppArgb);
        using(var g=Graphics.FromImage(image))
        {
            bool dark=source.GetPixel(0,0).GetBrightness()<.5;
            g.Clear(dark?Color.Black:Color.White);
            g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            g.DrawImage(source,16,12,source.Width*zoom,source.Height*zoom);
            if(addUnit)
            {
                using var font=new Font("Segoe UI",30,FontStyle.Bold,GraphicsUnit.Pixel);
                g.DrawString("ms",font,dark?Brushes.White:Brushes.Black,w-106,h/2-22);
            }
        }
        var data=image.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
        byte[] raw=new byte[w*h*4];
        try { Marshal.Copy(data.Scan0,raw,0,raw.Length); }
        finally { image.UnlockBits(data); }
        using var writer=new DataWriter();
        writer.WriteBytes(raw);
        using var bits=SoftwareBitmap.CreateCopyFromBuffer(writer.DetachBuffer(),BitmapPixelFormat.Bgra8,w,h,BitmapAlphaMode.Ignore);
        var result=await engine.Value!.RecognizeAsync(bits);
        return result.Text;
    }
}
