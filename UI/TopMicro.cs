using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using DynamicIsland.Core;

namespace DynamicIsland.UI;

// A single clock surface. Its layout, hit box and outer inertia transform stay
// fixed while the changing numerals roll inside their slots.
public sealed class MinuteClock : Control
{
    public static readonly DependencyProperty TextProperty=DependencyProperty.Register(
        nameof(Text),typeof(string),typeof(MinuteClock),
        new FrameworkPropertyMetadata("",FrameworkPropertyMetadataOptions.AffectsMeasure |
            FrameworkPropertyMetadataOptions.AffectsRender,(d,e)=>AutomationProperties.SetName(d,(string)e.NewValue)));
    public string Text {get=>(string)GetValue(TextProperty);set=>SetValue(TextProperty,value);}
    static readonly DependencyProperty TurnProperty=DependencyProperty.Register(
        "Turn",typeof(double),typeof(MinuteClock),new FrameworkPropertyMetadata(1d,FrameworkPropertyMetadataOptions.AffectsRender));
    static readonly DoubleAnimation TickAnimation=new(0,1,TimeSpan.FromMilliseconds(340)){FillBehavior=FillBehavior.Stop};
    readonly Dictionary<char,FormattedText> glyphs=new();
    string previous="";
    internal double Turn=>(double)GetValue(TurnProperty);

    public MinuteClock(){Focusable=false;IsTabStop=false;}

    internal void Roll(string from,bool animate,double? phase)
    {
        previous=from;
        if(!animate || !IsVisible || from.Length!=Text.Length)
        {
            BeginAnimation(TurnProperty,null);
            SetValue(TurnProperty,1d);
            return;
        }
        if(phase is double progress)
        {
            BeginAnimation(TurnProperty,null);
            SetValue(TurnProperty,Math.Clamp(progress,0,1));
            return;
        }
        SetValue(TurnProperty,1d);
        BeginAnimation(TurnProperty,TickAnimation);
    }

    protected override void OnDpiChanged(DpiScale oldDpi,DpiScale newDpi)
    {
        glyphs.Clear();
        base.OnDpiChanged(oldDpi,newDpi);
        InvalidateMeasure();InvalidateVisual();
    }
    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if(e.Property==ForegroundProperty || e.Property==FontFamilyProperty ||
           e.Property==FontSizeProperty || e.Property==FontWeightProperty)glyphs?.Clear();
    }

    FormattedText Glyph(char ch)
    {
        if(!glyphs.TryGetValue(ch,out var text))
            glyphs[ch]=text=new FormattedText(ch.ToString(),CultureInfo.InvariantCulture,FlowDirection.LeftToRight,
                new Typeface(FontFamily,FontStyle,FontWeight,FontStretch),FontSize,Foreground,VisualTreeHelper.GetDpi(this).PixelsPerDip);
        return text;
    }
    double Pitch(char ch)=>Glyph(char.IsDigit(ch)?'0':ch).WidthIncludingTrailingWhitespace;
    protected override Size MeasureOverride(Size constraint)
    {
        double width=0;
        foreach(char ch in Text)width+=Pitch(ch);
        return new(Math.Ceiling(width),Math.Ceiling(Glyph('0').Height));
    }

    protected override void OnRender(DrawingContext dc)
    {
        var size=RenderSize;
        dc.DrawRectangle(Brushes.Transparent,null,new Rect(size));
        double turn=Turn,x=0;
        for(int i=0;i<Text.Length;i++)
        {
            double pitch=Pitch(Text[i]);
            double center=x+pitch*.5;
            if(turn>=1 || previous.Length!=Text.Length || previous[i]==Text[i])
                Digit(dc,Text[i],center,0);
            else
            {
                // Carries ripple from right to left over a short fraction of the turn.
                double t=Math.Clamp((turn-(Text.Length-1-i)*.036)/.85,0,1);
                t=t*t*(3-2*t);
                dc.PushClip(new RectangleGeometry(new Rect(x,0,pitch,size.Height)));
                Digit(dc,previous[i],center,-t);
                Digit(dc,Text[i],center,1-t);
                dc.Pop();
            }
            x+=pitch;
        }
    }

    void Digit(DrawingContext dc,char ch,double center,double offset)
    {
        double distance=Math.Abs(offset);
        if(distance>=1)return;
        var glyph=Glyph(ch);
        double y=RenderSize.Height*.5+offset*FontSize*.96;
        if(distance>0)
        {
            dc.PushOpacity(1-distance*distance);
            dc.PushTransform(new ScaleTransform(1,1-.48*distance,0,y));
        }
        dc.DrawText(glyph,new Point(center-glyph.Width*.5,y-glyph.Height*.5));
        if(distance>0){dc.Pop();dc.Pop();}
    }
}

public partial class TopWindow
{
    void SetClock(string next)
    {
        if(Time.Text==next && BigTime.Text==next)return;
        RollClock(Time.Text,next);
    }

    // The local reel can address the same motion directly by normalized phase.
    void RollClock(string before,string after,double? phase=null)
    {
        Time.Text=BigTime.Text=after;
        bool play=Motion && !hidden && !closed && !moving && before!=after;
        Time.Roll(before,play,phase);
        BigTime.Roll(before,play,phase);
        SideClock.Roll(before,play,phase);
    }

    enum Gesture { Lift, Bell, Gear, Plane, Heart, Pin, Timer, Cloud }

    sealed class GlyphMotion(Gesture gesture):MatrixAnimationBase
    {
        protected override Freezable CreateInstanceCore()=>new GlyphMotion(gesture);
        protected override Matrix GetCurrentValueCore(Matrix defaultOriginValue,Matrix defaultDestinationValue,AnimationClock clock)
            =>Pose(gesture,clock.CurrentProgress??1);
    }

    static Matrix Pose(Gesture kind,double phase)
    {
        var m=Matrix.Identity;
        if(phase<=0 || phase>=1)return m;
        double lift=Math.Sin(phase*Math.PI),spring=Math.Sin(phase*Math.PI*2)*lift;
        switch(kind)
        {
            case Gesture.Bell:
                m.Rotate(27*Math.Sin(phase*Math.PI*5)*Math.Exp(-2.2*phase)*(1-phase));
                break;
            case Gesture.Gear:
                m.Rotate(35*lift*lift+7*spring);break;
            case Gesture.Plane:
                m.Rotate(-9*spring);m.Translate(3*spring,-2.6*spring);break;
            case Gesture.Pin:
                m.Rotate(-12*lift);m.Translate(0,-2.4*spring);break;
            case Gesture.Timer:
                m.Rotate(16*spring);m.Translate(0,-1.7*lift);break;
            case Gesture.Cloud:
                m.Translate(2.4*spring,-1.3*lift);break;
            case Gesture.Heart:
                double pulse=1+.22*lift*Math.Pow(Math.Sin(phase*Math.PI*2),2);
                m.Scale(pulse,pulse);break;
            default:
                m.Scale(1+.085*lift,1+.085*lift);m.Translate(0,-1.7*lift);break;
        }
        return m;
    }

    void InitMicro()
    {
        foreach(var row in new[]{Tabs,Commands,IdleActions,Transport})
            foreach(Button button in row.Children.OfType<Button>())button.MouseEnter+=EnterIcon;
        WeatherLink.MouseEnter+=EnterIcon;
        AllNotes.MouseEnter+=EnterIcon;
        AddHomeNote.MouseEnter+=EnterIcon;
    }

    void EnterIcon(object sender,MouseEventArgs e)
    {
        if(Mouse.LeftButton==MouseButtonState.Released && !revealing)HoverIcon((Button)sender);
    }

    // Only the glyph moves; the button, its hover background and its capture
    // rectangle stay where they were. No rendering subscription between visits.
    void HoverIcon(Button button,double? phase=null)
    {
        if(!Motion || moving || hidden || closed || pull!=null || !button.IsVisible)return;
        var target=button.Content is StackPanel row && row.Children.Count>0
            ?row.Children[0] as FrameworkElement:button.Template?.FindName("IconInk",button) as FrameworkElement;
        if(target==null)return;
        Gesture kind=button==idleBell?Gesture.Bell:button==icons[8]?Gesture.Gear:
            button==idleTelegram?Gesture.Plane:button==pinBtn?Gesture.Pin:
            button==icons[1]?Gesture.Timer:button==WeatherLink || button==icons[WeatherTab]?Gesture.Cloud:
            button==likeBtn || button.Content is "\uEB51"?Gesture.Heart:Gesture.Lift;
        target.RenderTransformOrigin=kind==Gesture.Bell?new(.5,.2):new(.5,.5);
        var transform=new MatrixTransform();
        target.RenderTransform=transform;
        if(phase is double t){transform.Matrix=Pose(kind,t);return;}
        int ms=kind switch{Gesture.Bell=>480,Gesture.Gear=>380,_=>320};
        transform.BeginAnimation(MatrixTransform.MatrixProperty,new GlyphMotion(kind){
            Duration=TimeSpan.FromMilliseconds(ms),FillBehavior=FillBehavior.Stop});
    }

    async Task MicroChecks(Action<bool,string> check)
    {
        S.Animate=true;
        ApplyCapture(CaptureStatus.Empty);OnMusic(new MediaInfo());
        Compact(true,true);UpdateLayout();
        RollClock("16:59","17:00",.5);UpdateLayout();
        check(Time.Turn==.5 && Time.Text=="17:00" && Time.RenderTransform is TransformGroup,
            "Compact clock rolls digit carries inside its inertia transform");
        RollClock("16:59","17:00",1);
        Expand(true);await WaitForReveal();UpdateLayout();
        var size=BigTime.RenderSize;
        RollClock("17:00","17:01",.5);UpdateLayout();
        check(BigTime.Turn==.5 && BigTime.RenderSize==size,"Home minute roll keeps a fixed hit box");
        RollClock("17:00","17:01",1);
        var bell=(FrameworkElement)idleBell.Template.FindName("IconInk",idleBell);
        var gear=(FrameworkElement)icons[8].Template.FindName("IconInk",icons[8]);
        HoverIcon(idleBell,.1);HoverIcon(icons[8],.5);
        check(!bell.RenderTransform.Value.IsIdentity && !gear.RenderTransform.Value.IsIdentity &&
            idleBell.RenderTransform.Value.IsIdentity,"Bell and gear move inside stationary buttons");
        HoverIcon(idleBell,1);HoverIcon(icons[8],1);
        S.Animate=false;
        SetClock("17:02");HoverIcon(idleBell,.1);
        check(BigTime.Turn==1 && BigTime.Text=="17:02" && bell.RenderTransform.Value.IsIdentity,
            "Reduced motion leaves time legible and buttons still");
        S.Animate=true;
    }
}
