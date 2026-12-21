using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Automation;

namespace DynamicIsland.UI;

// A light-weight analog selector. The user can grab any point on the rim.
internal sealed class MinuteDial : FrameworkElement
{
    internal static readonly DependencyProperty SweepProperty=DependencyProperty.Register("Sweep",typeof(double),
        typeof(MinuteDial),new FrameworkPropertyMetadata(0d,FrameworkPropertyMetadataOptions.AffectsRender));
    readonly Pen track=new(new SolidColorBrush(Color.FromRgb(43,43,47)),5);
    readonly Pen fill,mark,sub;
    readonly SolidColorBrush accent;
    readonly Action<int> set;
    double pointer,travel;
    internal double Sweep=>(double)GetValue(SweepProperty);
    internal bool Editable {get;set;}=true;
    internal MinuteDial(SolidColorBrush tint,Action<int> choose)
    {
        Width=144;Height=144;accent=tint;set=choose;Cursor=Cursors.Hand;
        var shade=tint.Color;
        var low=shade.B>200 ? Color.FromRgb(133,155,185) : Color.FromRgb(242,117,26);
        fill=new(new LinearGradientBrush(low,shade,-55),5){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
        mark=new(new SolidColorBrush(Color.FromRgb(140,142,148)),1.4);
        sub=new(new SolidColorBrush(Color.FromRgb(76,76,80)),.8);
        AutomationProperties.SetName(this,"Минуты на циферблате");
        PreviewMouseWheel+=(_,e)=>{if(!Editable)return;e.Handled=true;set((int)Math.Round(Sweep*3600)+Math.Sign(e.Delta)*60);};
        MouseLeftButtonDown+=(_,e)=>{
            var p=e.GetPosition(this);
            if(!Editable || (p-new Point(72,72)).Length<42)return;
            pointer=Angle(p);
            if(pointer<.008)pointer=1;
            travel=pointer;
            CaptureMouse();set(Position(travel));e.Handled=true;
        };
        MouseMove+=(_,e)=>{
            if(!IsMouseCaptured || !Editable)return;
            double current=Angle(e.GetPosition(this)),delta=current-pointer;
            if(delta>.5)delta--;else if(delta<-.5)delta++;
            travel=Math.Clamp(travel+delta,0,1);pointer=current;
            set(Position(travel));
        };
        MouseLeftButtonUp+=(_,e)=>{if(IsMouseCaptured){ReleaseMouseCapture();e.Handled=true;}};
    }
    static double Angle(Point p)=>(Math.Atan2(p.X-72,72-p.Y)/Math.Tau+1)%1;
    internal static int Position(double turn)=>Math.Clamp((int)Math.Round(turn*60),1,60)*60;
    static Point At(double a,double r)=>new(72+r*Math.Sin(a),72-r*Math.Cos(a));
    protected override void OnRender(DrawingContext dc)
    {
        var center=new Point(72,72);
        double value=Math.Clamp(Sweep,0,1),angle=value*Math.Tau;
        dc.DrawEllipse(Brushes.Transparent,null,center,72,72);
        dc.DrawEllipse(null,track,center,64,64);
        if(value>=.99999)dc.DrawEllipse(null,fill,center,64,64);
        else if(value>0)
        {
            var path=new StreamGeometry();
            using(var g=path.Open())
            {
                g.BeginFigure(At(0,64),false,false);
                g.ArcTo(At(angle,64),new Size(64,64),0,value>.5,SweepDirection.Clockwise,true,false);
            }
            dc.DrawGeometry(null,fill,path);
        }
        for(int i=0;i<60;i++)
        {
            var a=i*Math.Tau/60;bool major=i%5==0;
            dc.DrawLine(major?mark:sub,At(a,major?50:54),At(a,57));
        }
        var end=At(angle,64);
        dc.DrawEllipse(Brushes.Black,null,end,6.6,6.6);
        dc.DrawEllipse(accent,null,end,5,5);
        dc.DrawEllipse(Brushes.Black,null,end,1.8,1.8);
    }
}

// The displayed position is continuous. Values are quantized only at the input boundary.
internal sealed class TimerDrum : FrameworkElement
{
    internal static readonly DependencyProperty PositionProperty=DependencyProperty.Register("Position",typeof(double),
        typeof(TimerDrum),new FrameworkPropertyMetadata(0d,FrameworkPropertyMetadataOptions.AffectsRender));
    readonly bool minutes;
    readonly FormattedText?[] digits=new FormattedText[61];
    readonly SolidColorBrush accent;
    readonly Action<int> step;
    readonly Action<int,bool> number;
    readonly Action start;
    readonly Typeface face=new(new FontFamily("Segoe UI Variable Display, Segoe UI"),FontStyles.Normal,FontWeights.SemiBold,FontStretches.Normal);
    readonly string unit;
    double anchor;
    int moved,wheel,firstDigit=-1,previous=-1;
    long pressedAt;
    bool editable=true;
    internal bool Editable
    {
        set
        {
            editable=value;Cursor=value?Cursors.SizeNS:Cursors.Arrow;
            Focusable=value;
            if(!value && IsMouseCaptured)ReleaseMouseCapture();
        }
    }
    internal double Position=>(double)GetValue(PositionProperty);
    internal TimerDrum(bool isMinutes,SolidColorBrush tint,Action<int> step,Action<int,bool> number,Action start)
    {
        this.step=step;this.number=number;this.start=start;minutes=isMinutes;
        accent=tint;unit=minutes?"мин":"с";
        Width=94;Height=142;ClipToBounds=true;Focusable=true;Cursor=Cursors.SizeNS;
        AutomationProperties.SetName(this,minutes?"Минуты":"Секунды");
        PreviewMouseWheel+=(_,e)=>{
            if(!editable)return;
            e.Handled=true;wheel+=e.Delta;
            int turns=wheel/120;wheel%=120;
            if(turns!=0)MoveBy(turns);
        };
        MouseLeftButtonDown+=(_,e)=>{
            if(!editable)return;
            Focus();anchor=e.GetPosition(this).Y;moved=0;CaptureMouse();e.Handled=true;
        };
        MouseMove+=(_,e)=>{
            if(!IsMouseCaptured || !editable)return;
            int next=(int)((anchor-e.GetPosition(this).Y)/10);
            if(next!=moved){int by=next-moved;moved=next;MoveBy(by);}
        };
        MouseLeftButtonUp+=(_,e)=>{
            if(!IsMouseCaptured)return;
            ReleaseMouseCapture();e.Handled=true;
            if(moved==0 && Math.Abs(e.GetPosition(this).Y-anchor)<5)
            {
                int row=(int)Math.Round((anchor-71)/36);
                if(row!=0)MoveBy(row);
            }
        };
        PreviewKeyDown+=(_,e)=>{
            if(!editable)return;
            e.Handled=true;
            int d=e.Key switch{
                >=Key.D0 and <=Key.D9=>e.Key-Key.D0,
                >=Key.NumPad0 and <=Key.NumPad9=>e.Key-Key.NumPad0,
                _=>-1};
            if(d>=0)Digit(d);
            else if(e.Key==Key.Up)MoveBy(1);
            else if(e.Key==Key.Down)MoveBy(-1);
            else if(e.Key==Key.Enter)start();
            else e.Handled=false;
        };
        IsKeyboardFocusedChanged+=(_,_)=>{firstDigit=-1;InvalidateVisual();};
    }
    internal void Digit(int d)
    {
        if(!editable)return;
        long now=Environment.TickCount64;
        bool pair=firstDigit>=0 && now-pressedAt<1400;
        number(Math.Clamp(pair?firstDigit*10+d:d,0,minutes?60:59),pair);
        firstDigit=pair?-1:d;pressedAt=now;
    }
    internal void MoveBy(int by)
    {
        if(!editable)return;
        firstDigit=-1;step(by);
    }
    internal void ShowValue(int n,bool animate)
    {
        if(previous==n)return;
        double from=Position;
        if(!minutes && previous>=0)from+=Math.Round((n-from)/60)*60;
        var diff=n-from;
        SetValue(PositionProperty,(double)n);
        if(previous<0 || !animate)BeginAnimation(PositionProperty,null);
        else
        {
            // Keep fast preset changes readable without spinning through dozens of rows.
            if(Math.Abs(diff)>5)from=n-Math.Sign(diff)*4.5;
            var move=new DoubleAnimation(from,n,TimeSpan.FromMilliseconds(IsMouseCaptured?110:Math.Abs(diff)>1?328:205))
            {EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop};
            BeginAnimation(PositionProperty,move);
        }
        previous=n;
        AutomationProperties.SetHelpText(this,$"{n} {unit}");
    }
    FormattedText Type(string s,double font,Brush color)=>new(s,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,
        face,font,color,VisualTreeHelper.GetDpi(this).PixelsPerDip);
    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Transparent,null,new Rect(RenderSize));
        var pos=Position;
        for(int k=(int)Math.Floor(pos)-2;k<=(int)Math.Ceiling(pos)+2;k++)
        {
            if(minutes && (k<0 || k>60))continue;
            double dist=k-pos,abs=Math.Abs(dist);
            if(abs>=2)continue;
            int n=(k%60+60)%60;
            double y=71+dist*(40-3*abs),scale=1-.29*Math.Min(abs,1.8);
            var label=digits[n]??=Type(n.ToString("00"),32,Brushes.White);
            dc.PushOpacity(Math.Pow(1-abs/2,1.42));
            dc.PushTransform(new ScaleTransform(scale,scale,34,y));
            dc.DrawText(label,new Point(34-label.Width/2,y-label.Height/2-1));
            dc.Pop();dc.Pop();
        }
        var hint=Type(unit,12,accent);
        dc.DrawText(hint,new Point(58,71-hint.Height/2+3));
        if(editable && IsKeyboardFocused)dc.DrawRoundedRectangle(accent,null,new Rect(18,89,32,1.5),1,1);
    }
}
