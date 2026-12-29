using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Rectangle=System.Drawing.Rectangle;

namespace DynamicIsland.UI;

public partial class TopWindow
{
    void RefreshMiniGlass()
    {
        foreach(var shell in satellites.Values)shell.RefreshGlass();
        // A newly pulled cell joins the dictionary only when it is released.
        if(pull?.Preview is {} preview && preview!=pull.Origin)preview.RefreshGlass();
    }

    // Transparent room around the pill keeps the liquid connection out of the
    // main window's clip. Only the visible face participates in hit testing.
    sealed partial class MiniShell : Window
    {
        readonly double SpanX,SpanY;
        Point Center=>new(SpanX/2,SpanY/2);
        static readonly Brush Rest=Paint("#090A0C"),Edge=Paint("#33373D"),Seam=Paint("#37383E");
        readonly TopWindow main;
        internal string Id{get;}
        readonly double full,tall;
        readonly TextBlock bead=T("",14);
        readonly Canvas items=new(){HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
        readonly Dictionary<string,Slot> cells=new();
        readonly ScaleTransform bounce=new();
        readonly TranslateTransform drift=new();
        readonly System.Windows.Shapes.Path bridge=new(){IsHitTestVisible=false,Stretch=Stretch.None};
        readonly Border face;
        readonly LensFace lens=new();
        Brush idleFill=Rest,idleEdge=Edge;
        readonly Grid stage=new();
        nint hwnd;
        bool closing;
        double gripRange;
        internal Point Anchor{get;private set;}
        internal PartDock Dock{get;private set;}
        internal Rect BoundsPx
        {
            get
            {
                var (sx,sy)=Units();
                return new(Dock.Center.X-wide*sx/2,Dock.Center.Y-high*sy/2,wide*sx,high*sy);
            }
        }
        const int ExtendedStyle=-20, NoActivate=0x08000000, ToolWindow=0x80;
        [DllImport("user32.dll")] static extern int GetWindowLongW(nint window,int index);
        [DllImport("user32.dll")] static extern int SetWindowLongW(nint window,int index,int value);
        [DllImport("user32.dll")] static extern bool SetWindowPos(nint window,nint after,int x,int y,int width,int height,uint flags);

        static double LengthOf(string key)=>key switch
        {
            MusicPart=>163,TransferPart=>136,WatchPart or ChargePart=>116,
            TimerPart or AudioPart or WeatherPart=>101,
            _=>IsPowerPart(key)?116:ExtraWidth(key)
        };
        string Hint(string key)=>key switch
        {
            AudioPart=>"Микшер · колёсико меняет громкость",MusicPart=>"Пауза или продолжение",
            TimerPart=>"Таймер · пауза или продолжение",WatchPart=>"Секундомер · пуск или пауза",
            WeatherPart=>"Погода",ChargePart=>"Заряд устройств",TransferPart=>"Игры и загрузки",
            _=>IsPowerPart(key)?main.PowerPartTitle(key):ExtraTitle(key)
        };

        // One border and one hit target per item. The small grip belongs to the
        // whole window, so dragging a cell never has to guess the user's intent.
        void Bind(Border pad,string key, bool handle=false)
        {
            main.PullFrom(pad,key,this);
            pad.ToolTip=handle?"Переместить группу · правая кнопка возвращает всю группу":
                Hint(key)+"\nПотяни, чтобы отделить · правая кнопка возвращает на панель";
            if(key==AudioPart)pad.PreviewMouseWheel+=main.Wheel;
            if(handle)pad.Cursor=Cursors.SizeAll;
            pad.MouseRightButtonUp+=(_,e)=>{e.Handled=true;if(main.pull==null)main.ReturnPart(key);};
        }

        internal MiniShell(TopWindow main,string id)
        {
            this.main=main;Id=id;
            var ids=Members(id);
            var rows=Rows(id);
            (columns,full,tall)=MeasureRows(rows);
            double cornerSize=CornerSize(ids.Length);
            wide=full;high=tall;
            SpanX=stage.Width=Math.Max(216,Math.Max(cornerSize,Math.Max(full,SideWidth(ids.Length)))+100);
            SpanY=stage.Height=Math.Max(188,Math.Max(cornerSize,Math.Max(tall,SideHeight(ids.Length)))+100);
            face=new Border{Width=full,Height=tall,BorderThickness=new(1),
                CornerRadius=new(17),RenderTransform=new TransformGroup{Children={bounce,drift}},RenderTransformOrigin=new(.5,.5),
                HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
            RefreshGlass();
            var layout=new Grid{ClipToBounds=true};
            face.Child=layout;
            layout.Children.Add(lens);
            layout.Children.Add(items);
            bead.HorizontalAlignment=HorizontalAlignment.Center;
            bead.IsHitTestVisible=false;bead.Opacity=0;
            layout.Children.Add(bead);
            BuildCells(rows);
            ArrangeCells();
            stage.Children.Add(bridge);stage.Children.Add(face);
            Content=new Viewbox{Child=stage};
            Title="Прилив · мини-капсула";
            WindowStyle=WindowStyle.None; ResizeMode=ResizeMode.NoResize;
            AllowsTransparency=true; Background=Brushes.Transparent; Topmost=!App.Checking;
            ShowInTaskbar=false; ShowActivated=false; WindowStartupLocation=WindowStartupLocation.Manual;
            FontFamily=main.FontFamily;
            Left=main.Left;Top=main.Top;
            Width=SpanX*main.Scale;Height=SpanY*main.Scale;
            SourceInitialized+=(_,_)=>{
                hwnd=new WindowInteropHelper(this).Handle;
                SetWindowLongW(hwnd,ExtendedStyle,GetWindowLongW(hwnd,ExtendedStyle)|ToolWindow|NoActivate);
            };
            Closed+=(_,_)=>{
                if(!main.closed && main.satellites.TryGetValue(Id,out var current) && current==this)
                {
                    main.satellites.Remove(Id);
                    main.ReturnPart(Id);
                }
            };
            Render();
        }
        internal void RefreshGlass()
        {
            // Let the existing border follow the live corner radii. Nothing
            // needs to be rasterized or rebuilt when a widget changes shape.
            bool glass=main.GlassEnabled;
            idleFill=glass?GlassSurface.Base(main.GlassLevel):Rest;
            idleEdge=glass?Brushes.Transparent:Edge;
            items.Effect=glass?GlassSurface.Ink:null;
            lens.Visibility=glass?Visibility.Visible:Visibility.Collapsed;
            // Keep the drag and merge cues until Settle or Mark(false).
            if(main.pull?.Target==this || main.pull?.Preview==this)return;
            face.Background=idleFill;
            face.BorderBrush=idleEdge;
        }
        internal void Render()
        {
            foreach(var (key,cell) in cells)
            {
                var data=main.ReadPart(key);
                cell.glyph.Text=data.glyph;
                cell.glyph.Foreground=S.Tint?data.ink:Brushes.White;
                string hint=Hint(key);
                if(cell.value!=data.label || cell.title!=hint)
                {
                    cell.value=data.label;cell.title=hint;
                    UpdateLabel(key,cell);
                }
            }
            var first=cells.Values.First();
            bead.Text=first.glyph.Text;bead.FontFamily=first.glyph.FontFamily;
            bead.Foreground=first.glyph.Foreground;
        }
        internal bool Has(string key)=>cells.ContainsKey(key);
        internal void StartCell(Point start)=>gripRange=Math.Clamp(main.IslandGap(start),1,112);
        internal Border Cell(string key)=>cells[key].pad;
        internal string Reading(string key)=>cells[key].value;
        (double x,double y) Units()
        {
            var dpi=VisualTreeHelper.GetDpi(this);
            return (dpi.DpiScaleX*main.Scale,dpi.DpiScaleY*main.Scale);
        }
        internal bool Contains(Point cursor) => IsVisible && stage.Opacity>0 && Opacity>0 &&
            DropBridge.Distance(new Rect(face.RenderSize),face.CornerRadius,face.PointFromScreen(cursor),out _)<=0;
        internal Vector Grip(Point cursor,FrameworkElement? source=null)
        {
            grabSide=side;grabCorner=corner;grabFlat=flat;
            if(source!=null && cells.Count>1 && cells.Values.Any(v=>v.pad==source))
                return source.PointToScreen(new Point(source.ActualWidth/2,source.ActualHeight/2))-cursor;
            var center=stage.PointToScreen(Center);
            gripRange=Math.Clamp(main.IslandGap(cursor),1,112);
            // The input to the magnetic curve is stable at intermediate sizes.
            // The compositor can shift the HWND, so take the physical grab
            // offset from the same visual as the control which took capture.
            return center-cursor+new Vector(Math.Abs(Dock.X)==1?0:Anchor.X-Dock.Center.X,
                                            Math.Abs(Dock.Y)==1?0:Anchor.Y-Dock.Center.Y);
        }

        Point PlaceAt(Point point,Rectangle work)
        {
            var (sx,sy)=Units();
            Anchor=point;
            Adapt(point,work,sx,sy);
            Dock=PartDock.Fit(point,work,wide,high,sx,sy,S.Magnetic);
            var c=Dock.Corners;
            double f=Math.Clamp(Math.Min(wide,high)/34,1,1.65);
            face.CornerRadius=new(c.TopLeft*f,c.TopRight*f,c.BottomRight*f,c.BottomLeft*f);
            lens.Contour(face.CornerRadius,1);
            int left=(int)Math.Round(Dock.Center.X-Center.X*sx),top=(int)Math.Round(Dock.Center.Y-Center.Y*sy);
            var old=PointToScreen(new Point());
            if(old.X!=left || old.Y!=top)SetWindowPos(hwnd,0,left,top,0,0,0x0015);
            return new(left+Center.X*sx,top+Center.Y*sy);
        }
        void Prepare()
        {
            Width=SpanX*main.Scale;Height=SpanY*main.Scale;
            if(IsVisible)return;
            stage.Opacity=0;
            Show();
        }
        internal void Sync(double[] at)
        {
            if(main.hidden || !main.IsVisible){if(IsVisible)Hide();return;}
            Render();
            Prepare();
            var screens=PartScreens();
            var rect=main.proofArea??screens[Math.Min((int)at[0],screens.Length-1)].WorkingArea;
            PlaceAt(new(rect.Left+rect.Width*at[1],rect.Top+rect.Height*at[2]),rect);
            stage.Opacity=1;
        }

        internal void Lift()
        {
            Prepare();
            face.BeginAnimation(WidthProperty,null);
            face.BeginAnimation(HeightProperty,null);
            items.BeginAnimation(OpacityProperty,null);
            bead.BeginAnimation(OpacityProperty,null);
            face.RenderTransformOrigin=new(.5,.5);
            drift.BeginAnimation(TranslateTransform.XProperty,null);
            drift.BeginAnimation(TranslateTransform.YProperty,null);
            drift.X=drift.Y=0;
            bounce.BeginAnimation(ScaleTransform.ScaleXProperty,null);
            bounce.BeginAnimation(ScaleTransform.ScaleYProperty,null);
        }
        static double Ease(double t)
        {
            t=Math.Clamp(t,0,1);
            return t*t*(3-2*t);
        }
        internal void Follow(Point cursor,Vector grip,double gap,bool fromPanel)
        {
            drift.X=drift.Y=0;
            if(gap<=0 && !fromPanel)
            {
                stage.Opacity=0;
                bridge.Data=null;
                return;
            }

            // Keep the grab point until the capsule starts folding into the
            // island. Both directions use the same shape at each distance.
            double retain=gripRange>0?Ease(gap/gripRange):0;
            var (sx,sy)=Units();
            var work=main.PartArea(cursor);
            var raw=cursor+EdgeGrip(cursor,grip,work,sx,sy)*retain;
            // The feedback droplet rides just ahead of the pointer inside the
            // panel, then meets the actual screen-space seam as the hand exits.
            if(fromPanel && gap<0)raw+=new Vector(-10*sx,-15*sy)*Ease(-gap/24);
            // An off-centre grip may already be over the adjacent display.
            // Change monitors only when the pointer itself crosses the seam.
            var center=PlaceAt(raw,work);
            // A capsule released close to the rim is already full-sized. Fold
            // it only when it moves closer, without a jump on the next pickup.
            double shapeGap=gripRange>0?gap+(112-gripRange)*retain:gap;
            double size=fromPanel?.8+.2*Ease(gap/22):Motion?Ease(shapeGap/22):1;
            double open=Motion?Ease((shapeGap-55)/57):gap<=12?0:1;
            face.Width=34+(wide-34)*open;
            face.Height=34+(high-34)*open;
            bounce.ScaleX=bounce.ScaleY=size;
            bead.Opacity=(fromPanel?1:Ease((shapeGap-11)/18))*(1-Ease(open/.48));
            items.Opacity=Ease((open-.18)/.82);
            stage.Opacity=fromPanel || !Motion?1:Ease(gap/5);
            var skin=idleFill==Rest?main.Crop.Background??Rest:idleFill;
            face.Background=gap<0?idleFill:open<.5?skin:idleFill;
            face.BorderBrush=gap<=0?bead.Foreground:open<.5?skin:idleEdge;
            bridge.Data=null;
            if(!Motion || gap<=0 || shapeGap>=112 || size<.001)return;
            Point Local(Point p)=>new(Center.X+(p.X-center.X)/sx,Center.Y+(p.Y-center.Y)/sy);
            var bounds=new Rect(Local(main.Crop.PointToScreen(new Point())),Local(main.Crop.PointToScreen(
                new Point(main.Crop.ActualWidth,main.Crop.ActualHeight))));
            var c=main.Island.CornerRadius;
            double f=bounds.Width/Math.Max(1,main.Crop.ActualWidth);
            var corners=new CornerRadius(c.TopLeft*f,c.TopRight*f,c.BottomRight*f,c.BottomLeft*f);
            bridge.Fill=skin;
            bridge.Data=DropBridge.Between(bounds,corners,Center,17*size,out _);
        }

        internal void Settle(bool snap=false)
        {
            stage.Opacity=1;
            bridge.Data=null;
            face.Background=idleFill;
            face.BorderBrush=idleEdge;
            drift.X=drift.Y=0;
            Tween(face,WidthProperty,wide,155,snap,true);
            Tween(face,HeightProperty,high,155,snap,true);
            Tween(items,OpacityProperty,1,145,snap);
            Tween(bead,OpacityProperty,0,90,snap);
            Tween(bounce,ScaleTransform.ScaleXProperty,1,145,snap,true);
            Tween(bounce,ScaleTransform.ScaleYProperty,1,145,snap,true);
        }
        internal void Mark(bool on)
        {
            face.BorderBrush=on?Mint:idleEdge;
            face.Background=on?Paint("#0A2723"):idleFill;
            Tween(bounce,ScaleTransform.ScaleXProperty,on?1.035:1,115,false,true);
            Tween(bounce,ScaleTransform.ScaleYProperty,on?1.07:1,115,false,true);
        }
        internal void Reach(MiniShell other,JoinEdge edge)
        {
            face.BorderBrush=Mint;
            bridge.Data=null;
            if(!Motion)return;
            var (sx,sy)=Units();
            var a=BoundsPx;var b=other.BoundsPx;
            var p=Dock.Center;
            var bounds=new Rect(Center.X+(b.X-p.X)/sx,Center.Y+(b.Y-p.Y)/sy,b.Width/sx,b.Height/sy);
            var toward=edge switch
            {
                JoinEdge.Top=>new Vector(0,1), JoinEdge.Bottom=>new Vector(0,-1),
                JoinEdge.Left=>new Vector(1,0), _=>new Vector(-1,0)
            };
            // Fold towards the contact point, preserving the original hit
            // bounds for hysteresis. Reversing the drag unfolds the same path.
            double gap=PartDock.JoinDistance(a,b)/sx;
            double fold=Ease((30-gap)/48);
            double w=face.Width,h=face.Height;
            face.Width=Mix(w,34,fold);
            face.Height=Mix(h,34,fold);
            double travel=((w-face.Width)*Math.Abs(toward.X)+(h-face.Height)*Math.Abs(toward.Y))*.5;
            var offset=toward*(travel+fold*5);
            drift.X=offset.X;drift.Y=offset.Y;
            items.Opacity*=1-Ease(fold/.55);
            bead.Opacity=Ease((fold-.25)/.55);
            var tip=Center+offset+toward*Math.Max(0,
                (Math.Abs(toward.X)*face.Width+Math.Abs(toward.Y)*face.Height)*.5-17);
            bridge.Fill=other.face.Background;
            bridge.Data=DropBridge.Between(bounds,other.face.CornerRadius,tip,17,out _);
            stage.Opacity=1-.86*Ease((-gap+3)/32);
        }

        internal void Fuse(Rect before,JoinEdge edge)
        {
            if(!Motion)return;
            var (sx,sy)=Units();
            var shift=before.TopLeft+new Vector(before.Width,before.Height)*.5-Dock.Center;
            var pivot=edge switch
            {
                JoinEdge.Top=>new Point(.5,1),JoinEdge.Bottom=>new Point(.5,0),
                JoinEdge.Left=>new Point(1,.5),_=>new Point(0,.5)
            };
            face.RenderTransformOrigin=pivot;
            bounce.ScaleX=Math.Clamp(before.Width/(wide*sx),.32,1.5);
            bounce.ScaleY=Math.Clamp(before.Height/(high*sy),.32,1.5);
            drift.X=shift.X/sx-(pivot.X-.5)*wide*(1-bounce.ScaleX);
            drift.Y=shift.Y/sy-(pivot.Y-.5)*high*(1-bounce.ScaleY);
            Tween(drift,TranslateTransform.XProperty,0,190,false,true);
            Tween(drift,TranslateTransform.YProperty,0,190,false,true);
            items.Opacity=.3;
            Tween(bounce,ScaleTransform.ScaleXProperty,1,190,false,true);
            Tween(bounce,ScaleTransform.ScaleYProperty,1,190,false,true);
            Tween(items,OpacityProperty,1,145);
        }
        internal void Join()
        {
            if(closing)return;
            closing=true;
            IsHitTestVisible=false;
            if(!Motion || !IsVisible || main.closed || stage.Opacity==0){Close();return;}
            var fade=new DoubleAnimation(Opacity,0,TimeSpan.FromMilliseconds(165));
            fade.Completed+=(_,_)=>Close();
            Tween(face,WidthProperty,34,110,false);
            Tween(items,OpacityProperty,0,62,false);
            Tween(bounce,ScaleTransform.ScaleXProperty,.15,165,false);
            Tween(bounce,ScaleTransform.ScaleYProperty,.15,165,false);
            BeginAnimation(OpacityProperty,fade);
        }
        internal Grid Visual=>stage;
        internal Border Surface=>face;
        internal bool HasNeck=>bridge.Data!=null;
        internal bool IsBead=>face.Width<40;
    }
}
