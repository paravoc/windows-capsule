using System.Windows.Media;
using System.Windows.Media.Effects;

namespace DynamicIsland.UI;

internal static class GlassSurface
{
    // Keep a nonzero alpha even on clear glass. A zero-alpha pixel would
    // pass clicks through the layered window to the application underneath.
    static SolidColorBrush Tint(byte alpha)
    {
        var b=new SolidColorBrush(Color.FromArgb(alpha,0,0,0));
        b.Freeze();
        return b;
    }
    static readonly SolidColorBrush[] Fills=[Tint(15),Tint(52),Tint(108)];
    internal static Brush Base(int level)=>Fills[Math.Clamp(level,0,2)];
    internal static double Weather(int level)=>level switch{0=>.78,1=>.85,_=>.92};

    // Keep contrast local to the text on a light desktop.
    static DropShadowEffect Contrast()
    {
        var effect=new DropShadowEffect{Color=Colors.Black,ShadowDepth=.25,Direction=270,
            BlurRadius=2.7,Opacity=1,RenderingBias=RenderingBias.Performance};
        effect.Freeze();
        return effect;
    }
    internal static readonly DropShadowEffect Ink=Contrast();
}
