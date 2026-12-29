using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Forms=System.Windows.Forms;
using static System.Windows.Visibility;

namespace DynamicIsland.UI;

public partial class TopWindow
{
    // The Design switch controls motion on every desktop, including remote
    // sessions and Windows profiles with system animation effects disabled.
    static bool Motion => S.Animate;

    // One target per property. A new measurement must not restart an unfinished transition.
    static void Tween(Animatable el,DependencyProperty key,double to,int duration,bool snap=false,bool spring=false)
        => Animate(el,key,to,duration,snap,spring,el.BeginAnimation,el.GetAnimationBaseValue);
    static void Tween(FrameworkElement el,DependencyProperty key,double to,int duration,bool snap=false,bool spring=false)
        => Animate(el,key,to,duration,snap,spring,el.BeginAnimation,el.GetAnimationBaseValue);
    static void Animate(DependencyObject target,DependencyProperty property,double to,int duration,bool snap,bool spring,
        Action<DependencyProperty,AnimationTimeline?> begin,Func<DependencyProperty,object> basis)
    {
        if(!snap && Math.Abs((double)basis(property)-to)<.001)return;
        var old=(double)target.GetValue(property);
        target.SetValue(property,to);
        if(snap || !Motion || !double.IsFinite(old) || Math.Abs(old-to)<.01)
        {
            begin(property,null);
            return;
        }
        var span=TimeSpan.FromMilliseconds(duration);
        var anim=new DoubleAnimationUsingKeyFrames{Duration=span,FillBehavior=FillBehavior.Stop};
        anim.KeyFrames.Add(new LinearDoubleKeyFrame(old,KeyTime.FromPercent(0)));
        if(spring)
        {
            anim.KeyFrames.Add(new SplineDoubleKeyFrame(to+(to-old)*.018,KeyTime.FromPercent(.73),new KeySpline(.21,.02,.22,1)));
            anim.KeyFrames.Add(new SplineDoubleKeyFrame(to,KeyTime.FromPercent(1),new KeySpline(.21,0,.4,1)));
        }
        else anim.KeyFrames.Add(new SplineDoubleKeyFrame(to,KeyTime.FromPercent(1),new KeySpline(.2,.06,.18,1)));
        begin(property,anim);
    }
    void Shape(Form next,double w,double h,bool snap=false)
    {
        var previous=form;
        bool newLayout=next==Form.Compact && shownSide!=SideDocked;
        bool change=next!=previous || newLayout || (moving && revealing);
        if(change || moving || !Motion)StopTimerLift();
        if(next==Form.Compact)shownSide=SideDocked;
        form=next;
        if(change)
        {
            UpdateContour();
            if(previous==Form.Open)StopMixer();
            WatchOutsideClicks(next==Form.Open);
            if(next==Form.Open)PlayOpeningSound();
        }
        SyncPinCycle();
        DisplaySnow();
        if(change && !snap && !moving && Motion && (next==Form.Open || previous==Form.Open))
            snow.Reveal(next==Form.Open);
        var view=next==Form.Open?PanelView:next==Form.Toast?Notice:next==Form.Peek?Peek:CompactLayer;
        if(newLayout && revealing)StopReveal();
        if(next!=Form.Compact) {view.Width=w*Scale;view.Height=h*Scale;}
        if(revealing && (!Motion || hidden))snap=true;
        if(revealing && !change && !snap)
        {
            // A timer or a new microphone sample may resize the returning capsule.
            if(revealWidth!=w*Scale || revealHeight!=h*Scale)RevealPanel(w*Scale,h*Scale);
            return;
        }
        if(revealing)StopReveal();
        if(change && !moving && !snap && Motion &&
            (previous,next) is (Form.Compact,Form.Open) or (Form.Open,Form.Compact))
        {
            RevealPanel(w*Scale,h*Scale);
            return;
        }
        if(change || snap)SetBackdrop(next==Form.Compact?0:1,moving && !snap);
        int ms=moving?FoldMs:next==Form.Open?OpenMs:next==Form.Toast?300:next==Form.Peek?222:change?CloseMs:262;
        Tween(Island,WidthProperty,w*Scale,ms,snap,!moving);
        Tween(Island,HeightProperty,h*Scale,ms,snap,next!=Form.Compact);
        if(!change && !snap)return;
        foreach(var layer in new[]{PanelView,Notice,Peek,Capsule,SideCapsule})
        {
            bool selected=layer==view;
            layer.IsHitTestVisible=selected;
            if(!selected)
            {
                if(layer.Visibility!=Visible)continue;
                if(snap || !Motion) {layer.Visibility=Collapsed; continue;}
                if(moving && layer==PanelView)
                {
                    // Match the shrinking height so whole rows fade away together.
                    double scale=layer.RenderTransform.Value.M11;
                    var fold=new ScaleTransform(scale,scale);
                    layer.RenderTransformOrigin=new Point(.5,.5);
                    layer.RenderTransform=fold;
                    Tween(fold,ScaleTransform.ScaleXProperty,34d/352,FoldMs);
                    Tween(fold,ScaleTransform.ScaleYProperty,34d/352,FoldMs);
                }
                var fade=new DoubleAnimation(layer.Opacity,0,TimeSpan.FromMilliseconds(moving?78:95));
                fade.Completed+=(_,_)=>{if(!layer.IsHitTestVisible)layer.Visibility=Collapsed;};
                layer.BeginAnimation(OpacityProperty,fade);
                continue;
            }
            double opacity=layer.Visibility==Visible?layer.Opacity:0;
            layer.Visibility=Visible;
            layer.RenderTransformOrigin=new Point(.5,.5);
            if(!Motion || snap)
            {
                layer.BeginAnimation(OpacityProperty,null);layer.Opacity=1;
                layer.RenderTransform=Transform.Identity;
                continue;
            }
            // A quick drop can reverse an unfinished fold. Keep the current
            // opacity, and let the incoming clock lead the outgoing fade.
            bool handoff=next==Form.Compact && (moving || newLayout);
            var fadeIn=new DoubleAnimation(opacity,1,TimeSpan.FromMilliseconds(handoff?96:next==Form.Peek?124:150)){
                FillBehavior=FillBehavior.Stop,EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut}};
            layer.Opacity=1;
            double start=moving?(opacity>.01?layer.RenderTransform.Value.M11:1.08):.86;
            var zoom=new ScaleTransform(start,start);
            layer.RenderTransform=zoom;
            Tween(zoom,ScaleTransform.ScaleXProperty,1,ms,false,!moving);
            Tween(zoom,ScaleTransform.ScaleYProperty,1,ms,false,!moving);
            layer.BeginAnimation(OpacityProperty,fadeIn);
        }
    }

    readonly ScaleTransform stretch=new();
    readonly TranslateTransform offset=new(),foldShift=new(),coast=new();
    System.Drawing.Rectangle workArea;
    double dockLeft,dockTop;
    int sideX,sideY;
    bool shownSide;
    bool SideDocked=>S.VerticalDock && sideX!=0 && !moving;
    Viewbox CompactLayer=>shownSide?SideCapsule:Capsule;
    double compactWidth=120,compactHeight=34;
    const int FoldMs=185;
    readonly System.Windows.Threading.DispatcherTimer landing=Every(300);
    bool Miniature=>moving || landing.IsEnabled;
    bool fromStrip,fromNote,fromWatch,fromTelegram;
    void InitMotion()
    {
        Island.RenderTransform=new TransformGroup{Children={stretch,offset,foldShift,coast,nudge,timerLift}};
        Island.RenderTransformOrigin=new Point(.5,.5);
        Time.RenderTransformOrigin=new Point(.5,.5);
        Time.RenderTransform=new TransformGroup{Children={clockTilt,clockShift}};
        StatusArea.RenderTransform=statusShift;
        landing.Tick+=(_,_)=>RestoreAfterDrop();
        Strip.MouseLeftButtonDown+=StartDrag;
        SideStrip.MouseLeftButtonDown+=StartDrag;
        InitBackgroundDrag();
        Island.PreviewMouseMove+=DragPill;
        Island.PreviewMouseLeftButtonUp+=ReleasePill;
        Island.LostMouseCapture+=(_,_)=>{if(origin.HasValue && Mouse.Captured!=Island)EndDrag();};
        Crop.SizeChanged+=(_,_)=>RoundEdges();
    }
    static (double x,double y) Magnet(double x,double y,double width,double height)
    {
        x=Math.Clamp(x,0,1);y=Math.Clamp(y,0,1);
        if(!S.Magnetic)return(x,y);
        if(x*width<108)x=0;else if((1-x)*width<108)x=1;else if(Math.Abs(x-.5)*width<64)x=.5;
        if(y*height<67)y=0;else if((1-y)*height<67)y=1;
        return(x,y);
    }
    void OnDisplays(object? sender,EventArgs e)=>Dispatcher.BeginInvoke(()=>Place());
    void Place(bool glide=false)
    {
        if(moving)return;
        var all=Forms.Screen.AllScreens.OrderByDescending(s=>s.Primary).ToArray();
        S.Monitor=Math.Clamp(S.Monitor,0,all.Length-1);
        PlaceIn(all[S.Monitor].WorkingArea,glide);
    }
    void PlaceIn(System.Drawing.Rectangle work,bool glide)
    {
        workArea=work;
        var dpi=VisualTreeHelper.GetDpi(this);
        double sx=dpi.DpiScaleX, sy=dpi.DpiScaleY;
        if(!IsLoaded && S.Monitor==0) { sx=work.Width/SystemParameters.WorkArea.Width; sy=sx; }
        double x=S.AnchorX<0?S.Position*.5:Math.Clamp(S.AnchorX,0,1);
        double y=S.AnchorY<0?(S.Bottom?1:0):Math.Clamp(S.AnchorY,0,1);
        var width=work.Width/sx;var height=work.Height/sy;
        bool free=S.AnchorX>=0;
        sideX=free && S.Magnetic?(x==0?-1:x==1?1:0):0;
        // The default top placement and magnetic top stops share the same screen edge.
        sideY=y==0 && (!free || S.Magnetic)?-1:free && S.Magnetic && y==1?1:0;
        double gapX=sideX==0?8:0,gapY=sideY==0?5:0;
        if(existing && S.Monitor==0 && Math.Abs(x-.5)*width<222 && y*height<58)
        { gapY=50; sideY=0; }
        var ax=Math.Clamp(x*width,gapX,width-gapX);
        var ay=Math.Clamp(y*height,gapY,height-gapY);
        dockLeft=work.Left/sx+ax;dockTop=work.Top/sy+ay;
        if(!IsLoaded){Left=dockLeft-Width/2;Top=Math.Min(dockTop,work.Bottom/sy-Height);return;}
        Island.HorizontalAlignment=HorizontalAlignment.Center;Island.VerticalAlignment=VerticalAlignment.Center;
        Island.Margin=new Thickness(0);
        areaLeft=work.Left/sx+gapX;areaRight=work.Right/sx-gapX;
        areaTop=work.Top/sy+gapY;areaBottom=work.Bottom/sy-gapY;
        // Moving the HWND here would expose its old surface for a compositor frame.
        // The drag already reserved room for docking. Only move pixels inside it.
        if(!glide)
        {
            Left=Math.Clamp(dockLeft-Width/2,work.Left/sx,Math.Max(work.Left/sx,work.Right/sx-Width));
            Top=Math.Clamp(dockTop-Height/2,work.Top/sy,Math.Max(work.Top/sy,work.Bottom/sy-Height));
        }
        // Begin restoring the live strip on mouse-up, in the same frame
        // as the glide. The landing timer only holds off hover and alerts.
        if(glide && landing.IsEnabled)Compact();
        RoundEdges(glide);
    }
    double areaLeft,areaTop,areaRight,areaBottom;
    void SetLocation(bool glide=false)
    {
        if(moving || !IsLoaded || areaRight<=areaLeft)return;
        // A fast release can precede the last layout pass of the fold. Dock to the
        // final size and let the glide finish without retargeting on every resize.
        if(landing.IsEnabled && !glide)return;
        double w=landing.IsEnabled?compactWidth*Scale/2:Island.ActualWidth/2;
        double h=landing.IsEnabled?compactHeight*Scale/2:Island.ActualHeight/2;
        double left=Math.Clamp(dockLeft,areaLeft+w,Math.Max(areaLeft+w,areaRight-w))-Width/2;
        double top=Math.Clamp(dockTop,areaTop+h,Math.Max(areaTop+h,areaBottom-h))-Height/2;
        // A release can arrive in the first folding frame, while the visible
        // centre still trails an off-centre grip. Reserve only the missing
        // edge of the final strip and compensate its on-screen position.
        if(glide && landing.IsEnabled)
        {
            double oldX=Left,oldY=Top;
            double fitX=Math.Clamp(oldX,left-Width/2+w,left+Width/2-w);
            double fitY=Math.Clamp(oldY,top-Height/2+h,top+Height/2-h);
            if(fitX!=oldX || fitY!=oldY)
            {
                MoveStage(fitX,fitY,VisualTreeHelper.GetDpi(this));
                offset.X+=oldX-Left;
                offset.Y+=oldY-Top;
            }
        }
        // A very short pull from an off-centre grip may leave little room to
        // open the panel later. Follow a growing edge only when it reaches the frame.
        if(!glide && form!=Form.Compact)
        {
            Left=Math.Clamp(Left,left-Width/2+w,left+Width/2-w);
            Top=Math.Clamp(Top,top-Height/2+h,top+Height/2-h);
        }
        Tween(offset,TranslateTransform.XProperty,left-Left,265,!glide);
        Tween(offset,TranslateTransform.YProperty,top-Top,265,!glide);
    }
    void RoundEdges(bool glide=false)
    {
        var w=Crop.ActualWidth;var h=Crop.ActualHeight;
        if(w<=0 || h<=0)return;
        SetLocation(glide);
        double r=Math.Min(29*Scale,h/2);
        // Flush edges flatten only where the capsule touches a screen edge.
        double R(int x,int y)
        {
            if(moving)return r;
            if(y==-1 && sideY==-1)return 0;
            if(sideX==x || sideY==y)return sideX==x && sideY==y?0:Math.Min(8,r);
            return r;
        }
        var tl=R(-1,-1);var tr=R(1,-1);var br=R(1,1);var bl=R(-1,1);
        Island.CornerRadius=new CornerRadius(tl,tr,br,bl);
        if(tl==tr && tr==br && br==bl){SetContour(new RectangleGeometry(new Rect(0,0,w,h),tl,tl));return;}
        var clip=new StreamGeometry();
        using(var path=clip.Open())
        {
            void Curve(double rad,Point start,Point end)
            {
                path.LineTo(start,true,false);
                if(rad>0)path.ArcTo(end,new Size(rad,rad),0,false,SweepDirection.Clockwise,true,false);
            }
            path.BeginFigure(new Point(tl,0),true,true);
            Curve(tr,new Point(w-tr,0),new Point(w,tr));
            Curve(br,new Point(w,h-br),new Point(w-br,h));
            Curve(bl,new Point(bl,h),new Point(0,h-bl));
            Curve(tl,new Point(0,tl),new Point(tl,0));
        }
        clip.Freeze();SetContour(clip);
    }
    void StartDrag(object sender,MouseButtonEventArgs e)
    {
        fromStrip=sender==Strip || sender==SideStrip;
        fromNote=fromStrip && lastMode=="note" && (Activity.IsMouseOver || SideActivity.IsMouseOver);
        fromTelegram=fromStrip && (TelegramChip.IsMouseOver || SideTelegram.IsMouseOver);
        fromExtra=fromStrip && (ExtraHost.IsMouseOver || SideExtra.IsMouseOver)?extraPage:-1;
        fromWatch=fromStrip && (WatchChip.IsMouseOver || SideWatch.IsMouseOver);
        origin=CursorOnScreen();
        pressedAt=System.Diagnostics.Stopwatch.GetTimestamp();
        if(!Island.CaptureMouse()){origin=null;return;}
        e.Handled=true;
    }
    long pressedAt;
    bool dragFrame;
    nint dragHandle;
    void DragPill(object sender,MouseEventArgs e)
    {
        if(!origin.HasValue || e.LeftButton!=MouseButtonState.Pressed || dragFrame)return;
        if(!moving || !Motion)
        {
            // Start the fold before the first render, so its WPF clocks are
            // already active when the frame handler samples their transforms.
            MoveToPointer(CursorOnScreen());
            if(!moving || !Motion)return;
        }
        // A high polling rate mouse can deliver many moves between two frames.
        // Sample the desktop cursor once, independently of our own moving HWND.
        dragFrame=true;
        CompositionTarget.Rendering+=DrawDrag;
    }
    void DrawDrag(object? sender,EventArgs e)
    {
        CancelDragFrame();
        if(!origin.HasValue || closed || Mouse.Captured!=Island)return;
        var cursor=CursorOnScreen();
        if(moving && cursor==origin.Value)FollowPointer(cursor,default,VisualTreeHelper.GetDpi(this));
        else MoveToPointer(cursor);
        if(moving && (Math.Abs(foldShift.X)>.1 || Math.Abs(foldShift.Y)>.1))
        {
            dragFrame=true;
            CompositionTarget.Rendering+=DrawDrag;
        }
    }
    void CancelDragFrame()
    {
        if(!dragFrame)return;
        dragFrame=false;
        CompositionTarget.Rendering-=DrawDrag;
    }
    // Move the transparent stage during the gesture only. In particular a pill
    // dragged down from the top leaves its former top-aligned local origin.
    static double TrackAxis(double previous,double travel,double start,double end,double span,
        double pointer,double anchor,double openRadius,double reserve)
    {
        double center=Math.Clamp(anchor,start+openRadius,Math.Max(start+openRadius,end-openRadius));
        double preferred=Math.Clamp(previous,center+openRadius-span,center-openRadius);
        double next=Math.Clamp(preferred,previous+Math.Min(0,travel),previous+Math.Max(0,travel));
        // Reserve room for both the final magnetic position and a short throw.
        next=Math.Clamp(next,pointer+reserve-span,pointer-reserve);
        return Math.Clamp(next,start,Math.Max(start,end-span));
    }
    Point ClampPointer(Point p,DpiScale dpi)
    {
        double left=workArea.Left/dpi.DpiScaleX+60*Scale,top=workArea.Top/dpi.DpiScaleY+17*Scale;
        return new Point(
            Math.Clamp(p.X/dpi.DpiScaleX,left,Math.Max(left,workArea.Right/dpi.DpiScaleX-60*Scale)),
            Math.Clamp(p.Y/dpi.DpiScaleY,top,Math.Max(top,workArea.Bottom/dpi.DpiScaleY-17*Scale)));
    }
    void FollowPointer(Point cursor,Vector delta,DpiScale dpi)
    {
        if(!App.Checking && !workArea.Contains((int)cursor.X,(int)cursor.Y))
            workArea=Forms.Screen.FromPoint(new System.Drawing.Point((int)cursor.X,(int)cursor.Y)).WorkingArea;
        double sx=dpi.DpiScaleX,sy=dpi.DpiScaleY;
        double l=workArea.Left/sx,t=workArea.Top/sy,r=workArea.Right/sx,b=workArea.Bottom/sy;
        var (ax,ay)=Magnet((cursor.X/sx-l)/(r-l),(cursor.Y/sy-t)/(b-t),r-l,b-t);
        var aim=ClampPointer(cursor,dpi);
        double x=aim.X,y=aim.Y;
        // Reserve room around the *visible* centre during the fold. A press
        // near the edge of the large panel can be 200 DIP from that centre.
        double left=TrackAxis(Left,delta.X,l,r,Width,x+foldShift.X,l+ax*(r-l),212*Scale,76*Scale);
        double top=TrackAxis(Top,delta.Y,t,b,Height,y+foldShift.Y,t+ay*(b-t),176*Scale,40*Scale);
        MoveStage(left,top,dpi);
        offset.X=x-Left-Width/2;
        offset.Y=y-Top-Height/2;
    }
    void MoveStage(double left,double top,DpiScale dpi)
    {
        double sx=dpi.DpiScaleX,sy=dpi.DpiScaleY;
        int x=(int)Math.Round(left*sx),y=(int)Math.Round(top*sy);
        if(x==Math.Round(Left*sx) && y==Math.Round(Top*sy))return;
        // One diagonal move instead of two separately composited axis changes.
        const uint keepSizeOrderAndFocus=0x0001|0x0004|0x0010|0x0200;
        if(dragHandle==0 || !PositionWindow(dragHandle,0,x,y,0,0,keepSizeOrderAndFocus))
        {
            Left=left;
            Top=top;
        }
    }
    void MoveToPointer(Point cursor)
    {
        if(origin is not Point p || S.Locked)return;
        var delta=cursor-p;
        if(delta.LengthSquared==0 || (!moving && delta.Length<6))return;
        var dpi=VisualTreeHelper.GetDpi(this);
        bool pickup=!moving;
        if(pickup)
        {
            var grip=ClampPointer(p,dpi);
            moving=true;
            dragHandle=new WindowInteropHelper(this).Handle;
            landing.Stop();
            PauseBanners();
            if(form==Form.Open){Keyboard.ClearFocus();Pin(false);}
            // Pick up a moving capsule at its current visual position, even on a
            // second grab during the return. The fold is independent of the pointer.
            var x=Left+Width/2+offset.X+foldShift.X+coast.X-grip.X;
            var y=Top+Height/2+offset.Y+foldShift.Y+coast.Y-grip.Y;
            Tween(offset,TranslateTransform.XProperty,offset.X,0,true);
            Tween(offset,TranslateTransform.YProperty,offset.Y,0,true);
            Tween(foldShift,TranslateTransform.XProperty,x,0,true);
            Tween(foldShift,TranslateTransform.YProperty,y,0,true);
            CatchCapsule();
            Compact(false,true);
            RoundEdges();
        }
        origin=cursor;
        var travelDip=new Vector(delta.X/dpi.DpiScaleX,delta.Y/dpi.DpiScaleY);
        FollowPointer(cursor,travelDip,dpi);
        if(pickup)
        {
            // WPF returns the destination until a new animation has ticked.
            // Position the stage using the original grip before starting it.
            Tween(foldShift,TranslateTransform.XProperty,0,FoldMs);
            Tween(foldShift,TranslateTransform.YProperty,0,FoldMs);
        }
        PushContents(travelDip);
    }
    void ReleasePill(object sender,MouseButtonEventArgs e)
    {
        if(origin==null)return;
        if(moving || dragFrame)MoveToPointer(CursorOnScreen());
        bool click=fromStrip && !moving;
        EndDrag();e.Handled=true;
        if(click)OpenStripItem();
    }
    void OpenStripItem()
    {
        if(fromTelegram)OpenTelegram();
        else if(fromExtra>=0)Expand(true,fromExtra);
        else if(fromNote && compactNote!=null)OpenNote(compactNote);
        else Expand(true,fromWatch?14:0);
    }
    void EndDrag(System.Drawing.Rectangle? work=null)
    {
        CancelDragFrame();
        pressedAt=0;
        var cursor=origin;origin=null;
        if(Island.IsMouseCaptured)Island.ReleaseMouseCapture();
        if(!moving || cursor is not Point p)return;
        if(work==null)
        {
            var all=Forms.Screen.AllScreens.OrderByDescending(s=>s.Primary).ToArray();
            int i=Array.FindIndex(all,m=>m.Bounds.Contains((int)p.X,(int)p.Y));
            S.Monitor=i>=0?i:Math.Clamp(S.Monitor,0,all.Length-1);
            work=all[S.Monitor].WorkingArea;
        }
        var a=work.Value;var dpi=VisualTreeHelper.GetDpi(this);
        (S.AnchorX,S.AnchorY)=Magnet((p.X-a.Left)/a.Width,(p.Y-a.Top)/a.Height,a.Width/dpi.DpiScaleX,a.Height/dpi.DpiScaleY);
        S.Position=(int)Math.Round(2*S.AnchorX);S.Bottom=S.AnchorY>.5;
        moving=false;
        if(Motion)Restart(landing);
        PlaceIn(a,true);Land();Change();
        if(!landing.IsEnabled)RestoreAfterDrop();
    }
    void RestoreAfterDrop()
    {
        landing.Stop();
        if(closed || moving)return;
        RoundEdges();
        Compact();PumpBanners();
    }
}
