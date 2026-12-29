using DynamicIsland.Core;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace DynamicIsland.UI;

public partial class TopWindow
{
    readonly TranslateTransform timerLift=new();
    readonly TranslateTransform inlineLift=new();
    bool CanPulse=>Motion && !hidden && !closed && !Miniature && !revealing &&
        !origin.HasValue && pull==null;

    void ChargeEdge(Readout next)
    {
        // An unknown battery, startup on AC and repeated polls aren't plug events.
        if(primed && S.ShowChanges && !Quiet && status.Battery>=0 && next.Battery>=0 &&
            !status.Power && next.Power)ChargePulse();
    }

    void ChargePulse()
    {
        if(CanPulse)rim.Spark(true,S.Tint);
    }

    void SampleCharge(double phase)
    {
        if(App.Checking)rim.SampleSpark(phase,S.Tint);
    }

    void StopTimerLift()
    {
        static void Reset(TranslateTransform tr)
        {
            if(tr.HasAnimatedProperties)
            {
                tr.BeginAnimation(TranslateTransform.XProperty,null);
                tr.BeginAnimation(TranslateTransform.YProperty,null);
            }
            if(App.Checking)tr.X=tr.Y=0;
        }
        Reset(timerLift);
        Reset(inlineLift);
        if(!Motion && rim.Charge<1)rim.Spark(false,S.Tint);
    }

    // Both hops stay on the inside of a dock, even at a corner. Only the
    // visual moves, so the input anchor, placement and HWND stay untouched.
    static Vector LiftDirection(int x,int y,bool nearTop)
    {
        if(x==0 && y==0)return new(0,nearTop?1:-1);
        var direction=new Vector(-x,-y);
        direction.Normalize();
        return direction;
    }

    void TimerPop()=>PlayTimerLift(null);

    void SampleTimer(double phase)
    {
        if(App.Checking)PlayTimerLift(Math.Clamp(phase,0,1));
    }

    void PlayTimerLift(double? sample)
    {
        if(!sample.HasValue && !CanPulse)return;
        StopTimerLift();
        if(sample is 0 or 1)return;
        bool inline=form==Form.Open;
        if(inline && Inline.Visibility!=Visibility.Visible)return;
        if(inline)Inline.RenderTransform=inlineLift;
        var target=inline?inlineLift:timerLift;
        var direction=inline?new Vector(0,1):LiftDirection(sideX,sideY,dockTop-areaTop<46*Scale);
        var travel=direction*(inline?3.5:5.7*Scale);
        void Lift(DependencyProperty property,double amount)
        {
            if(amount==0)return;
            var spring=new DoubleAnimationUsingKeyFrames{FillBehavior=FillBehavior.Stop};
            void At(int ms,double fraction,KeySpline curve)=>spring.KeyFrames.Add(
                new SplineDoubleKeyFrame(fraction*amount,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms)),curve));
            At(115,1,new(.16,.76,.32,1));
            At(254,0,new(.49,0,.65,.65));
            At(336,.23,new(.16,.76,.32,1));
            At(490,0,new(.37,0,.53,1));
            if(sample is not double phase)
            {
                target.BeginAnimation(property,spring);
                return;
            }
            // Offline capture samples the actual keyframes without a running clock.
            double ms=phase*spring.KeyFrames[^1].KeyTime.TimeSpan.TotalMilliseconds;
            double start=0,previous=0;
            foreach(DoubleKeyFrame key in spring.KeyFrames)
            {
                double end=key.KeyTime.TimeSpan.TotalMilliseconds;
                if(ms<=end)
                {
                    target.SetValue(property,key.InterpolateValue(previous,(ms-start)/(end-start)));
                    return;
                }
                previous=key.Value;
                start=end;
            }
        }
        Lift(TranslateTransform.XProperty,travel.X);
        Lift(TranslateTransform.YProperty,travel.Y);
    }

    async Task PulseChecks(Action<bool,string> check)
    {
        var old=(status,primed,S.ShowChanges,S.Animate,S.QuietUntil);
        try
        {
            S.ShowChanges=S.Animate=true;
            S.QuietUntil=default;
            rim.Spark(false,S.Tint);
            var battery=status with{Power=false,Battery=72};
            var connected=battery with{Power=true};
            primed=false;status=battery;
            ChargeEdge(connected);
            primed=true;status=connected;
            ChargeEdge(connected);
            ChargeEdge(battery);
            check(rim.Charge==1,"Startup, repeats and disconnects do not trigger the charge pulse");
            status=battery;
            double left=Left,top=Top;
            ChargeEdge(connected);
            TimerPop();
            await Task.Delay(130);
            double elapsed=rim.Charge;
            check(elapsed is >0 and <1,"Connecting AC animates the live outline");
            status=connected;ChargeEdge(connected);
            check(rim.Charge>=elapsed,"A second poll keeps the charge pulse in flight");
            check((timerLift.X!=0 || timerLift.Y!=0) && Left==left && Top==top,
                "Timer lifts the island without moving its window");
            var corner=LiftDirection(1,-1,false);
            check(corner.X<0 && corner.X==-corner.Y && LiftDirection(-1,0,false).X==1 &&
                LiftDirection(0,1,false).Y==-1,"The timer bounces inward at edges and corners");
            SampleCharge(.5);SampleTimer(115d/490);
            check(rim.Charge==.5 && Math.Abs(new Vector(timerLift.X,timerLift.Y).Length-5.7*Scale)<.01,
                "Capture samples the charge pass and first timer peak at known times");
            SampleCharge(1);SampleTimer(1);
            check(rim.Charge==1 && timerLift.X==0 && timerLift.Y==0,"Capture restores the resting pose");
            TimerPop();ChargePulse();
            S.Animate=false;
            StopTimerLift();TimerPop();ChargePulse();
            check(timerLift.X==0 && timerLift.Y==0 && rim.Charge==1,"Reduced motion cancels timer and charge effects");
        }
        finally
        {
            StopTimerLift();
            rim.Spark(false,S.Tint);
            (status,primed,S.ShowChanges,S.Animate,S.QuietUntil)=old;
        }
    }
}
