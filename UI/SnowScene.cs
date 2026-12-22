using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using DynamicIsland.Core;

namespace DynamicIsland.UI;

// One continuous field behind every view, clipped by the island itself.
internal sealed class SnowScene : FrameworkElement
{
    static readonly DependencyProperty TimeProperty = DependencyProperty.Register("SnowTime",
        typeof(double),typeof(SnowScene),new FrameworkPropertyMetadata(0d,FrameworkPropertyMetadataOptions.AffectsRender));
    static readonly DependencyProperty QuietProperty = DependencyProperty.Register("Quiet",
        typeof(double),typeof(SnowScene),new FrameworkPropertyMetadata(0d,FrameworkPropertyMetadataOptions.AffectsRender));
    static readonly Geometry Crystal=MakeCrystal();
    static readonly Brush[] Ink=Enumerable.Range(0,32).Select(n=>{
        var b=new SolidColorBrush(Color.FromArgb((byte)(n*8),231,242,255));b.Freeze();return (Brush)b;
    }).ToArray();
    // A translucent pen avoids a separate full-surface opacity layer per crystal.
    static readonly Pen[] Branch=Ink.Select(brush=>{
        var p=new Pen(brush,.64){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
        p.Freeze();return p;
    }).ToArray();
    static Geometry MakeCrystal()
    {
        var ice=new StreamGeometry();
        using(var path=ice.Open())
        {
            for(int i=0;i<6;i++)
            {
                double a=i*Math.PI/3,cos=Math.Cos(a),sin=Math.Sin(a);
                Point P(double x,double y)=>new(x*cos-y*sin,y*cos+x*sin);
                path.BeginFigure(new Point(),false,false);
                path.LineTo(P(3.55,0),true,false);
                path.BeginFigure(P(2.85,-.95),false,false);
                path.LineTo(P(1.95,0),true,false);
                path.LineTo(P(2.85,.95),true,false);
            }
        }
        ice.Freeze();return ice;
    }
    // Back ridges change height more slowly than the foreground drift.
    static readonly Geometry Ridge=Geometry.Parse("M-10,42 L-10,32 L0,31 Q18,29 32,31 T60,30 Q74,24 86,27 T104,25 Q113,24 120,23 L130,22 L130,42 Z");
    static readonly Geometry Drift=Geometry.Parse("M-10,42 L-10,32 L0,30 C18,27 24,34 44,32 S63,28 77,30 C88,32 95,25 105,26 S115,27 120,24 L130,22 L130,42 Z");
    static readonly LinearGradientBrush Frost=Gradient(0x10,0x82,0xdb);
    static readonly LinearGradientBrush Haze=Gradient(0x04,0x33,0x71);
    static LinearGradientBrush Gradient(byte left,byte middle,byte right)
    {
        var g=new LinearGradientBrush();
        g.GradientStops.Add(new(Color.FromArgb(left,168,190,224),0));
        g.GradientStops.Add(new(Color.FromArgb(middle,207,225,249),.68));
        g.GradientStops.Add(new(Color.FromArgb(right,232,242,255),1));
        g.Freeze();return g;
    }
    static readonly (double x,double y,double r,double speed,double phase)[] flakes=MakeSnow();
    static readonly (double x,double y,double r,double speed,double phase)[] distant=MakeDistant();
    static (double,double,double,double,double)[] MakeDistant()
    {
        Random random=new(318);
        return Enumerable.Range(0,156).Select(i=>(
            (random.NextDouble()-.5)*430,random.NextDouble()*370,
            .46+random.NextDouble()*.57,5+random.NextDouble()*8,random.NextDouble()*Math.Tau)).ToArray();
    }
    static (double,double,double,double,double)[] MakeSnow()
    {
        Random random=new(1240);
        return Enumerable.Range(0,33).Select(i=>(
            i<10?5+random.NextDouble()*51:56+random.NextDouble()*61,
            random.NextDouble()*37,
            .36+random.NextDouble()*.58,
            4.1+random.NextDouble()*7.2,
            random.NextDouble()*Math.Tau)).ToArray();
    }

    bool active,animated,busy;
    Conditions? forecast;
    internal Conditions? Forecast
    {
        get=>forecast;
        set{if(value==forecast)return;forecast=value;InvalidateVisual();}
    }
    static readonly Pen RainPen=new(new SolidColorBrush(Color.FromArgb(146,138,209,255)),.95);
    static readonly SolidColorBrush SteamCloud=new(Color.FromArgb(24,178,203,225));
    static readonly SolidColorBrush Sunbeam=new(Color.FromArgb(36,255,194,81));
    void DrawWeather(DrawingContext dc,Conditions sky,double w,double h,double t,double quiet)
    {
        double strength=(1-.38*quiet)*(h<60?1:.6);
        dc.PushOpacity(strength);
        if(sky.Sky is Sky.Rain or Sky.Thunder)
        {
            foreach(var d in distant)
            {
                double x=w/2+d.x+sway.X*d.r;
                if(x<0 || x>w+5)continue;
                double y=(d.y+t*(60+6*d.speed))%380-8+sway.Y*d.r;
                if(y>h)continue;
                dc.DrawLine(RainPen,new(x,y),new(x-2*d.r,y+7*d.r));
            }
        }
        else if(sky.Sky is Sky.Cloud or Sky.Mist)
        {
            for(int i=0;i<7;i++)
            {
                double x=((w+138)*i/7+t*(i%3+3))%(w+138)-69;
                dc.DrawEllipse(SteamCloud,null,new(x+sway.X,h+2+Math.Sin(t*.35+i)*3),42+i*3,7+i%4*2);
            }
        }
        else if(sky.Day)
        {
            for(int i=0;i<4;i++)
            {
                double r=6+i*5+Math.Sin(t*.78)*1.5;
                dc.DrawEllipse(Sunbeam,null,new(w-15+sway.X,1),r,r);
            }
        }
        else foreach(var d in distant)
        {
            double x=w/2+d.x+sway.X*d.r;
            if(x<0 || x>w || d.y>h)continue;
            dc.DrawEllipse(Ink[(int)(13+9*Math.Sin(t*1.35+d.phase))],null,new(x,d.y),d.r,d.r);
        }
        dc.Pop();
    }
    readonly ScaleTransform units=new();
    double elapsed;
    Vector sway;
    internal void Sway(Vector shift)
    {
        if(sway==shift)return;
        sway=shift;
        if(active)InvalidateVisual();
    }
    internal double SnowTime=>(double)GetValue(TimeProperty);
    internal bool Playing=>animated && active && IsVisible;
    internal SnowScene()
    {
        IsHitTestVisible=false;ClipToBounds=true;
        Visibility=Visibility.Collapsed;
        IsVisibleChanged+=(_,_)=>Refresh();
    }
    internal void Set(bool show,bool animate,double scale,bool occupied)
    {
        if(units.ScaleX!=scale)
        {
            units.ScaleX=units.ScaleY=scale;
            InvalidateVisual();
        }
        if(occupied!=busy || (active && !show) || (animated && !animate))
        {
            busy=occupied;
            double value=(double)GetValue(QuietProperty);
            SetValue(QuietProperty,busy?1d:0d);
            BeginAnimation(QuietProperty,show && Playing && animate ?
                new DoubleAnimation{From=value,Duration=TimeSpan.FromMilliseconds(135),FillBehavior=FillBehavior.Stop}:null);
        }
        if(show==active && animate==animated)return;
        active=show;animated=animate;
        Visibility=show?Visibility.Visible:Visibility.Collapsed;
        Refresh();
    }
    void Refresh()
    {
        elapsed=SnowTime;
        BeginAnimation(TimeProperty,null);
        SetValue(TimeProperty,elapsed);
        if(!Playing)return;
        var clock=new DoubleAnimation(elapsed,elapsed+86400,TimeSpan.FromDays(1)){IsCumulative=true,RepeatBehavior=RepeatBehavior.Forever};
        Timeline.SetDesiredFrameRate(clock,30);
        BeginAnimation(TimeProperty,clock);
    }
    internal static double Depth(double t)
    {
        // Settle gradually, then let the top layer thin without a visible reset.
        var cycle=t%56;
        var x=cycle<40 ? cycle/40 : (56-cycle)/16;
        return .32+.68*x*x*(3-2*x);
    }
    protected override void OnRender(DrawingContext dc)
    {
        double w=ActualWidth/units.ScaleX,h=ActualHeight/units.ScaleY;
        if(w<=0 || h<=0)return;
        double t=SnowTime,depth=Depth(t),quiet=(double)GetValue(QuietProperty);
        double spread=Math.Clamp((h-36)/84,0,1);
        // Keep the text band quiet while leaving the rim bright. In the full
        // panel the entire scene recedes behind controls and their labels.
        double Light(double x,double y)
        {
            double rim=Math.Clamp((9-Math.Min(y,h-y))/5,0,1);
            double idle=x<55?.09+.43*rim:1;
            double activity=.16+.72*rim;
            return (idle+(activity-idle)*quiet)*(1-spread);
        }
        dc.PushTransform(units);
        if(forecast is {} sky && sky.Sky!=Sky.Snow)
        {
            DrawWeather(dc,sky,w,h,t,quiet);
            dc.Pop();
            return;
        }
        void DrawCrystal(double x,double y,double size,double angle,double alpha)
        {
            int ink=(int)Math.Clamp(alpha*32,0,31);
            if(ink==0 || x< -4 || x>w+4 || y< -4 || y>h+4)return;
            var tr=Matrix.Identity;
            tr.Scale(size*(.88+.12*Math.Cos(angle*.08)),size);
            tr.Rotate(angle);
            tr.Translate(x,y);
            dc.PushTransform(new MatrixTransform(tr));
            dc.DrawGeometry(null,Branch[ink],Crystal);
            dc.Pop();
        }
        // The larger field has its own fixed fall period and density. Resizing
        // reveals it without stretching, repeating or restarting the flakes.
        if(spread>0)
        {
            for(int i=0;i<distant.Length;i++)
            {
                var f=distant[i];
                double y=(f.y+t*f.speed)%370-6;
                if(y>h+4)continue;
                double x=w/2+f.x+5*Math.Sin(t*.72+f.phase)+2*Math.Sin(y*.06);
                if(x< -4 || x>w+4)continue;
                double light=spread*(.24+.085*Math.Sin(t*1.1+f.phase));
                if(i%9==0)DrawCrystal(x,y,f.r+.16,f.phase*60+t*(i%2==0?16:-19),light);
                else dc.DrawEllipse(Ink[(int)(light*f.r*31)],null,new Point(x,y),f.r,f.r);
            }
        }
        // Extend the small field horizontally as the activity strip widens.
        int tiles=(int)Math.Ceiling((w/2+Math.Abs(sway.X)*1.2+6-60)/120);
        for(int col=-tiles;spread<1 && col<=tiles;col++)
        {
            double left=(w-120)/2+col*120;
            for(int i=0;i<flakes.Length;i++)
            {
                var f=flakes[i];
                double weight=.3+f.r*.88;
                double phase=f.phase+col*2.37;
                double x0=left+f.x+Math.Sin(phase+t*.85)*2.1+sway.X*weight;
                if(x0< -3 || x0>w+3)continue;
                double shade=(.62+.28*Math.Sin(t*1.67+phase))*f.r;
                double start=f.y+t*f.speed+col*13+sway.Y*weight+Math.Sin(phase)*sway.X*.13;
                double y=(start-37*Math.Floor(start/37))*(h+3)/37-2;
                double x=x0+1.6*Math.Sin(t*1.35+y*.09);
                int ink=(int)Math.Clamp(shade*Light(x,y)*31,0,31);
                if(ink>0)dc.DrawEllipse(Ink[ink],null,new Point(x,y),f.r,f.r);
            }
            // Six-armed crystals tumble at different depths.
            for(int i=0;i<4;i++)
            {
                double weight=i%2==0?.66:1.04,phase=i*2.7+col*1.67;
                double start=i*10.8+10+t*(i%2==0?7.2:8.1)+col*17
                    +weight*sway.Y+Math.Sin(phase+t*.85)*sway.X*.14;
                double y=(start-43*Math.Floor(start/43))*(h+9)/43-5;
                double x=left+68+(i*19)%47+3.1*Math.Sin(t*1.18+phase)
                    +1.4*Math.Sin(y*.17+phase)+sway.X*weight;
                double alpha=(i%2==1?.94:.65)*Light(x,y)*Math.Clamp((h-y)/4,0,1);
                DrawCrystal(x,y,i%2==1?1.08:.77,t*(i%2==0?19:-26)+i*31+sway.X*weight*3.1,alpha);
            }
        }
        // The slow bank tilts toward the side where the loose crystals collect.
        void Bank(Brush paint,Geometry shape,double amount,double height)
        {
            var tr=Matrix.Identity;
            tr.Scale(w/120,1);
            tr.RotateAt(-sway.X*amount*.26,w/2,32);
            tr.Translate(sway.X*amount*.46,h-34+(1-depth)*height+sway.Y*amount*.29);
            dc.PushTransform(new MatrixTransform(tr));
            dc.DrawGeometry(paint,null,shape);dc.Pop();
        }
        dc.PushOpacity((1-.49*quiet)*(1-.32*spread));
        Bank(Haze,Ridge,.48,5);
        Bank(Frost,Drift,1,4);
        dc.Pop();dc.Pop();
    }
}
