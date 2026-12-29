using System.Windows.Media;
using System.Windows.Media.Imaging;
using DynamicIsland.Core;

namespace DynamicIsland.UI;

public partial class TopWindow
{
    // Compare the same instant of the moving sky, with the optional generic
    // sparks disabled. Only the weather-specific response can change pixels.
    void WeatherRevealProof(Action<bool,string> check,Action<string> snap)
    {
        Page(0);UpdateLayout();
        var date=new DateTime(2026,6,15,13,0,0);
        int width=(int)Math.Ceiling(snow.ActualWidth),height=(int)Math.Ceiling(151*Scale);
        byte[] Frame(double seconds)
        {
            snow.Sample(date,seconds);
            var view=new DrawingVisual();
            using(var dc=view.RenderOpen())snow.PaintScene(dc);
            var image=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
            image.Render(view);
            var pixels=new byte[4*width*height];
            image.CopyPixels(pixels,4*width,0);
            return pixels;
        }
        check(snow.Playing && width>0,"Weather stage is running");
        snow.Forecast=new Conditions(18,3,true); // Cover clouds in Auto as well.
        double t=Math.Ceiling(snow.SnowTime)+4;
        for(int mode=0;mode<SkyLandscape.Names.Length;mode++,t+=2)
        {
            snow.Options(mode,2,true,false,false,false,false,1);
            var rest=Frame(t);
            var restClosing=Frame(t+.07);
            snow.Sample(date,t-.135);snow.Reveal(true);
            var open=Frame(t);
            snap("weather-reveal-"+mode);
            snow.Reveal(false);
            check(!rest.SequenceEqual(open) && open.SequenceEqual(Frame(t)) &&
                !restClosing.SequenceEqual(Frame(t+.07)),"Weather open, reverse and close "+SkyLandscape.Names[mode]);
        }
        foreach(bool animate in new[]{true,false})
        {
            snow.Set(true,animate,Scale,true);
            snow.Options(7,2,true,true,animate,false,false,1);
            var rest=Frame(t);
            snow.Sample(date,t-.135);snow.Reveal(true);
            check(rest.SequenceEqual(Frame(t)),animate?"Saving mode skips weather accents":"Motion off skips weather accents");
            t+=2;
        }
        snow.Sample(null,null);DisplaySnow();
    }
}
