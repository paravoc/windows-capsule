using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DynamicIsland.Core;
using static System.Windows.Visibility;

namespace DynamicIsland.UI;

public partial class TopWindow
{
    async Task WinterProof(string dir)
    {
        S.Tint=false;S.Snow=true;S.Animate=true;SetTints();
        var frames=new List<(BitmapSource pixels,int when)>();
        var timer=System.Diagnostics.Stopwatch.StartNew();
        async Task Record(int span,int hold=0)
        {
            long until=timer.ElapsedMilliseconds+span;
            do
            {
                await Task.Delay(24);
                UpdateLayout();
                var image=new RenderTargetBitmap((int)Math.Round(Island.ActualWidth*1.5),
                    (int)Math.Round(Island.ActualHeight*1.5),144,144,PixelFormats.Pbgra32);
                var drawing=new DrawingVisual();
                using(var dc=drawing.RenderOpen())
                    dc.DrawRectangle(new VisualBrush(Island),null,new Rect(Island.RenderSize));
                image.Render(drawing);image.Freeze();
                frames.Add((image,(int)timer.ElapsedMilliseconds));
            }while(timer.ElapsedMilliseconds<until);
            if(hold!=0)await Task.Delay(hold);
        }
        void Flush(string section,int hold)
        {
            var path=Path.Combine(dir,section);Directory.CreateDirectory(path);
            List<string> times=new();
            for(int i=0;i<frames.Count;i++)
            {
                times.Add((i+1==frames.Count?hold:frames[i+1].when-frames[i].when).ToString());
                var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(frames[i].pixels));
                using var output=File.Create(Path.Combine(path,$"motion-{i}.png"));png.Save(output);
            }
            File.WriteAllLines(Path.Combine(path,"times.txt"),times);frames.Clear();
        }
        ApplySample(Readout.Empty);Compact(true);Time.Text="16:15";
        await Record(5300);Flush("snow",32);
        SelectSeconds(300);Expand(true,1);await Task.Delay(445);
        await Record(1,480);
        SelectSeconds(25*60);await Record(415,360);
        secondDrum!.MoveBy(30);await Record(420,425);
        minuteDrum!.MoveBy(1);await Record(290,270);
        SelectSeconds(3600);await Record(395,510);
        SelectSeconds(300);await Record(398);Flush("timer",310);
    }

    async Task MotionProof(string dir)
    {
        var frames=new List<(BitmapSource frame,int at)>();
        // Keep the README animation transparent in both GitHub themes.
        // Centre the strip so both compact and expanded states have even margins.
        Stage.Background=null;
        S.Scale=0;S.AnchorX=S.AnchorY=.5;S.Magnetic=true;
        PlaceIn(new System.Drawing.Rectangle(-24000,-24000,2400,1440),false);
        var idle=Readout.Empty with{Program="Браузер",Cpu=16,Ram=53,Volume=60,Battery=75,Power=true,Layout="RU"};
        ApplySample(idle);Compact(true);Time.Text=BigTime.Text="15:39";
        var clock=System.Diagnostics.Stopwatch.StartNew();
        async Task Record(int span,int follow=0)
        {
            long start=clock.ElapsedMilliseconds;
            do
            {
                // Continue recording the moving snow even after the panel settles.
                await Task.Delay(clock.ElapsedMilliseconds-start<span?10:36);
                UpdateLayout();DrawPosition();UpdateLayout();
                var sheet=new RenderTargetBitmap(840,693,144,144,PixelFormats.Pbgra32);
                sheet.Render(Stage);
                var bmp=new CroppedBitmap(sheet,new Int32Rect(120,106,600,480));bmp.Freeze();
                frames.Add((bmp,(int)clock.ElapsedMilliseconds));
            }while(clock.ElapsedMilliseconds-start<span+follow);
        }
        await Record(1,400);
        ApplyCapture(CaptureStatus.Empty with{Mic=true,Microphones=["Handy"],ActiveMuted=false});
        await Record(340,750);
        HoverAt(true,false);await Record(345,960);
        LeaveIsland();await Record(310,250);
        ApplyCapture(CaptureStatus.Empty);await Record(333,190);
        var image=new BitmapImage(new Uri("pack://application:,,,/assets/coast.png"));
        ShowClip(new("Снимок экрана","1920 × 1080 пикс.  ·  624 КБ",image,"Ножницы",true,true));
        await Record(370,890);
        ClearToast();await Record(340,200);
        ShowClip(new("Скопировано","Встречаемся в 19:30 у входа",null,"Заметки",false,false));
        await Record(300,820);ClearToast();await Record(340,180);
        SaveFrames(dir,frames);
    }
    static void SaveFrames(string dir,List<(BitmapSource frame,int at)> frames)
    {
        var times=new List<int>();
        for(int i=0;i<frames.Count;i++)
        {
            times.Add(i==frames.Count-1?330:frames[i+1].at-frames[i].at);
            var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(frames[i].frame));
            using var output=File.Create(Path.Combine(dir,$"motion-{i}.png"));enc.Save(output);
        }
        File.WriteAllLines(Path.Combine(dir,"times.txt"),times.Select(i=>i.ToString()));
    }

    async Task DragProof(string dir,Action<bool,string> check)
    {
        // Exercise the real window on an off-screen work area. No global pointer input.
        var dpi=VisualTreeHelper.GetDpi(this);
        var work=new System.Drawing.Rectangle(-24000,-24000,2400,1440);
        S.AnchorX=S.AnchorY=.5;S.Magnetic=false;
        PlaceIn(work,false);
        ApplySample(Readout.Empty with{Program="Браузер",Ram=53,Volume=60,Battery=75,Power=true,Layout="RU"});
        Time.Text=BigTime.Text="16:15";
        ShowWeather(new(7,61,true));
        Expand(true);await WaitForReveal();
        Point At(double x,double y)=>Island.PointToScreen(new Point(x,y));
        Point Center()=>At(Island.ActualWidth/2,Island.ActualHeight/2);
        Vector Move(double dx,double dy)=>new(dx*dpi.DpiScaleX,dy*dpi.DpiScaleY);
        var grip=At(73,77);
        origin=grip;
        MoveToPointer(grip+new Vector(2,2));
        check(!moving && form==Form.Open && pinned,"Click tolerance preserves open panel");
        S.Locked=true;MoveToPointer(grip+Move(100,50));S.Locked=false;
        check(!moving && form==Form.Open,"Position lock");
        var target=grip+Move(139,99);
        var fold=new List<(BitmapSource frame,int at)>();
        Stage.Background=Paint("#222833");
        var tick=System.Diagnostics.Stopwatch.StartNew();
        do
        {
            double u=Math.Min(1,tick.ElapsedMilliseconds/325d);
            MoveToPointer(grip+(target-grip)*(.5-.5*Math.Cos(Math.PI*u)));
            UpdateLayout();
            var img=new RenderTargetBitmap(840,693,144,144,PixelFormats.Pbgra32);
            img.Render(Stage);img.Freeze();fold.Add((img,(int)tick.ElapsedMilliseconds));
            await Task.Delay(13);
        }while(tick.ElapsedMilliseconds<375);
        MoveToPointer(target);UpdateLayout();
        SaveFrames(Directory.CreateDirectory(Path.Combine(dir,"fold")).FullName,fold);
        fold.Clear();
        check(moving && !pinned && form==Form.Compact && snow.IsVisible && !PanelView.IsVisible
            && Island.ActualWidth==120 && Island.ActualHeight==34,"Open panel folds to 120 x 34");
        check((Center()-target).Length<3,"Fold follows the grab point");
        check(Capsule.Opacity>.99 && Time.IsVisible && MiniWeather.IsVisible && MiniWeather.Text.Contains("7°"),
            "Clock and weather stay on the moving island");
        EndDrag(work);
        bool readable=true;
        void CheckLanding(object? sender,EventArgs args)
        {
            readable&=Capsule.IsVisible && Capsule.Opacity>.96 && Time.IsVisible && MiniWeather.IsVisible;
        }
        CompositionTarget.Rendering+=CheckLanding;
        try {CheckLanding(null,EventArgs.Empty);await Task.Delay(520);}
        finally {CompositionTarget.Rendering-=CheckLanding;}
        check(readable,"Clock and temperature stay visible on every frame of the glide");
        ShowWeather(null);
        check(!Miniature && form==Form.Compact && (Center()-target).Length<3,"Free drop without drift");

        var frames=new List<(BitmapSource frame,int at)>();
        var timer=System.Diagnostics.Stopwatch.StartNew();
        var start=Center();
        var bg=Paint("#222833");
        var trace=new List<string>();
        void Record()
        {
            UpdateLayout();
            var view=new DrawingVisual();
            var pos=PointToScreen(new Point())-start;
            using(var dc=view.RenderOpen())
            {
                dc.DrawRectangle(bg,null,new Rect(0,0,410,112));
                dc.DrawRectangle(new VisualBrush(Stage),null,new Rect(205+pos.X/dpi.DpiScaleX,
                    56+pos.Y/dpi.DpiScaleY,Width,Height));
            }
            var img=new RenderTargetBitmap(615,168,144,144,PixelFormats.Pbgra32);
            img.Render(view);img.Freeze();frames.Add((img,(int)timer.ElapsedMilliseconds));
            trace.Add(FormattableString.Invariant($"{frames.Count-1} {timer.ElapsedMilliseconds} {(Center()-start).X:F1} {(Center()-start).Y:F1} {clockShift.X:F2} {clockShift.Y:F2} {flakes.Position.X:F2} {flakes.Position.Y:F2}"));
        }
        Stage.Background=bg;
        Record();await Task.Delay(320);
        origin=start;
        async Task Sweep(double x,double y,int duration,bool flick=false)
        {
            var a=origin!.Value;var end=start+Move(x,y);
            long then=timer.ElapsedMilliseconds;
            double u,clockPeak=0,snowPeak=0;
            do
            {
                await Task.Delay(12);
                u=Math.Min(1d,(timer.ElapsedMilliseconds-then)/(double)duration);
                MoveToPointer(a+(end-a)*(flick?u:(.5-.5*Math.Cos(Math.PI*u))));
                Record();
                var direction=a-end;direction.Normalize();
                clockPeak=Math.Max(clockPeak,direction*digits.Position);
                snowPeak=Math.Max(snowPeak,direction*flakes.Position);
            }while(u<1);
            check(!Motion || (clockPeak>2 && snowPeak>3),FormattableString.Invariant($"Opposite motion to {x},{y} · clock {clockPeak:F2} · snow {snowPeak:F2}"));
        }
        await Sweep(-124,0,365);
        await Sweep(124,0,520);
        await Sweep(63,-28,174);
        await Sweep(-88,26,360);
        await Sweep(0,0,158,true);
        EndDrag(work);
        long dropTime=timer.ElapsedMilliseconds;
        double advance=0;
        do
        {
            await Task.Delay(13);Record();
            advance=Math.Max(advance,coast.X);
        }while(timer.ElapsedMilliseconds-dropTime<680);
        check(!Motion || advance is >4 and <=28,FormattableString.Invariant($"Forward release travel {advance:F1} DIP"));
        File.WriteAllLines(Path.Combine(dir,"positions.txt"),trace);
        check(lastFrame==0 && clockShift.X==0 && clockShift.Y==0 && flakes.Position.Length==0
            && stretch.ScaleX==1 && stretch.ScaleY==1,"Springs settle and detach");
        check((Center()-start).Length<3,"Symmetric path returns to starting point");
        SaveFrames(dir,frames);

        // Regression: dragging a top-docked capsule into open space used to
        // move the HWND up by 214 DIP before WPF repainted its backing surface.
        S.Magnetic=true;S.AnchorX=.5;S.AnchorY=0;
        PlaceIn(work,false);UpdateLayout();
        var top=Center();origin=top;
        for(int step=1;step<=20;step++)
        {
            MoveToPointer(top+Move(0,19*step));await Task.Delay(15);
        }
        var released=Center();
        var stageAtRelease=PointToScreen(new Point());
        bool stable=true;double dy=0;
        void ObserveFrame(object? sender,EventArgs args)
        {
            stable&=PointToScreen(new Point())==stageAtRelease && Center().Y>=released.Y-1;
            dy=Math.Max(dy,(Center().Y-released.Y)/dpi.DpiScaleY);
        }
        CompositionTarget.Rendering+=ObserveFrame;
        try
        {
            EndDrag(work);ObserveFrame(null,EventArgs.Empty);await Task.Delay(450);
        }
        finally{CompositionTarget.Rendering-=ObserveFrame;}
        check(stable && (Center()-released).Length<2,"No stage relocation, upward flash or drift on release from top");
        check(!Motion || dy is >5 and <=29,FormattableString.Invariant($"Downward glide {dy:F1} DIP"));

        S.Magnetic=false;origin=Center();MoveToPointer(origin.Value+Move(-100,0));await Task.Delay(330);
        var held=Center();EndDrag(work);await Task.Delay(85);
        check((Center()-held).Length<2 && coast.X==0 && coast.Y==0,"No kick after a stationary hold");
        origin=Center();MoveToPointer(origin.Value+Move(96,0));EndDrag(work);
        await Task.Delay(75);
        var catchAt=Center();origin=catchAt;MoveToPointer(catchAt+Move(-10,0));
        check((Center()-(catchAt+Move(-10,0))).Length<2 && coast.X==0,"Regrab cancels throw without jumping");
        EndDrag(work);await Task.Delay(420);
        check((Center()-(catchAt+Move(-10,0))).Length<2,"Second release uses the new anchor");
        ApplyCapture(CaptureStatus.Empty with{Mic=true,Microphones=["Handy"]});
        Compact(true);UpdateLayout();
        origin=Center();MoveToPointer(origin.Value+Move(48,16));await Task.Delay(245);
        EndDrag(work);UpdateLayout();
        check(landing.IsEnabled && Mic.IsVisible && ActivityText.Text=="Handy" && Time.IsVisible &&
            Capsule.Opacity>.95 && compactWidth>160,"Restore microphone and owner immediately on mouse-up");
        await Task.Delay(410);
        check(statusShift.X==0 && statusShift.Y==0 && Mic.IsVisible && Capsule.Opacity>.95,
            "Indicators settle without a second transition");
        ApplyCapture(CaptureStatus.Empty);
        S.Magnetic=true;S.Scale=2;Compact(true);UpdateLayout();
        origin=Center();MoveToPointer(new Point(work.Left+3,work.Top+4));EndDrag(work);
        await Task.Delay(95);
        check(coast.X==0 && coast.Y==0,"Outward throw suppressed at the screen corner");
        await Task.Delay(290);Expand(true);await WaitForReveal();
        var corner=At(0,0);
        var far=Island.TranslatePoint(new Point(Island.ActualWidth,Island.ActualHeight),Stage);
        check((corner-new Point(work.Left,work.Top)).Length<3 && far.X<=Width && far.Y<=Height,
            "Expanded panel fits after a corner release at 115%");
        S.Scale=1;
        SelectSeconds(300);ToggleTimer();var until=S.TimerUntil;
        Expand(true,1);await Task.Delay(420);
        origin=At(180,7);
        MoveToPointer(new Point(work.Right-3,work.Top+4));EndDrag(work);
        check(shownSide && landing.IsEnabled && SideCapsule.IsVisible && SideTimer.IsVisible && SideActivity.Text==TimerText,
            "Vertical countdown starts with the glide, including a fast release");
        await Task.Delay(680);UpdateLayout();
        check(form==Form.Compact && !moving && !Miniature && !pinned && SideCapsule.IsVisible &&
            SideTimer.IsVisible && SideActivity.Text==TimerText && S.TimerUntil==until,
            "Fast drop into a corner restores live countdown on the vertical capsule");
        check((At(Island.ActualWidth,0)-new Point(work.Right,work.Top)).Length<3
            && Island.CornerRadius.TopRight==0,"Fast drop into upper-right corner");
        origin=Center();MoveToPointer(origin.Value+Move(-220,100));
        ApplyCapture(CaptureStatus.Empty with{Mic=true,Camera=true,Microphones=["Handy"],Cameras=["Камера"]});
        Toast("Таймер","Время вышло",important:true);
        ShowClip(new("","TEST",null,"",false,false));Expand(true);
        await Task.Delay(320);UpdateLayout();
        check(form==Form.Compact && Island.ActualWidth==120 && Mic.IsVisible && Cam.IsVisible && snow.IsVisible
            && !MiniTimer.IsVisible && !Beat.IsVisible && !Peek.IsVisible,"No interruptions, live sensor icons during drag");
        EndDrag(work);await Task.Delay(380);
        check(form==Form.Toast && Headline.Text=="Время вышло","Important notice delivered on landing");
        ClearToast();ResetTimer();ApplyCapture(CaptureStatus.Empty);
        S.AnchorX=S.AnchorY=.5;S.Magnetic=false;S.Scale=2;
        PlaceIn(work,false);Compact(true,true);UpdateLayout();
        Expand(true);await WaitForReveal();
        var nearEdge=At(6,Island.ActualHeight/2);
        var before=PointToScreen(new Point());
        var goal=nearEdge+Move(8,3);
        origin=nearEdge;MoveToPointer(goal);UpdateLayout();
        var shift=PointToScreen(new Point())-before;
        check(moving && Math.Abs(shift.X)<=9*dpi.DpiScaleX && Math.Abs(shift.Y)<=4*dpi.DpiScaleY,
            $"An edge pickup at 115% moves the stage only with the pointer ({shift.X:F1},{shift.Y:F1})");
        EndDrag(work);await Task.Delay(480);UpdateLayout();
        check((Center()-goal).Length<3 && Island.TranslatePoint(new Point(),Stage).X>=-1 &&
            Time.IsVisible && shade.Opacity==0,"Immediate release from the far edge leaves a complete clear capsule");
        Expand(true);await WaitForReveal();ClosePanel();await WaitForReveal(.33);
        var duringClose=Center();
        origin=duringClose;MoveToPointer(duringClose+Move(42,32));
        check(!revealing && moving,"A drag takes over an unfinished close without starting a second reveal");
        await Task.Delay(245);EndDrag(work);await Task.Delay(415);
        check(Time.IsVisible && Capsule.Opacity==1 && !PanelView.IsVisible && shade.Opacity==0 &&
            (Center()-(duringClose+Move(42,32))).Length<3,"Interrupted closing lands at the requested position");
        S.Scale=1;
        S.Animate=false;S.Snow=false;
        Expand(true);UpdateLayout();origin=Center();MoveToPointer(origin.Value+Move(-30,60));UpdateLayout();
        check(moving && Island.ActualWidth==120 && !snow.IsVisible && lastFrame==0,"Reduced motion and snow switch");
        EndDrag(work);
    }

    async Task DictationChecks(Action<bool,string> check,Action<string> snap)
    {
        // Model paired Windows events without touching the desktop clipboard.
        var sequence=new ClipboardStatus.PasteSequence();
        var now=DateTime.Now;
        var none=CaptureStatus.Empty;
        var recording=none with{Mic=true,Microphones=["Handy","Другое приложение"]};
        var transcribing=none with{RecentMic="Handy",MicStopped=now};
        var voice=ClipboardStatus.PasteKind.Dictation;
        var restore=ClipboardStatus.PasteKind.Restore;
        var copy=ClipboardStatus.PasteKind.Normal;
        check(sequence.Next(10,0,null,true,recording,now)==voice &&
            sequence.Next(12,220,null,true,transcribing,now)==restore && sequence.PreviewNumber==10,
            "Handy restore cannot invalidate a transcript waiting for the UI");
        check(sequence.Next(13,260,"Notepad",true,transcribing,now)==copy && sequence.PreviewNumber==13,
            "A manual copy immediately after dictation is independent");
        check(sequence.Next(14,1500,"handy",true,none,now)==voice &&
            sequence.Next(16,1720,"Handy",false,none,now)==restore,"Handy restores an image without a second preview");
        check(sequence.Next(17,2500,null,true,none,now)==copy && sequence.Next(18,2700,null,true,none,now)==copy,
            "Ordinary rapid clipboard updates stay independent");
        check(sequence.Next(19,3200,null,true,transcribing,now.AddSeconds(35))==copy &&
            sequence.Next(20,3550,null,false,recording,now)==copy,"Expired microphone context and ordinary screenshots");
        check(sequence.Next(21,4200,null,true,recording,now)==voice &&
            sequence.Next(22,4400,"Editor",true,recording,now)==copy && sequence.PreviewNumber==22,
            "Unrelated app supersedes a pending voice preview");
        ApplyCapture(transcribing);Compact(true);
        const string spoken="Встреча в пятницу в три";
        if(sequence.Next(23,5000,null,true,status.Capture,now)==voice)
            ShowClip(new("",spoken,null,"",false,false));
        await Task.Delay(220);
        if(sequence.Next(24,5220,null,true,status.Capture,now)!=restore)
            ShowClip(new("","Предыдущий фрагмент",null,"",false,false));
        await Task.Delay(100);snap("handy-paste");
        check(Peek.IsVisible && PeekText.Text==spoken,"Voice preview survives the simulated clipboard restore");
        ClearClip();ApplyCapture(none);Compact(true);
    }

    async Task TransparencyChecks(Action<bool,string> check,Action<string> snap)
    {
        int atmosphere=S.Atmosphere;
        var back=Stage.Background;
        S.Atmosphere=3;
        (byte min,byte max) Alpha()
        {
            UpdateLayout();
            int width=(int)Crop.ActualWidth,height=(int)Crop.ActualHeight;
            var img=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
            img.Render(Crop);
            byte[] data=new byte[4*width*height];img.CopyPixels(data,width*4,0);
            byte lo=255,hi=0;
            for(int y=4;y<height-4;y++)
            for(int x=26;x<width-26;x++)
            {
                var a=data[(y*width+x)*4+3];
                lo=Math.Min(lo,a);hi=Math.Max(hi,a);
            }
            return (lo,hi);
        }
        foreach(int i in new[]{0,2,1})
        {
            S.GlassLevel=i;Compact(true);
            var (low,high)=Alpha();
            Stage.Background=GlassBackdrop();snap("glass-sunset-"+i);Stage.Background=back;
            check(low>0 && low<new[]{92,135,180}[i] && high>=220,$"Tint {i} keeps the background visible through the weather and the clock solid ({low}–{high})");
        }
        S.GlassLevel=0;S.Snow=false;Compact(true);UpdateLayout();
        var plain=new RenderTargetBitmap(120,34,96,96,PixelFormats.Pbgra32);
        plain.Render(Crop);
        var surface=new byte[120*34*4];plain.CopyPixels(surface,480,0);
        int A(int x,int y)=>surface[(y*120+x)*4+3];
        check(lens.Opacity==1 && !lens.IsHitTestVisible && A(75,32)-A(75,24) is >22 and <72 && A(75,17)<35,
            $"Glass darkens gradually at the lower slope and keeps the centre clear ({A(75,32)}, {A(75,24)}, {A(75,17)})");
        S.Snow=true;
        var date=new DateTime(2026,6,2,18,30,0);
        foreach(var (time,weather) in new[]{(1,1),(2,2),(3,4),(3,5),(4,6),(4,1)})
        {
            S.Atmosphere=SkyLandscape.Compose(time,weather);Compact(true);
            snow.Sample(date,4.2);
            Stage.Background=Paint("#353949");snap($"lens-{time}-{weather}");
        }
        snow.Sample(null,null);Stage.Background=back;
        S.Atmosphere=3;S.GlassLevel=1;Compact(true);
        Expand(true);await WaitForReveal(.32);
        var partial=Alpha();
        // Premultiplied WPF bitmap blending can round an opaque pixel to 254.
        check(shade.Background==Brushes.Black && shade.Opacity==1 && partial.min>=254,
            $"Desktop is covered before expanded controls become readable ({shade.Opacity}, {partial.min})");
        await WaitForReveal();snap("glass-open");
        check(shade.Opacity==1 && lens.Opacity==0 && Alpha().min>=254,"Open desktop panel stays opaque");
        ClosePanel();await WaitForReveal();
        check(shade.Opacity==0 && lens.Opacity==1 && Alpha().min<135,"Sunset returns to translucent glass when collapsed");
        S.Atmosphere=atmosphere;Compact(true);
    }

    async Task GlassChecks(Action<bool,string> check,Action<string> snap)
    {
        var fill=Crop.Background;
        var clock=snow.SnowTime;
        await Task.Delay(180);
        check(GameGlass && GlassEnabled && shade.Opacity==0 && !shade.IsHitTestVisible &&
            fill.IsFrozen && !snow.Playing && !snow.IsVisible && clock==snow.SnowTime,
            "Static game glass suspends the sky without intercepting input");
        var prior=Stage.Background;
        Stage.Background=Brushes.White;snap("glass-light");
        Stage.Background=Brushes.Black;snap("glass-dark");
        Stage.Background=GlassBackdrop();snap("glass-game");
        Stage.Background=prior;
        SetGameGlass(false);Compact(true);
        check(!GlassEnabled && Strip.Effect==null && Crop.Background==Brushes.Black && snow.Playing
            && ActivityText.Text=="144 FPS" && PingLabel.IsVisible,"Opaque game mode keeps FPS and ping");
        SetGameGlass(true);Compact(true);
        check(!snow.Playing && fill==Crop.Background && S.Glass,"Game glass reuses its brush independently of the desktop");
        Expand(true,6);await WaitForReveal();snap("game-settings");
        check(shade.Opacity==1 && snow.Opacity==1 && UsageCard.Background is SolidColorBrush {Color.A:255},
            "Expanded game controls and cards have an opaque base");
        StackPanel Panel()=>(StackPanel)((ScrollViewer)Pages.Content).Content;
        void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var toggles=(System.Windows.Controls.Primitives.UniformGrid)Panel().Children[1];
        Click(((Grid)toggles.Children[2]).Children.OfType<Button>().Single());
        snap("glass-settings");
        check(tab==33,"Glass controls open from the game page");
        var density=((StackPanel)Panel().Children[2]).Children.OfType<Button>().ToArray();
        foreach(int i in new[]{0,2,1})
        {
            Click(density[i]);UpdateLayout();
            check(GlassLevel==i && Crop.Background==GlassSurface.Base(i) && shade.Opacity==1,
                "Changing the preview keeps settings opaque "+i);
        }
        Click(((Grid)Panel().Children[0]).Children.OfType<Button>().Single());
        check(tab==6,"Return to game options");
        ClosePanel();await WaitForReveal();Compact(true,true);
    }

    internal static async Task<int> Verify(string mode,string dir)
    {
        Directory.CreateDirectory(dir);
        var log=new List<string>();
        string target=Path.Combine(dir,mode+".txt");
        void Check(bool ok,string label)
        {
            if(!ok)throw new Exception(label);
            log.Add("OK "+label);
        }
        try
        {
            var w=new TopWindow { Left=-32000,Top=-32000,Topmost=false };
            w.Show();
            await w.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
            void Snap(string label)
            {
                w.UpdateLayout(); w.DrawPosition();w.UpdateLayout();
                var sheet=new RenderTargetBitmap(840,693,144,144,PixelFormats.Pbgra32);
                sheet.Render(w.Stage);
                var p=w.Island.TranslatePoint(new Point(),w.Stage);
                var bmp=new CroppedBitmap(sheet,new Int32Rect((int)Math.Round(p.X*1.5),(int)Math.Round(p.Y*1.5),
                    (int)Math.Round(w.Island.ActualWidth*1.5),(int)Math.Round(w.Island.ActualHeight*1.5)));
                var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));
                using var output=File.Create(Path.Combine(dir,label+".png"));enc.Save(output);
            }
            if(mode=="--verify" && Environment.GetEnvironmentVariable("PRILIV_REEL") is "sky" or "sky-proof" or "sky-test")
            {
                await w.AtmosphereReel(dir);
                Check(true,"Atmosphere local export");
            }
            else if(mode=="--verify" && Environment.GetEnvironmentVariable("PRILIV_REEL") is "full" or "proof")
            {
                await w.RenderReel(dir);
                Check(true,"Rendered the local presentation from the WPF controls");
            }
            else if(mode=="--verify-notes")
            {
                VerifyNoteStorage(Check);
                await w.NoteProof(Check,Snap);
                await w.CarouselProof(dir,Check,Snap);
                await w.WatchProof(Check,Snap);
            }
            else if(mode=="--verify-drag")
            {
                await w.BackgroundDragChecks(Check);
                await w.RevealProof(Check,Snap);
                await w.DragProof(dir,Check);
            }
            else if(mode=="--verify-winter")
            {
                await w.WinterProof(dir);
                Check(File.Exists(Path.Combine(dir,"snow","times.txt")) && File.Exists(Path.Combine(dir,"timer","times.txt")),"Rendered snow and timer");
            }
            else if(mode=="--verify-fps")
            {
                S.ShowGameFps=true;
                using var renderer=System.Diagnostics.Process.GetProcessesByName("DxFps").Single();
                uint pid=(uint)renderer.Id;
                var selector=new GameSelector();
                Check(selector.Match(renderer,true,0) && selector.Match(renderer,false,pid),"Fullscreen and manually selected window");
                var values=new List<int>();
                var game=Readout.Empty with{GamePid=pid,Program=renderer.ProcessName,Download=1.5};
                while(!renderer.HasExited)
                {
                    w.gameFps=await Task.Run(()=>w.frames.Sample(game));
                    w.ApplySample(game);
                    if(w.gameFps is int value)
                    {
                        values.Add(value);
                        log.Add("Measured "+value);
                        Check(w.ActivityText.Text==value+" FPS","Live FPS in the compact island");
                        Check(w.GameGlass && !w.snow.Playing && w.shade.Opacity==0,"Glass active on live FPS samples");
                        if(values.Count==3){Snap("fps");w.Expand(true,6);await Task.Delay(400);Snap("fps-page");w.ClosePanel();}
                    }
                    await Task.Delay(450);
                }
                Check(values.Count>2,"Received real frame samples. "+w.frames.Problem);
                values.Sort();log.Add($"Median FPS {values[values.Count/2]}");
                w.gameFps=w.frames.Sample(0);
                w.ApplySample(Readout.Empty);await Task.Delay(350);
                Check(w.ActivityText.Text=="" && w.Island.ActualWidth==120,"No FPS or CPU after exit");
            }
            else if(mode=="--verify-motion")
            {
                await w.MotionProof(dir);
                Check(File.Exists(Path.Combine(dir,"times.txt")),"Rendered transitions");
            }
            else if(mode=="--verify-handy")
            {
                bool started=false,stopped=false,shown=false;
                for(int i=0;i<680;i++)
                {
                    var c=await Task.Run(w.monitor.ReadCapture);
                    w.ApplyCapture(c);
                    if(c.Microphones.Contains("Handy"))
                    {
                        if(!started)log.Add("Handy active");
                        started=true;
                        if(w.Mic.IsVisible && w.ActivityText.Text.Contains("Handy") && w.Island.ActualWidth>160)shown=true;
                    }
                    else if(started && c.RecentMic=="Handy" && !c.Mic)
                    {stopped=w.Mic.Visibility==Collapsed;break;}
                    await Task.Delay(130);
                }
                if(!started){w.Finish();w.Close();File.WriteAllText(target,"SKIP — Handy was inactive while observing");return 2;}
                Check(shown,"Windows reports active Handy and UI shows the name");
                Check(stopped,"Mic indicator switched off on release");
                await Task.Delay(1400);w.Compact();await Task.Delay(340);
                Check(w.ActivityText.Text=="" && w.Island.ActualWidth==120,"Returns to idle after release");
            }
            else if(mode=="--verify-toast")
            {
                S.Filter="PowerShell";S.Private=false;S.ShowNotifications=true;
                var access=Windows.UI.Notifications.Management.UserNotificationListener.Current.GetAccessStatus();
                Check(access==Windows.UI.Notifications.Management.UserNotificationListenerAccessStatus.Allowed,"Windows access already allowed");
                await App.Notifications.InitAsync();
                File.WriteAllText(Path.Combine(dir,"ready"),"ok");
                for(int i=0;i<32 && w.form!=Form.Toast;i++)await Task.Delay(320);
                Check(w.form==Form.Toast && w.SourceName.Text.Contains("PowerShell") && w.Detail.Text=="Local synthetic notification",
                    "Real Windows banner displays source and text from the local test fixture");
                await Task.Delay(220);Snap("live-toast");
            }
            else if(mode=="--verify-media")
            {
                await App.Media.InitAsync();
                Check(w.media.Title=="Island Test" && w.media.Artist=="Silent fixture" && w.media.Playing,"Dedicated silent media");
                Check(await App.Media.Send("play") && !w.media.Playing,"Pause");
                Check(await App.Media.Send("play") && w.media.Playing,"Play");
                Check(await App.Media.Send("seek",.4),"Seek");
                await Task.Delay(520);
                Check(await App.Media.Send("play") && !w.media.Playing && Math.Abs(w.media.Pos-60)<3,"Position from Windows after seek");
                w.Expand(true);await Task.Delay(250);Snap("live-player");
            }
            else
            {
                Check(LiveStatus.Active(101,0,100) && !LiveStatus.Active(55,0,100) && !LiveStatus.Active(101,110,100),"Open, stale and closed sensor markers");
                Check(App.Loc.T("tray.exit")=="Выйти","Russian language resource");
                var live=await Task.Run(w.monitor.Read);
                log.Add($"Current Windows sensor statuses only: mic={live.Mic}, camera={live.Camera}");
                Check(live.Cpu==-1,"No CPU polling outside game details");
                Check(S.ShowGameFps,"FPS enabled by default independently of the old CPU switch");
                var idle=Readout.Empty with {Program="Браузер",Cpu=16,Ram=77,Volume=60,Battery=100,Power=true,Layout="RU"};
                w.ApplySample(idle);w.Compact(true);w.Time.Text="15:39";Snap("idle");
                Check(w.Island.ActualWidth==120 && w.Island.ActualHeight==34,"Idle 120 x 34");
                Check(w.ActivityText.Text=="" && w.FindName("Cpu")==null && w.FindName("CpuArc")==null,"No CPU on home or idle with game mode enabled");
                Check(w.Sun.Visibility==Collapsed && w.snow.IsVisible,"No decorative light at rest");
                var snowAt=w.snow.SnowTime;
                await Task.Delay(260);Snap("snow-step");
                Check(S.Animate && Motion && w.snow.SnowTime>snowAt,
                    $"Snow in motion with Windows animation effects {SystemParameters.ClientAreaAnimation}");
                Check(SnowScene.Depth(36)>SnowScene.Depth(2) && SnowScene.Depth(55)<SnowScene.Depth(40),"Snow accumulates then recedes");
                S.Snow=false;w.Compact();Check(!w.snow.IsVisible && !w.snow.Playing,"Snow switch");
                S.Snow=true;S.Animate=false;w.Compact();Check(w.snow.IsVisible && !w.snow.Playing,"Still winter scene");
                S.Animate=true;w.Compact();
                await w.PulseChecks(Check);
                var testClock=System.Diagnostics.Stopwatch.Frequency;
                using(var counter=new GameFrames())
                {
                    for(int i=0;i<=120;i++){counter.Add(1,1+testClock*i/120);if(i%4==0)counter.Add(2,1+testClock*i/120);}
                    Check(counter.Rate(testClock+1)==120 && counter.Rate(5*testClock)==null,"One swap chain, stale samples expire");
                }
                var display=new System.Drawing.Rectangle(0,0,2560,1600);
                Check(GameSelector.Letterboxed(new(0,80,2561,1440),display)
                    && GameSelector.Letterboxed(new(320,0,1920,1600),display)
                    && !GameSelector.Letterboxed(new(0,0,2560,1440),display)
                    && !GameSelector.Letterboxed(new(0,700,2560,200),display),"Letterboxing and pillarboxing without normal windows");
                Check(GameSelector.ParseVodkaFps("Americas | VODKA 30 fps 33.3 ms/frame 3324 draws/frame")==30
                    && GameSelector.ParseVodkaFps("Americas | VODKA 29 fps 34,9 ms/frame")==29
                    && GameSelector.ParseVodkaFps("VODKA 60 fps")==null,"Use only an explicit VODKA frame readout");
                var liveGame=await Task.Run(()=>w.monitor.Read(false,true,0));
                var game=idle with{GamePid=1,ReportedFps=30,Download=9.5};
                if(liveGame.GamePid!=0 && liveGame.ReportedFps is >0)
                {
                    game=game with{GamePid=liveGame.GamePid,ReportedFps=liveGame.ReportedFps};
                    log.Add($"Current game reports {game.ReportedFps} FPS");
                    var handle=new System.Windows.Interop.WindowInteropHelper(w).Handle;
                    bool covered=GameOverlay.CoveredBy(handle,game.GamePid);
                    GameOverlay.EnsureAbove(handle,game.GamePid);
                    if(LiveStatus.ForegroundPid()==game.GamePid)
                        Check(!GameOverlay.CoveredBy(handle,game.GamePid),$"Off-screen overlay raised above active game (initially covered={covered})");
                }
                w.gameFps=w.frames.Sample(game);w.ApplySample(game);w.Compact(true);Snap("game-counter");
                Check(w.ActivityText.Text==$"{game.ReportedFps} FPS" && w.Title.EndsWith(w.ActivityText.Text)
                    && w.Activity.IsVisible,"Game rate takes priority over repeated presents during downloads");
                w.gameFps=144;w.ApplySample(game with{ReportedPing=37});w.Compact(true);Snap("ping-game");
                Check(w.ActivityText.Text=="144 FPS" && w.PingLabel.IsVisible && w.PingLabel.Text=="37 мс"
                    && w.PingLabel.Foreground==Mint && w.PingLabel.FontSize<w.ActivityText.FontSize,
                    "Small green game ping alongside FPS");
                await w.GlassChecks(Check,Snap);
                w.sideX=1;w.ApplySample(game with{ReportedPing=91});w.Compact(true);Snap("ping-side");
                Check(w.SideActivity.IsVisible && w.SidePing.IsVisible && w.SidePing.Foreground==Gold,
                    "Amber side ping fits below FPS");
                w.sideX=0;S.ShowGameFps=false;w.ApplySample(game with{ReportedPing=137});w.Compact(true);Snap("ping-only");
                Check(w.ActivityText.Text=="" && w.PingLabel.IsVisible && w.PingLabel.Foreground is SolidColorBrush red && red.Color==Color.FromRgb(255,103,110),
                    "Red game ping works without frame capture");
                S.ShowGamePing=false;w.Compact(true);
                Check(w.PingLabel.Visibility==Collapsed,"Disable game latency independently");
                S.ShowGameFps=S.ShowGamePing=true;
                var area=new System.Drawing.Rectangle(-1920,20,1920,1080);
                Check(GameHud.Region(area,[.5,.1,.05,.025])==new System.Drawing.Rectangle(-960,128,96,27)
                    && GameHud.Region(area,[0,0,1,1]).IsEmpty,"HUD selection stays small and follows the client on a second monitor");
                w.gameFps=w.frames.Sample(idle);w.ApplySample(idle);w.Compact(true);
                Check(!w.GameGlass && w.GlassEnabled && w.snow.Playing && w.Crop.Background==GlassSurface.Base(1),
                    "Desktop glass and weather resume after leaving a game");
                Check(w.Title=="Прилив" && w.ActivityText.Text=="" && !w.PingLabel.IsVisible,"No game readout after switching away");
                await w.TransparencyChecks(Check,Snap);
                var download=idle with {Download=9.5,Mic=true};
                w.ApplySample(download);await Task.Delay(350);Snap("mic-download");
                Check(w.Island.ActualWidth==120 && w.snow.Playing && w.Sun.IsVisible,"Compact mic keeps falling snow during downloads");
                Check(w.Mic.Visibility==Visible && w.Cam.Visibility==Collapsed && w.ActivityText.Text=="","No transfer rate beside mic");
                w.ApplySample(download with {Camera=true});w.Compact(true);Snap("both");
                Check(w.Cam.Visibility==Visible && w.Mic.Visibility==Visible,"Simultaneous camera and microphone");
                Check(w.snow.Playing && w.snow.ActualWidth==w.Island.ActualWidth,"Snow spans both sensor icons");
                w.ApplySample(idle with{Camera=true});w.Compact(true);Snap("camera");
                Check(w.Mic.Visibility==Collapsed && w.Cam.Visibility==Visible && w.Activity.Width==0,"Only camera remains");
                w.ApplySample(idle);await Task.Delay(345);
                Check(w.Island.ActualWidth==120 && w.Cam.Visibility==Collapsed,"Contracts after activity");
                foreach(double rate in new[]{.02,9.5,172.8,0,9.5})
                {
                    w.ApplySample(idle with{Download=rate});
                    Check(w.ActivityText.Text=="" && w.snow.IsVisible && w.Island.Width==120 && w.Activity.Width==0,
                        "Network change leaves clock and snow untouched");
                }
                w.Expand(true);await w.WaitForReveal();
                Check(w.DownloadRate.IsVisible && w.DownloadRate.Text=="↓ 9,5 МБ/с","Download speed on expanded home");
                Check(w.PanelView.IsVisible && w.Island.ActualWidth==424,$"Expanded panel, width {w.Island.ActualWidth:F2}, visible {w.PanelView.IsVisible}");
                Snap("home-empty");
                w.OnMusic(new MediaInfo{Active=true,Title="Вечерний город",Artist="Фоновая музыка",Aumid="Плеер",Playing=true,Pos=78,Dur=221,PosAt=DateTime.Now});
                Snap("home");
                for(int i=1;i<=22;i++){w.Page(i);w.UpdateLayout();Snap("screen-"+i);Check(w.Pages.Content!=null,"View "+i);}
                w.OnMusic(new MediaInfo());
                S.Tint=false;w.SetTints();S.Minutes=5;w.Page(1);
                Check(w.TimerText=="05:00","Existing timer settings honored");
                var mm=w.minuteDrum!;var ss=w.secondDrum!;
                mm.Digit(0);mm.Digit(7);ss.Digit(3);ss.Digit(2);
                Check(w.TimerText=="07:32","Two-digit keyboard input");
                w.SelectSeconds(0);Check(w.TimerText=="00:01","Duration minimum");
                w.SelectSeconds(59);
                var wheel=new System.Windows.Input.MouseWheelEventArgs(System.Windows.Input.Mouse.PrimaryDevice,Environment.TickCount,120)
                    {RoutedEvent=System.Windows.Input.Mouse.PreviewMouseWheelEvent};
                ss.RaiseEvent(wheel);
                Check(wheel.Handled && w.TimerText=="01:00","Mouse wheel carries seconds over into minutes");
                w.SelectSeconds(3599);ss.MoveBy(1);Check(w.TimerText=="60:00","Hour displays as 60:00");
                ss.MoveBy(1);Check(w.TimerText=="60:00","Upper bound");
                await Task.Delay(430);Snap("timer-hour");
                ss.MoveBy(-1);Check(w.TimerText=="59:59","One second below one hour");
                w.SelectSeconds(5*60);await Task.Delay(420);
                w.SelectSeconds(MinuteDial.Position(.5));await Task.Delay(80);
                Check(!Motion || w.timerDial!.Sweep is >.083 and <.5,"Animated dial");
                await Task.Delay(350);
                ss.MoveBy(32);await Task.Delay(400);Snap("timer-mono");
                Check(w.TimerText=="30:32" && mm.Position==30 && ss.Position==32,"Dial and drums agree");
                w.ToggleTimer();Check(w.Running && w.Remaining==1832,"Timer start");
                ss.MoveBy(5);Check(w.DurationSeconds==1832,"Running timer locked");
                await Task.Delay(330);w.ToggleTimer();int frozen=w.paused;
                Check(!w.Running && frozen>1831000 && frozen<1832000,"Sub-second pause");
                var restored=System.Text.Json.JsonSerializer.Deserialize<AppSettings>(System.Text.Json.JsonSerializer.Serialize(S));
                Check(restored?.TimerSeconds==1832 && restored.PauseMilliseconds==frozen && restored.TimerUntil==null,"Paused selection survives settings roundtrip");
                await Task.Delay(160);Check(w.LeftMilliseconds==frozen,"Pause holds remaining time");
                w.ToggleTimer();Check(w.LeftMilliseconds<=frozen && w.LeftMilliseconds>frozen-100,"Resume without rounding up");
                w.ResetTimer();Check(w.TimerText=="30:32" && !w.timerBeat.IsEnabled,"Reset");
                w.SelectSeconds(3600);w.ToggleTimer();w.ClosePanel();w.Compact(true);Snap("compact-hour");
                Check(w.ActivityText.Text=="60:00" && w.MiniTimer.IsVisible && w.snow.Playing,"Compact hour and progress over snow");
                w.ResetTimer();int count=S.TimerCount;
                w.SelectSeconds(1);w.ToggleTimer();await Task.Delay(1300);
                Check(!w.Running && S.TimerCount==count+1 && w.Headline.Text=="Время вышло","One-second timer expires");
                w.TimerStep();Check(S.TimerCount==count+1,"One completion only");
                w.ClearToast();S.Tint=true;w.SetTints();w.Expand(true);await Task.Delay(422);
                w.OnMusic(new MediaInfo{Active=true,Title="Вечерний город",Artist="Музыка",Aumid="Плеер",Playing=true,Pos=78,Dur=221,PosAt=DateTime.Now});
                w.Page(0);w.ClosePanel();w.Compact(true);Snap("paused-media");
                Check(w.snow.Playing && w.Beat.IsVisible,"Snow remains behind music playback");
                w.Toast("Прилив","Тест уведомления","Содержимое скрыто");
                await Task.Delay(375);Snap("notice");
                Check(w.Notice.IsVisible,"Toast shown");
                Check(w.snow.Playing && w.snow.RenderSize==w.Crop.RenderSize,"Notice keeps a full-width snow background");
                w.ClearToast();await Task.Delay(340);Check(w.Capsule.IsVisible,"Toast dismissed");
                w.OnMusic(new MediaInfo());
                await w.VerifyTelegram(Check,Snap);
                var handy=CaptureStatus.Empty with{Mic=true,Microphones=["Handy"], ActiveMuted=false};
                var beforeHandy=w.snow.SnowTime;
                w.ApplyCapture(handy);await Task.Delay(345);Snap("handy");
                Check(w.ActivityText.Text=="Handy" && w.Mic.IsVisible && w.CrossMic.Visibility==Collapsed,"Named Handy session");
                Check(w.snow.Playing && w.snow.SnowTime>beforeHandy && w.snow.ActualWidth==w.Island.ActualWidth,
                    "Handy uses the same moving snow across the wider capsule");
                w.Expand(true);await w.WaitForReveal();Snap("handy-home");
                Check(w.SensorCard.IsVisible && w.SensorName.Text=="Handy","Owner on expanded home");
                S.Snow=false;w.DisplaySnow();Check(!w.snow.Playing && !w.snow.IsVisible,"Disable snow on expanded home");
                S.Snow=true;w.DisplaySnow();Check(w.snow.Playing,"Re-enable snow while the mic stays active");
                w.OnMusic(new MediaInfo{Active=true,Title="Вечерний город",Artist="Музыка",Aumid="Плеер",Playing=true,Pos=78,Dur=221,PosAt=DateTime.Now});
                Snap("handy-music");
                w.Page(10);Snap("devices");w.Page(20);Snap("mic-options");
                w.ClosePanel();w.OnMusic(new MediaInfo());await Task.Delay(345);
                w.ApplyCapture(CaptureStatus.Empty with{RecentMic="Handy",MicStopped=DateTime.Now});
                Check(w.Mic.Visibility==Collapsed && w.ActivityText.Text=="Handy" && w.ActivityIcon.Text=="✓","Stopped, no false live indicator");
                w.ApplyCapture(CaptureStatus.Empty);w.Compact(true);
                await w.DictationChecks(Check,Snap);
                w.ShowClip(new("Скопировано","Встречаемся в 19:30 у входа",null,"Заметки",false,false));
                await Task.Delay(375);Snap("text");
                Check(w.PeekText.Text.StartsWith("Встречаемся") && w.Island.ActualHeight==34 && w.Island.ActualWidth<=232 && w.Headline.Text=="","Single-line text preview, no label");
                var image=new BitmapImage(new Uri("pack://application:,,,/assets/coast.png"));
                w.ShowClip(new("Снимок экрана","1920 × 1080 пикс.  ·  624 КБ",image,"Ножницы",true,true));
                await Task.Delay(315);Snap("screenshot");
                Check(w.PeekTile.IsVisible && w.PeekText.Text.Contains("1920") && w.Island.ActualHeight==34,"Image preview and size");
                Check(w.snow.Playing && w.snow.ActualWidth==w.Island.ActualWidth,"Image preview retains snow");
                w.ClearClip();Check(w.PeekTile.Background==null && w.PeekText.Text=="","No retained clipboard text or bitmap");
                S.PrivateClipboard=true;w.ShowClip(new("Скопировано","TEST",null,"Тест",false,false));
                Check(w.PeekText.Text=="••••","Clipboard privacy");w.ClearToast();
                S.PrivateClipboard=false;w.ShowClip(new("Скопировано",new string('Я',130),null,"",false,false));await Task.Delay(298);Snap("long-copy");
                Check(w.Island.ActualWidth<=232 && w.Island.ActualHeight==34,"Long text stays small");w.ClearToast();
                w.hidden=true;w.Toast("Таймер","Первый",important:true);w.Toast("Событие","Второй","","\uEA8F");
                w.hidden=false;w.PumpBanners();Check(w.Headline.Text=="Первый","Queued timer survives fullscreen");
                w.ClearToast();Check(w.Headline.Text=="Новое уведомление","Queued private alert follows timer");w.ClearToast();
                Check(Magnet(.01,.02,1700,900)==(0,0) && Magnet(.99,.97,1700,900)==(1,1) && Magnet(.78,.32,1700,900)==(.78,.32),"Corner and free docking");
                w.Compact(true);w.sideX=-1;w.sideY=-1;w.RoundEdges();Snap("corner");
                Check(w.Island.CornerRadius.TopLeft==0 && w.Island.CornerRadius.BottomRight==17,"Corner morph");
                w.sideX=w.sideY=0;w.RoundEdges();
                w.Expand(false);await w.WaitForReveal(.35);w.ClosePanel();await w.WaitForReveal(.35);w.Expand(true);await w.WaitForReveal();
                Check(w.PanelView.IsVisible && w.PanelView.Opacity==1 && w.Island.ActualWidth==424,"Reverse open mid-transition");
                w.OnMusic(new MediaInfo{Active=true,Title="Вечерний город",Artist="Музыка",Aumid="Плеер",Playing=true,Pos=78,Dur=221,PosAt=DateTime.Now});
                w.Expand(true);await Task.Delay(420);Snap("player-background");
                foreach(int value in new[]{0,2,1}){S.Scale=value;w.Shape(Form.Open,424,352,true);w.UpdateLayout();Check(Math.Abs(w.Island.ActualWidth-424*w.Scale)<1,"Scale "+value);}
                await w.WidgetProof(Check,Snap,dir);
                await w.MicroChecks(Check);
                w.AtmosphereChecks(Check,Snap,dir);
                w.WeatherRevealProof(Check,Snap);
            }
            w.Finish();w.Close();
            File.WriteAllLines(target,log);return 0;
        }
        catch(Exception ex){log.Add(ex.ToString());File.WriteAllLines(target,log);return 1;}
    }
}
