using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using static System.Windows.Visibility;

namespace DynamicIsland.UI;

public partial class TopWindow
{
    const int OpenMs=245,CloseMs=195;
    bool revealing,blockHover;
    long revealFrame;
    double originWidth,originHeight,revealWidth,revealHeight,revealTime,revealDuration;
    Rect gripArea=Rect.Empty;
    readonly System.Windows.Threading.DispatcherTimer hoverSeam=Every(40);
    readonly ScaleTransform panelZoom=new(),stripZoom=new();

    void InitHover()
    {
        hoverSeam.Tick+=(_,_)=>{
            if(Island.IsMouseOver){hoverSeam.Stop();return;}
            CheckHoverExit(CursorOnScreen());
        };
        Island.MouseEnter+=(_,e)=>{
            hoverSeam.Stop();
            pinBeat.Stop();
            if(App.Checking || e.LeftButton==MouseButtonState.Pressed)return;
            if(form==Form.Compact && (ExtraHost.IsMouseOver || SideExtra.IsMouseOver))return;
            if(SideCapsule.IsVisible && form==Form.Compact)
            {
                if(SideTelegram.IsMouseOver || SideWatch.IsMouseOver || lastMode=="note" && SideActivity.IsMouseOver)return;
                HoverAt(true,false);
                return;
            }
            if(TelegramChip.IsVisible && new Rect(TelegramChip.RenderSize).Contains(e.GetPosition(TelegramChip)))return;
            var p=e.GetPosition(Strip);
            bool inside=new Rect(Strip.RenderSize).Contains(p);
            double clockWidth=ClockArea.ActualWidth;
            HoverAt(!inside || p.X<clockWidth,inside && WatchChip.IsVisible &&
                p.X>=clockWidth && p.X<clockWidth+WatchChip.ActualWidth);
        };
        ClockArea.MouseEnter+=(_,e)=>{
            if(!App.Checking && e.LeftButton==MouseButtonState.Released && (lastMode=="note" || stopwatch.IsRunning))
                HoverAt(true,false);
        };
        SideClock.MouseEnter+=(_,e)=>{
            if(!App.Checking && e.LeftButton==MouseButtonState.Released)HoverAt(true,false);
        };
        Island.MouseLeave+=(_,_)=>{
            blockHover=false;
            wheelRemainder=0;
            SyncPinCycle();
            if(!App.Checking)CheckHoverExit(CursorOnScreen());
        };
        // A dial or button can keep capture while the pointer is outside the window.
        Island.AddHandler(Mouse.LostMouseCaptureEvent,new MouseEventHandler((_,_)=>{
            if(!App.Checking && !Island.IsMouseOver)CheckHoverExit(CursorOnScreen());
        }),true);
        Island.PreviewMouseLeftButtonDown+=(_,e)=>{
            // A press on the original grip must never hit a button growing under it.
            if(revealing && form==Form.Open && !pinned && gripArea.Contains(PointToScreen(e.GetPosition(this))))
                StartDrag(shownSide?SideStrip:Strip,e);
        };
    }

    static Point CursorOnScreen()
    {
        var cursor=System.Windows.Forms.Cursor.Position;
        return new Point(cursor.X,cursor.Y);
    }

    void CheckHoverExit(Point cursor)
    {
        // Round-off or an animation frame can momentarily move WPF's hit target.
        // Keep the original top-edge grip valid until the pointer really moves away.
        if(form==Form.Open && !pinned && (sideY==-1 || sideX!=0) && !gripArea.IsEmpty)
        {
            var seam=gripArea;
            seam.Inflate(2,2);
            if(seam.Contains(cursor))
            {
                if(!App.Checking)hoverSeam.Start();
                return;
            }
        }
        hoverSeam.Stop();
        LeaveIsland();
    }

    void HoverAt(bool clock,bool watch)
    {
        if(pull!=null || blockHover || closed || hidden || Miniature || origin.HasValue || form!=Form.Compact)return;
        if(watch || (!clock && lastMode=="note"))return;
        if(!revealing)
            gripArea=new Rect(Island.PointToScreen(new Point()),Island.PointToScreen(new Point(Island.ActualWidth,Island.ActualHeight)));
        Expand(false);
    }

    void LeaveIsland()
    {
        if(form==Form.Open && pull==null && !pinned && !moving && !origin.HasValue && !Island.IsMouseCaptureWithin)
            ClosePanel();
    }

    void RevealPanel(double width,double height)
    {
        bool open=form==Form.Open;
        originWidth=Island.Width;originHeight=Island.Height;
        Tween(Island,WidthProperty,originWidth,0,true);
        Tween(Island,HeightProperty,originHeight,0,true);
        revealWidth=width;revealHeight=height;
        double distance=shownSide
            ? Math.Clamp(Math.Abs(width-originWidth)/(374*Scale),0,1)
            : Math.Clamp(Math.Abs(height-originHeight)/(318*Scale),0,1);
        revealDuration=(open?OpenMs:CloseMs)*Math.Max(.38,Math.Sqrt(distance));
        revealTime=0;
        var compact=CompactLayer;
        foreach(var layer in new[]{PanelView,Capsule,SideCapsule,Peek,Notice})
        {
            layer.BeginAnimation(OpacityProperty,null);
            layer.Visibility=layer==PanelView || layer==compact?Visible:Collapsed;
            layer.IsHitTestVisible=open?layer==PanelView:layer==compact;
        }
        PanelView.RenderTransformOrigin=compact.RenderTransformOrigin=new Point(.5,.5);
        PanelView.RenderTransform=panelZoom;
        compact.RenderTransform=stripZoom;
        PanelView.CacheMode??=new BitmapCache();
        BlendPanel();
        if(Math.Abs(originHeight-height)<.1 && Math.Abs(originWidth-width)<.1)
        {
            CompleteReveal();
            return;
        }
        revealFrame=Stopwatch.GetTimestamp();
        if(!revealing)CompositionTarget.Rendering+=DrawReveal;
        revealing=true;
    }

    void DrawReveal(object? sender,EventArgs e)
    {
        if(!revealing)return;
        // A cold layout or a missed vsync should not consume half the transition.
        long now=Stopwatch.GetTimestamp();
        revealTime+=Math.Min(25,Stopwatch.GetElapsedTime(revealFrame,now).TotalMilliseconds);
        revealFrame=now;
        if(revealTime>=revealDuration || !Motion || hidden){CompleteReveal();return;}
        double u=revealTime/revealDuration;
        bool open=form==Form.Open;
        Island.Width=SpringSize(originWidth,revealWidth,open,u);
        Island.Height=SpringSize(originHeight,revealHeight,open,u);
        BlendPanel();
    }

    // A single, shallow rebound within the original time budget. Limit the
    // excursion by both travel and final size, especially for the 34 DIP strip.
    static double SpringSize(double from,double to,bool open,double u)
    {
        const double peak=.71;
        double delta=to-from;
        double overshoot=Math.CopySign(Math.Min(Math.Abs(delta)*.017,to*(open?.012:.026)),delta);
        if(u>=peak)
        {
            double back=(1-u)/(1-peak);
            return to+overshoot*back*back*(3-2*back);
        }
        double p=u/peak,r=1-p;
        return from+(delta+overshoot)*(1-r*r*r*(1+2.25*p));
    }

    void StopReveal()
    {
        CompositionTarget.Rendering-=DrawReveal;
        revealing=false;
        PanelView.CacheMode=null;
    }

    void CompleteReveal()
    {
        StopReveal();
        Island.Width=revealWidth;Island.Height=revealHeight;
        bool open=form==Form.Open;
        var compact=CompactLayer;
        PanelView.Opacity=open?1:0;
        compact.Opacity=open?0:1;
        (open?compact:PanelView).Visibility=Collapsed;
        PanelView.RenderTransform=compact.RenderTransform=Transform.Identity;
    }

    void BlendPanel()
    {
        // Deriving both layers from the current height keeps the crossfade reversible.
        double axis=shownSide?Island.Width/Scale:Island.Height/Scale;
        double minimum=shownSide?50:34;
        double t=Math.Clamp((axis-minimum)/(shownSide?374:318),0,1);
        static double Smooth(double u)
        {
            u=Math.Clamp(u,0,1);
            return u*u*(3-2*u);
        }
        panelZoom.ScaleX=panelZoom.ScaleY=Math.Clamp(shownSide?Island.Width/PanelView.Width:Island.Height/PanelView.Height,.01,1.012);
        stripZoom.ScaleX=stripZoom.ScaleY=Math.Min(1,axis/minimum)*(1-.28*t);
        PanelView.Opacity=Smooth((t-.15)/.56);
        CompactLayer.Opacity=1-Smooth(t/.41);
    }
}
