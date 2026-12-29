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
    readonly SkyLandscape panorama=new();
    readonly FrostVeil frost=new();
    readonly record struct OptionsKey(int Mode,int Strength,bool Lightning,bool Sparks,bool Saving,
        bool Subpage,bool Badge,double Mix,bool Lens);
    OptionsKey options;
    int minute=-1;
    double burst=double.NegativeInfinity,revealStart=double.NegativeInfinity,revealFrom;
    bool opening;
    double? sampleTime;
    DateTime? sampleDate;
    internal void Options(int mode,int strength,bool lightning,bool sparks,bool saving,bool subpage,bool badge,double mix,bool lens=false)
    {
        var next=new OptionsKey(mode,strength,lightning,sparks,saving,subpage,badge,mix,lens);
        var now=DateTime.Now;
        int key=now.Hour*60+now.Minute;
        if(next==options && (animated || minute==key || SkyLandscape.Decode(mode).time!=0))return;
        minute=key;
        int hz=Rate;
        options=next;
        if(options.Saving)EndReveal();
        if(Playing && hz!=Rate)Refresh();
        InvalidateVisual();
    }
    internal int Rate=>options.Saving?12:24;
    internal void Sample(DateTime? date,double? t)
    {
        if(!App.Checking)return;
        sampleTime=t;sampleDate=date;InvalidateVisual();
    }
    // Sample the same clock as the scenery. A reversal starts at the *current*
    // displacement, so a quick hover in and out cannot teleport the sun or clouds.
    internal void Reveal(bool expand)
    {
        if(!Playing || options.Saving)return;
        double now=sampleTime??SnowTime;
        revealFrom=Impulse(now);
        revealStart=now;
        opening=expand;
        if(expand && options.Sparks)burst=now;
        InvalidateVisual();
    }
    void EndReveal()=>burst=revealStart=double.NegativeInfinity;
    double Impulse(double t)
    {
        double age=t-revealStart;
        double duration=opening?.51:.26;
        if(age<0 || age>=duration)return 0;
        double attack=opening?.135:.07;
        double peak=opening?1:-.72;
        static double Ease(double x)=>x*x*(3-2*x);
        if(age<attack)return revealFrom+(peak-revealFrom)*Ease(age/attack);
        return peak*Ease((duration-age)/(duration-attack));
    }
    void Dust(DrawingContext dc,double w,double h,double t)
    {
        double f=(t-burst)/.86;
        if(f<0 || f>=1 || !animated || !options.Sparks || options.Saving)return;
        double travel=1-Math.Pow(1-f,3);
        double light=Math.Min(1,8*f)*Math.Pow(1-f,1.42);
        if(!opening)light*=Math.Clamp(1-(t-revealStart)/.17,0,1);
        if(light<=0)return;
        for(int i=0;i<38;i++)
        {
            double a=2.39996*i;
            double radius=travel*(.75+.23*Math.Cos(i*4.22));
            double x=w*(.5+.51*radius*Math.Cos(a));
            double y=Math.Min(h,230)*(.34+.37*radius*Math.Sin(a))+f*f*19;
            var b=Ink[(int)(light*30*(.72+.28*Math.Sin(i+t*13)))];
            if(i%4==0)SkyLandscape.Star(dc,b,x,y,1+light*3.1);
            else dc.DrawEllipse(b,null,new(x,y),.9,.9);
        }
    }

    static readonly Pen RainPen=new(new SolidColorBrush(Color.FromArgb(116,163,220,255)),.81);
    static readonly Brush Glass=new RadialGradientBrush(Color.FromArgb(100,10,26,54),Color.FromArgb(100,135,210,255));
    static readonly Pen WetEdge=new(new SolidColorBrush(Color.FromArgb(118,179,229,255)),.5);
    void DrawRain(DrawingContext dc,double w,double h,double t,double quiet,double gust)
    {
        dc.PushOpacity((1-.36*quiet)*(h<60?1:.73));
        int count=(int)Math.Clamp(w*h/(options.Saving?405:186),10,options.Saving?54:148);
        for(int i=0;i<count;i++)
        {
            var d=distant[i];
            double y=((d.y/370)*(h+12)+t*(31+6*d.speed))%(h+12)-9+sway.Y*d.r;
            double x=(d.x+215)/430*(w+12)-6+sway.X*d.r-.24*(y-h/2)-gust*18*d.r;
            if(x< -6)x+=w+12;
            else if(x>w+6)x-=w+12;
            dc.DrawLine(RainPen,new(x,y),new(x-(1.6+2.35*gust)*d.r,y+(6.6+4*gust)*d.r));
        }
        // Highlights ride the slower layer of drops on the glass.
        if(!options.Saving)for(int i=0;i<(h<60?4:14);i++)
        {
            var d=distant[i];
            double u=(d.y/370+t*(.054+.012*d.speed))%1;
            double x=w*((i*.618+.64)%1)+1.2*Math.Sin(8*u+i)+sway.X*.7;
            double y=(h+9)*u-4+Math.Sin(6*u+i)*1.3+sway.Y*.62+gust*d.r*4;
            double r=.68+d.r*.93;
            dc.DrawEllipse(Glass,WetEdge,new(x,y),r,r*1.52);
            dc.DrawEllipse(Ink[25],null,new(x-.3*r,y-.66*r),.38,.67);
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
        if(!RainPen.IsFrozen){RainPen.Freeze();WetEdge.Freeze();Glass.Freeze();}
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
        if(!Playing){EndReveal();return;}
        var clock=new DoubleAnimation(elapsed,elapsed+86400,TimeSpan.FromDays(1)){IsCumulative=true,RepeatBehavior=RepeatBehavior.Forever};
        Timeline.SetDesiredFrameRate(clock,Rate);
        BeginAnimation(TimeProperty,clock);
    }
    internal static double Depth(double t)
    {
        // Settle gradually, then let the top layer thin without a visible reset.
        var cycle=t%56;
        var x=cycle<40 ? cycle/40 : (56-cycle)/16;
        return .32+.68*x*x*(3-2*x);
    }
    protected override void OnRender(DrawingContext dc)=>PaintScene(dc);
    internal void PaintScene(DrawingContext dc)
    {
        double w=ActualWidth/units.ScaleX,h=ActualHeight/units.ScaleY;
        if(w<=0 || h<=0)return;
        double t=sampleTime??SnowTime,depth=Depth(t),quiet=(double)GetValue(QuietProperty);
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
        var scene=SkyLandscape.Select(options.Mode,sampleDate??DateTime.Now,forecast);
        double level=options.Mix*(options.Strength switch {0=>.55,2=>1,_=>.84});
        double pulse=Impulse(t);
        panorama.Draw(dc,scene,w,h,t,quiet,!options.Saving,animated && options.Lightning,
            options.Badge,options.Subpage,level,sway,pulse,options.Lens);
        void Finish()
        {
            if(scene.Ice)frost.Draw(dc,w,h,t,options.Saving?.42:.82+.18*pulse);
            Dust(dc,w,h,t);
        }
        if(scene.Sky!=Sky.Snow)
        {
            if(scene.Sky is Sky.Rain or Sky.Thunder)DrawRain(dc,w,h,t,quiet,scene.Sky==Sky.Thunder?1.5*pulse:pulse);
            Finish();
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
            for(int i=0;i<(options.Saving?54:distant.Length);i++)
            {
                var f=distant[i];
                double wind=pulse*f.r;
                double y=(f.y+t*f.speed)%370-6-wind*(16+10*Math.Sin(f.phase));
                if(y>h+4)continue;
                double x=w/2+f.x*(1+.19*wind)+5*Math.Sin(t*.72+f.phase)+2*Math.Sin(y*.06);
                if(x< -4 || x>w+4)continue;
                double light=spread*(.24+.16*Math.Abs(wind)+.085*Math.Sin(t*1.1+f.phase));
                if(i%15==0)DrawCrystal(x,y,f.r+.16+.45*wind,f.phase*60+(t+wind*3)*(i%2==0?16:-19),light);
                else dc.DrawEllipse(Ink[(int)(light*f.r*31)],null,new Point(x,y),f.r,f.r);
            }
        }
        // Extend the small field horizontally as the activity strip widens.
        int tiles=(int)Math.Ceiling((w/2+Math.Abs(sway.X)*1.2+6-60)/120);
        for(int col=-tiles;spread<1 && col<=tiles;col++)
        {
            double left=(w-120)/2+col*120;
            for(int i=0;i<(options.Saving?16:flakes.Length);i++)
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
            tr.Translate(sway.X*amount*.46,h-34+(1-depth)*height+sway.Y*amount*.29-pulse*amount*3.5);
            dc.PushTransform(new MatrixTransform(tr));
            dc.DrawGeometry(paint,null,shape);dc.Pop();
        }
        dc.PushOpacity((1-.49*quiet)*(1-.32*spread));
        Bank(Haze,Ridge,.48,5);
        Bank(Frost,Drift,1,4);
        dc.Pop();
        Finish();dc.Pop();
    }
}
