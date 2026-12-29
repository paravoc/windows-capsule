using System.Windows;
using System.Windows.Media;
using DynamicIsland.Core;

namespace DynamicIsland.UI;

// A single miniature landscape. All of its large geometry is retained, including
// the two curtains of light. Dynamic details share SnowScene's existing clock.
internal sealed class SkyLandscape
{
    internal static readonly string[] Names=["Авто","Рассвет","День","Закат","Сияние","Туман","Дождь","Гроза","Иней"];
    internal readonly record struct Scene(double Hour,Sky Sky,bool Ice);
    // Values 0–8 were combined presets. Keep their meaning for existing profiles
    // and saved previews. New selections store one row and one column together.
    internal static (int time,int weather) Decode(int mode)=>mode switch
    {
        1 or 2 or 3 or 4=>(mode,1),
        5=>(1,3),6=>(2,4),7=>(3,5),8=>(4,7),
        >=10 and <=57 when mode%10<=7=>(mode/10-1,mode%10),
        _=>(0,0)
    };

    internal static int Compose(int time,int weather)=>
        time is >=0 and <=4 && weather is >=0 and <=7 && (time!=0 || weather!=0)?10*(time+1)+weather:0;

    internal static Scene Select(int mode,DateTime now,Conditions? local)
    {
        var (time,weather)=Decode(mode);
        double hour=time switch {1=>6.1,2=>13,3=>18.65,4=>23,_=>now.TimeOfDay.TotalHours};
        bool winter=now.Month is 12 or 1 or 2;
        var sky=weather switch
        {
            1=>Sky.Clear,2=>Sky.Cloud,3=>Sky.Mist,4=>Sky.Rain,5=>Sky.Thunder,6 or 7=>Sky.Snow,
            _=>local?.Sky??(winter?Sky.Snow:Sky.Clear)
        };
        bool ice=weather==7 || weather==0 && (local?.Degrees<=0 || local==null && winter);
        return new(hour,sky,ice);
    }

    static T Fix<T>(T brush) where T:Freezable {brush.Freeze();return brush;}
    static Color C(uint rgb,byte a=255)=>Color.FromArgb(a,(byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb);
    static SolidColorBrush Paint(uint rgb,byte a=255)=>Fix(new SolidColorBrush(C(rgb,a)));
    static LinearGradientBrush Fade(double angle,params (double at,uint rgb,byte alpha)[] stops)
    {
        var g=new LinearGradientBrush{StartPoint=new(0,0),EndPoint=angle==0?new(1,0):new(0,1)};
        foreach(var (at,rgb,a) in stops)g.GradientStops.Add(new(C(rgb,a),at));
        return Fix(g);
    }
    static RadialGradientBrush Bloom(Color c)
    {
        var b=new RadialGradientBrush();
        foreach(var (at,alpha) in new[]{(0d,1d),(.19,.62),(.46,.22),(1d,0d)})
            b.GradientStops.Add(new(Color.FromArgb((byte)(c.A*alpha),c.R,c.G,c.B),at));
        return Fix(b);
    }
    static Color Blend(Color a,Color b,double f)
    {
        byte L(double x,double y)=>(byte)Math.Clamp(Math.Round(x+(y-x)*f),0,255);
        return Color.FromArgb(L(a.A,b.A),L(a.R,b.R),L(a.G,b.G),L(a.B,b.B));
    }
    static double S(double x){x=Math.Clamp(x,0,1);return x*x*(3-2*x);}
    // The chosen hour controls the position and colour of the light.
    static readonly (double time,uint zenith,uint air,uint horizon,uint glow)[] Keys=[
        (0,0x050b25,0x17285b,0x485a92,0x82bbff),
        (4,0x08112c,0x312c62,0x9a6f9c,0x94bbff),
        (5.3,0x151b48,0x723f86,0xe68c97,0xff85ad),
        (6.2,0x242757,0xbd608e,0xffb478,0xffb07b),
        (8.4,0x102c5d,0x617fbb,0xffcf9e,0xffcc79),
        (12,0x062654,0x127fb3,0x93e2e8,0xffedb1),
        (15.8,0x10295b,0x3989b4,0x92d6e5,0xffda8b),
        (17.7,0x181847,0x854279,0xfe9770,0xffb158),
        (18.7,0x211448,0x98396d,0xff673a,0xff8030),
        (19.8,0x140e36,0x512767,0xc45c84,0xeb4680),
        (21.5,0x090c2c,0x1d2864,0x625daa,0x8e9fff),
        (24,0x050b25,0x17285b,0x485a92,0x82bbff)];
    readonly record struct Palette(Brush Sky,Brush Glow,Brush Water,Brush Far,Brush Near,Brush Spark);
    static Palette Create(double hour,Sky weather)
    {
        int i=1;
        while(i<Keys.Length-1 && hour>Keys[i].time)i++;
        var a=Keys[i-1];var b=Keys[i];double f=S((hour-a.time)/(b.time-a.time));
        double wet=weather switch {Sky.Thunder=>.62,Sky.Rain=>.46,Sky.Snow=>.27,Sky.Cloud=>.30,Sky.Mist=>.48,_=>0};
        Color B(uint x,uint y,uint storm)=>Blend(Blend(C(x),C(y),f),C(storm),wet);
        var top=B(a.zenith,b.zenith,0x091026);
        var sky=B(a.air,b.air,0x253751);
        var baseSky=B(a.horizon,b.horizon,weather==Sky.Thunder?0x7284adu:0x9ac4d6u);
        var light=B(a.glow,b.glow,0x8ccdfb);
        var bg=new LinearGradientBrush{StartPoint=new(0,0),EndPoint=new(0,1)};
        bg.GradientStops.Add(new(top,0));bg.GradientStops.Add(new(sky,.56));bg.GradientStops.Add(new(baseSky,.81));
        var water=Fix(new LinearGradientBrush(Blend(top,baseSky,.62),C(0x040919),90));
        return new(Fix(bg),Bloom(light),water,Fix(new SolidColorBrush(Blend(top,baseSky,.36))),
            Fix(new SolidColorBrush(Blend(C(0x060d24),sky,.37))),Fix(new SolidColorBrush(Blend(C(0xffffff),light,.52))));
    }
    static readonly Brush Coast=Paint(0x04091a),BlueGlow=Bloom(C(0x79aaff,165)),
        Warm=Paint(0xfff1bf),Moon=Paint(0xfff9df),Aqua=Bloom(C(0x16f7bb,130)),
        Lavender=Bloom(C(0x9861ff,130)),Mist=Bloom(C(0xedf5ff,155)),
        Left=Fade(0,(0,0x020513,222),(.3,0x060819,175),(.55,0x050d18,36),(.72,0x06081c,0),(1,0x030615,65)),
        Open=Fade(0,(0,0x060718,213),(.32,0x080a1b,167),(.61,0x111425,0),(.78,0x0b1021,149),(1,0x050918,215)),
        Header=Fade(90,(0,0x000215,165),(.26,0x000215,25),(.66,0x000215,0),(1,0x070b15,247)),
        Tail=Fade(90,(0,0x070b15,255),(1,0x12142c,62)),Veil=Paint(0x000310,158);
    static readonly SolidColorBrush[] Stars=Enumerable.Range(0,32).Select(i=>Paint(0xe4f6ff,(byte)(i*8))).ToArray();
    static readonly SolidColorBrush[] Ripples=Enumerable.Range(0,16).Select(i=>Paint(0xffedbc,(byte)(i*11))).ToArray();
    static readonly Pen Streak=Fix(new Pen(Fade(0,(0,0x88cff9,0),(1,0xfffbea,236)),1.15));
    static readonly Geometry Crescent=Fix(Geometry.Parse("M2,-12 A12.2,12.2 0 1 0 12,5 Q-3,8 -3,-4 Q-3,-9 2,-12Z"));
    static readonly Geometry[] Peaks=Enumerable.Range(0,3).Select(Mountain).ToArray();
    static readonly Lazy<ImageSource> Emerald=new(()=>Ribbon(false)),Iris=new(()=>Ribbon(true));
    static readonly Rect Curtain=new(-52,-60,555,158);
    static readonly (double x,double y,double r,double phase)[] Lights=SkyLights();
    static (double,double,double,double)[] SkyLights()
    {
        var rng=new Random(71);
        return Enumerable.Range(0,95).Select(i=>(rng.NextDouble()*440,rng.NextDouble()*91,
            .42+rng.NextDouble()*.82,rng.NextDouble()*Math.Tau)).ToArray();
    }
    static Geometry Mountain(int band)
    {
        double[][] points=[
            [64,46,57,51,59,46,55,64,61,73,71,79,72,76,71,68,76,84,86,79,69,76,55,52,61],
            [73,62,70,64,72,79,76,68,72,84,77,85,80,87,83,89,91,97,96,94,83,82,73,78,62],
            [74,78,83,80,88,93,94,96,100,98,105,109,108,119,124,125,124,126,122,107,98,94,91,88,77]];
        var random=new Random(band+106);
        var g=new StreamGeometry();var p=points[band];
        using(var path=g.Open())
        {
            path.BeginFigure(new(-2,band==2?135:102),true,true);
            for(int i=0;i<=440;i++)
            {
                double n=i/440d*(p.Length-1);int k=Math.Min(p.Length-2,(int)n);
                double y=p[k]+(p[k+1]-p[k])*(n-k)+Math.Sin(i*.53)*1.1+random.NextDouble()*2;
                if(band==2 && (i<108 || i>360) && random.NextDouble()>.63)
                {
                    double tree=4+random.NextDouble()*13;
                    path.LineTo(new(i-2,y),false,true);
                    path.LineTo(new(i,y-tree),false,true);
                    path.LineTo(new(i+2,y),false,true);
                }
                path.LineTo(new(i,y),false,true);
            }
            path.LineTo(new(444,band==2?135:102),false,true);
        }
        return Fix(g);
    }

    // One retained, folded veil of light. The gradients and fine light rays
    // are built once. Only the two layer transforms drift during playback.
    static ImageSource Ribbon(bool upper)
    {
        var group=new DrawingGroup();
        uint mint=upper?0x9c6fffu:0x38ffbfu;
        double Wave(double x)=>upper?35+14*Math.Sin(x*.018+2.6)+7*Math.Cos(x*.033):
            49+18*Math.Sin(x*.021+.3)+8*Math.Sin(x*.034+.42);
        using(var dc=group.Open())
        {
            for(int i=-42;i<490;i+=3)
            {
                var y=Wave(i);
                double size=42+17*Math.Cos(i*.038)+8*Math.Sin(i*.051);
                double a=(.6+.34*Math.Sin(i*.037+2))*(upper?.56:.78);
                var b=Fade(90,(0,0x3f53ff,0),(.58,mint,(byte)(a*54)),(.83,mint,(byte)(a*174)),
                    (.88,upper?0x67a8ffu:0x9effcbu,(byte)(a*150)),(1,mint,0));
                var strip=new StreamGeometry();
                using(var p=strip.Open())
                {
                    p.BeginFigure(new(i+19,y-size),true,true);
                    p.LineTo(new(i+23,y-size),false,false);
                    p.LineTo(new(i+3.6,Wave(i+3)+6),false,false);
                    p.LineTo(new(i,y+6),false,false);
                }
                dc.DrawGeometry(b,null,Fix(strip));
            }
        }
        var art=new DrawingVisual();
        using(var dc=art.RenderOpen())
        {
            dc.PushTransform(new TranslateTransform(-Curtain.X,-Curtain.Y));
            dc.DrawDrawing(Fix(group));dc.Pop();
        }
        var image=new System.Windows.Media.Imaging.RenderTargetBitmap(1110,316,192,192,PixelFormats.Pbgra32);
        image.Render(art);return Fix(image);
    }

    static readonly Rect Field=new(0,0,440,132),SeaLine=new(0,98,440,34);
    readonly record struct Picture(int Minute,Sky Weather);
    Picture last=new(-1,Sky.Clear);
    Palette ink;
    ScaleTransform? map;
    static readonly Brush Cloud=Bloom(C(0xcbe5fa,95));
    static readonly Brush Sunrise=Bloom(C(0xffbf7c,201)),Afterglow=Bloom(C(0xff6a69,191));
    static readonly Geometry Rays=Fix(Geometry.Parse(
        "M-2,-14 L0,-43 2,-14 Z M9,-12 L30,-30 12,-9 Z M14,-2 L47,0 14,2 Z M12,9 L29,29 9,12 Z "+
        "M2,14 L0,43 -2,14 Z M-9,12 L-30,30 -12,9 Z M-14,2 L-47,0 -14,-2 Z M-12,-9 L-29,-29 -9,-12 Z"));
    static readonly Pen Drops=Fix(new Pen(Paint(0x9fe5ff,186),.88));
    static readonly Pen Bolt=Fix(new Pen(Paint(0xc8e8ff,211),1.25));
    static readonly Geometry Flash=Fix(Geometry.Parse("M278,-3 L294,19 287,20 311,42 301,39 309,55 323,63 320,64 342,92 M308,42 L322,38 325,33 344,32 M293,19 L279,25 280,31 267,36"));
    static readonly Brush FlashLight=Bloom(C(0x9cabff,188));
    ScaleTransform Map(double w,double h)
    {
        double x=w/440,y=h/132;
        if(map==null || map.ScaleX!=x || map.ScaleY!=y)map=Fix(new ScaleTransform(x,y));
        return map;
    }

    internal void Draw(DrawingContext dc,Scene scene,double w,double h,double seconds,double quiet,
        bool detail,bool lightning,bool weatherBadge,bool subpage,double level,Vector sway,double pulse=0,bool lens=false)
    {
        double t=seconds,hr=scene.Hour;
        double full=S((h-41)/92),band=Math.Min(151,h);
        double night=S((Math.Abs(hr-12)-6.4)/2.95);
        double wet=scene.Sky switch { Sky.Thunder=>1,Sky.Rain=>.9,Sky.Cloud=>.74,Sky.Mist=>.64,Sky.Snow=>.33,_=>0 };
        var key=new Picture((int)(hr*60),scene.Sky);
        if(key!=last){last=key;ink=Create(hr,scene.Sky);}
        double mood=level*(1-quiet*.52*(1-full))*(1-(subpage?.61:.04)*full);
        // The scenery supplies a translucent tint, while the actual weather
        // and celestial bodies keep their contrast over the desktop.
        double clearGlass=lens?1-full:0;
        dc.PushOpacity(Math.Clamp(mood,0,1));
        if(h>band)dc.DrawRectangle(Tail,null,new(0,band-1,w,h-band+1));
        dc.PushTransform(Map(w,band));
        if(clearGlass>0)dc.PushOpacity(1-.82*clearGlass);
        dc.DrawRectangle(ink.Sky,null,Field);
        if(clearGlass>0)dc.Pop();
        // The middle-right gap in the expanded header is left clear for the sun.
        double x=309-51*full+Math.Clamp((hr-12)*2,-10,10)+sway.X*.42;
        double y=78-43*Math.Cos((hr-12)*Math.PI/14)+full*19*Math.Clamp(1-Math.Abs(hr-12)/7,0,1);
        // Keep the landscape covering the island as it changes aspect ratio.
        // Only the light sources and individual layers move relative to it.
        double energy=Math.Abs(pulse);
        bool clear=scene.Sky==Sky.Clear;
        double aurora=clear?night*pulse:0;
        if(clear && energy>0 && night<1)
        {
            double sun=pulse*(1-night);
            if(hr<9)
            {
                x+=sun*7;y-=sun*19;
                dc.PushOpacity(Math.Abs(sun));
                dc.DrawEllipse(Sunrise,null,new(x,69),166,32);dc.Pop();
            }
            else if(hr<16.5)
            {
                double angle=sun*.57;
                double c=Math.Cos(angle),s=Math.Sin(angle);
                dc.PushOpacity(.58*Math.Abs(sun));
                dc.PushTransform(new MatrixTransform(c,s,-s,c,x,y));
                dc.DrawGeometry(Warm,null,Rays);
                dc.Pop();dc.Pop();
            }
            else
            {
                x+=sun*19;y+=sun*8;
                dc.PushOpacity(Math.Abs(sun));
                dc.DrawEllipse(Afterglow,null,new(x-46,61),190,56);dc.Pop();
            }
        }
        double lunarY=43+18*full-8*aurora;
        double lightY=y*(1-night)+lunarY*night;
        dc.PushOpacity((.87-.46*wet)*(1-.43*clearGlass));
        dc.DrawEllipse(ink.Glow,null,new(x,lightY+10),147,107);dc.Pop();
        if(night>.01)
        {
            dc.PushOpacity(night*(1-wet*.84));
            int count=detail?Lights.Length:36;
            for(int i=0;i<count;i++)
            {
                var z=Lights[i];
                double l=.58+.41*Math.Cos(z.phase+t*(.63+z.r*.53));
                var p=new Point(z.x+sway.X*z.r,z.y+sway.Y*z.r);
                var b=Stars[(int)(l*31)];
                dc.DrawEllipse(b,null,p,z.r,z.r);
                if(i%11==0 && l>.55)Star(dc,b,p.X,p.Y,4*l);
            }
            double pass=(t+4)%12;
            if(detail && pass<1.6)
            {
                double a=pass/1.6;
                var p=new Point(180+a*212,7+a*65);
                dc.PushOpacity(Math.Sin(Math.PI*a));
                dc.DrawLine(Streak,new(p.X-54,p.Y-16),p);dc.DrawEllipse(Stars[30],null,p,1.3,1.3);
                dc.Pop();
            }
            if(detail)
            {
                dc.DrawEllipse(Aqua,null,new(183+Math.Sin(t*.32)*49,49),181,58);
                dc.DrawEllipse(Lavender,null,new(362+Math.Sin(t*.24)*34,28),126,70);
                dc.PushTransform(new TranslateTransform(23*Math.Cos(t*.19)+21*aurora,7*Math.Sin(t*.38)-12*aurora));
                dc.DrawImage(Iris.Value,Curtain);dc.Pop();
                dc.PushTransform(new TranslateTransform(28*Math.Sin(t*.26)-22*aurora,7*Math.Sin(t*.3+2)+15*aurora));
                dc.DrawImage(Emerald.Value,Curtain);dc.Pop();
            }
            dc.Pop();
        }
        double disc=(1-wet)*(weatherBadge?.26+.74*full:1);
        if(disc>.05)
        {
            double horizontal=w/440,vertical=band/132;
            double radius=13*Math.Min(horizontal,vertical);
            double rx=radius/horizontal,ry=radius/vertical;
            dc.PushOpacity(disc*(1-night));
            dc.DrawEllipse(Warm,null,new(x,y),rx,ry);
            dc.DrawEllipse(ink.Spark,null,new(x,y),rx*.8,ry*.8);
            dc.Pop();
            if(night>0)
            {
                dc.PushOpacity(disc*night);
                dc.DrawEllipse(BlueGlow,null,new(x,lunarY),52,52);
                dc.PushTransform(new MatrixTransform(rx/13,0,0,ry/13,x,lunarY));
                dc.DrawGeometry(Moon,null,Crescent);dc.Pop();dc.Pop();
            }
        }
        if(wet>.01 || night<.9)
        {
            dc.PushOpacity(.3+.59*wet);
            for(int i=0;i<8;i++)
            {
                double cx=((99*i+t*(1.9+i%3)*1.75)%640)-100;
                double cy=32+8*(i%4)+5*Math.Cos(i*4.8+t*.22);
                if(scene.Sky==Sky.Cloud){cx+=pulse*(i%2==0?73:-47);cy+=pulse*(i%2==0?10:-7);}
                else if(scene.Sky==Sky.Thunder)cx-=pulse*(18+i*4);
                dc.DrawEllipse(Cloud,null,new(cx,cy),56+(i%3)*15,2+wet*17);
            }
            dc.Pop();
        }
        if(scene.Sky==Sky.Thunder && lightning && detail)
        {
            double age=(t+9)%13;
            // A single, local flash even if the natural storm coincides with opening.
            double flash=Math.Max(.68*S(age/.115)*S((.82-age)/.73),.52*Math.Max(0,pulse));
            if(flash>0)
            {
                dc.PushOpacity(flash);
                dc.DrawEllipse(FlashLight,null,new(303,26),127,85);
                dc.DrawGeometry(null,Bolt,Flash);dc.Pop();
            }
        }
        if(clearGlass>0)dc.PushOpacity(1-.68*clearGlass);
        dc.DrawGeometry(ink.Far,null,Peaks[0]);
        dc.DrawGeometry(ink.Near,null,Peaks[1]);
        dc.DrawRectangle(ink.Water,null,SeaLine);
        if(detail)
        {
            if(energy>0 && scene.Sky==Sky.Rain)
            {
                dc.PushOpacity(energy);
                for(int i=0;i<6;i++)
                    dc.DrawEllipse(null,Drops,new(105+56*i,101+3*(i%4)),(8+i%3*3)*(1+pulse*.7),1.2+energy);
                dc.Pop();
            }
            if(energy>0 && clear && hr>=16.5 && night<1)
            {
                dc.PushOpacity(energy*(1-night));
                dc.DrawEllipse(Sunrise,null,new(x,103),93,15);dc.Pop();
            }
            for(int i=0;i<15;i++)
            {
                double q=(i+t*.86)%15d;
                double cx=x+Math.Sin(6*i+t*1.65)*(1+q*.7);
                double len=(28-q)*(.58+.33*Math.Cos(i*4.7+t*.96));
                dc.DrawEllipse(Ripples[(int)((1-wet*.64)*14*S((15-q)/6)*S(q/2))],null,new(cx,99+q*2.15),len,.64);
            }
        }
        dc.DrawGeometry(Coast,null,Peaks[2]);
        if(clearGlass>0)dc.Pop();
        if(scene.Sky is Sky.Mist or Sky.Cloud)
        {
            dc.PushOpacity(scene.Sky==Sky.Mist?.87:.42);
            for(int i=0;i<5;i++)
            {
                double drift=scene.Sky==Sky.Mist?pulse:0;
                dc.DrawEllipse(Mist,null,new(i*104+40*Math.Sin(i+t*.24)+(i-2)*drift*52,63+i*9+drift*(i==2?-19:11)),154,18);
            }
            dc.Pop();
        }
        if(full<1){dc.PushOpacity((1-full)*(1-.84*clearGlass));dc.DrawRectangle(Left,null,Field);dc.Pop();}
        if(full>0)
        {
            dc.PushOpacity(full);dc.DrawRectangle(Open,null,Field);dc.DrawRectangle(Header,null,Field);dc.Pop();
        }
        if(weatherBadge && full<1){dc.PushOpacity(.68*(1-full)*(1-.61*clearGlass));dc.DrawRectangle(Veil,null,Field);dc.Pop();}
        dc.Pop();dc.Pop();
    }
    internal static void Star(DrawingContext dc,Brush b,double x,double y,double radius)
    {
        dc.DrawEllipse(b,null,new(x,y),radius,.51);dc.DrawEllipse(b,null,new(x,y),.51,radius);
    }
}
