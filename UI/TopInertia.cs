using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace DynamicIsland.UI;

public partial class TopWindow
{
    // One spring follows the clock, a slower one carries the loose snow.
    // The target comes from screen travel per frame, independent of the mouse polling rate.
    struct Spring
    {
        public Vector Position,Velocity;
        public readonly bool Still=>Position.LengthSquared<.0004 && Velocity.LengthSquared<.16;
        public void Step(Vector target,double frequency,double damping,double dt)
        {
            Velocity+=((target-Position)*(frequency*frequency)-Velocity*(2*damping*frequency))*dt;
            Position+=Velocity*dt;
        }
    }

    readonly TranslateTransform clockShift=new();
    readonly RotateTransform clockTilt=new();
    Spring digits,flakes,impact;
    Vector travel,speed;
    long lastFrame;

    void PushContents(Vector delta)
    {
        if(!Motion)return;
        travel+=delta/Scale;
        if(lastFrame!=0)return;
        lastFrame=Stopwatch.GetTimestamp();
        CompositionTarget.Rendering+=FloatContents;
    }
    void CatchCapsule()
    {
        coast.BeginAnimation(TranslateTransform.XProperty,null);
        coast.BeginAnimation(TranslateTransform.YProperty,null);
        travel=speed=default;
    }
    void Land()
    {
        if(!Motion)return;
        // Include motion since the last frame, even when mouse-up arrived in
        // the same dispatch as the final move. Holding still lets speed decay.
        if(lastFrame!=0)
        {
            double dt=Math.Max(.001,Stopwatch.GetElapsedTime(lastFrame).TotalSeconds);
            var v=speed+(travel/dt-speed)*(1-Math.Exp(-dt/.032));
            if(v.Length>38)
            {
                var advance=v/v.Length*(28*Scale*Math.Tanh((v.Length-38)/720));
                double x=Left+Width/2+offset.X,y=Top+Height/2+offset.Y;
                Glide(TranslateTransform.XProperty,advance.X,x,areaLeft+64*Scale,areaRight-64*Scale);
                Glide(TranslateTransform.YProperty,advance.Y,y,areaTop+19*Scale,areaBottom-19*Scale);
            }
        }
        // A short compression on contact with a screen edge. Keep any existing
        // travel and velocity so letting go never snaps the capsule to a new scale.
        impact.Velocity=new Vector(sideX!=0?-4.5:1.55,sideY!=0?-4.8:1.65);
        PushContents(default);
    }
    void Glide(DependencyProperty axis,double distance,double center,double min,double max)
    {
        // Leave the saved anchor untouched. At a wall, suppress only the
        // outward component so a diagonal flick can still slide along it.
        distance=Math.Clamp(distance,Math.Min(0,min-center),Math.Max(0,max-center));
        if(Math.Abs(distance)<.35)return;
        var animation=new DoubleAnimationUsingKeyFrames
            {Duration=TimeSpan.FromMilliseconds(300),FillBehavior=FillBehavior.Stop};
        animation.KeyFrames.Add(new LinearDoubleKeyFrame(0,KeyTime.FromPercent(0)));
        animation.KeyFrames.Add(new SplineDoubleKeyFrame(distance,KeyTime.FromPercent(.29),new KeySpline(.23,.66,.51,1)));
        animation.KeyFrames.Add(new SplineDoubleKeyFrame(0,KeyTime.FromPercent(1),new KeySpline(.3,0,.22,1)));
        coast.BeginAnimation(axis,animation);
    }
    void FloatContents(object? sender,EventArgs e)
    {
        var now=Stopwatch.GetTimestamp();
        double dt=Stopwatch.GetElapsedTime(lastFrame,now).TotalSeconds;
        if(!Motion || closed){StopInertia();return;}
        if(dt<.001)return;
        lastFrame=now;
        dt=Math.Min(.1,dt);
        speed+=(travel/dt-speed)*(1-Math.Exp(-dt/.032));
        travel=default;
        Vector lag=new(-Math.Tanh(speed.X/535),-Math.Tanh(speed.Y/475));
        // Short substeps keep the same response across frame rates and after a missed frame.
        int count=(int)Math.Ceiling(dt*180);
        for(int i=0;i<count;i++)
        {
            digits.Step(new Vector(lag.X*7.7,lag.Y*3.4),39,.61,dt/count);
            impact.Step(default,31,.56,dt/count);
            flakes.Step(new Vector(lag.X*11,lag.Y*5.2),27,.48,dt/count);
        }
        if(speed.LengthSquared<1 && digits.Still && flakes.Still && impact.Still){StopInertia();return;}
        clockShift.X=digits.Position.X;
        clockShift.Y=digits.Position.Y;
        clockTilt.Angle=-digits.Position.X*.32;
        snow.Sway(flakes.Position);
        // Keep the outline pliable without changing layout or hit targets every frame.
        double x=Math.Abs(digits.Position.X)/8,y=Math.Abs(digits.Position.Y)/3.6;
        stretch.ScaleX=1+.043*x-.025*y+impact.Position.X;
        stretch.ScaleY=1+.055*y-.041*x+impact.Position.Y;
    }
    void StopInertia()
    {
        if(lastFrame!=0)CompositionTarget.Rendering-=FloatContents;
        lastFrame=0;
        digits=flakes=impact=default;
        speed=travel=default;
        clockShift.X=clockShift.Y=clockTilt.Angle=0;
        snow.Sway(default);
        stretch.ScaleX=stretch.ScaleY=1;
    }
}
