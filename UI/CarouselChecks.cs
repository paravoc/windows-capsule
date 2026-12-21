using DynamicIsland.Core;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DynamicIsland.UI;

public partial class TopWindow
{
    async Task CarouselProof(string dir,Action<bool,string> check,Action<string> snap)
    {
        bool Scroll(int delta,UIElement? target=null)
        {
            var e=new MouseWheelEventArgs(Mouse.PrimaryDevice,Environment.TickCount,delta)
                {RoutedEvent=Mouse.PreviewMouseWheelEvent};
            (target??ActivityText).RaiseEvent(e);
            return e.Handled;
        }
        S.Tint=S.Animate=true;
        SetTints();
        ClosePanel();
        Compact(true);
        check(!pinBeat.IsEnabled && !Scroll(-120),"One pin stays fixed and leaves the wheel alone");
        S.Notes.Clear();
        var now=DateTime.Now;
        var a=new IslandNote{Text="Забрать заказ",Updated=now,Pinned=true};
        var b=new IslandNote{Text="Тренировка в 19:00",Updated=now.AddDays(-1),Pinned=true};
        var c=new IslandNote{Text="Книги",Updated=now.AddDays(-2),Pinned=true};
        S.Notes.AddRange([b,c,a,new(){Text="Личное"},new(){Text="Архив",Archived=true,Pinned=true},new(){Text="   ",Pinned=true}]);
        RefreshNotes();Compact(true);snap("cycle-start");
        double width=Island.ActualWidth;
        check(pins.SequenceEqual([a,b,c]) && pinBeat.IsEnabled && pinBeat.Interval.TotalSeconds==6 &&
            ActivityText.Text==a.Title && width<=232,"Auto-cycle includes only pinned active nonblank notes");
        // Let the real six-second timer fire, then check the rendered transition.
        var tick=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void FirstTick(object? sender,EventArgs e){pinBeat.Tick-=FirstTick;tick.SetResult();}
        pinBeat.Tick+=FirstTick;
        await tick.Task;
        check(compactNote==b && ActivityText.Text==b.Title && pinBeat.IsEnabled,"Automatic title advance");
        if(Motion)
        {
            await Task.Delay(95);snap("cycle-early");
            double y=ActivityText.RenderTransform.Value.OffsetY;
            await Task.Delay(65);snap("cycle-middle");
            check(snow.Playing && snow.ActualWidth==width,"Snow stays visible while pinned notes change");
            check(y>0 && ActivityText.RenderTransform.Value.OffsetY<y && OutgoingTitle.RenderTransform.Value.OffsetY<0
                && OutgoingTitle.Text==a.Title && ActivityText.Opacity>0 && ActivityText.Opacity<1,
                "Outgoing and incoming titles slide and fade in the same direction");
            await Task.Delay(85);snap("cycle-late");
            await Task.Delay(165);
        }
        snap("cycle-end");
        check(!OutgoingTitle.IsVisible && ActivityText.Opacity==1 && Island.ActualWidth==width,
            "Title transition settles without moving the clock");
        HoverAt(false,false);
        check(form==Form.Compact && Scroll(-120,ClockArea) && compactNote==c && ActivityText.Text==c.Title &&
            pinBeat.Interval.TotalSeconds==12,"Wheel down anywhere advances and delays auto-rotation");
        await Task.Delay(300);snap("cycle-short");
        check(Island.ActualWidth==width && form==Form.Compact,"Short titles keep the same envelope");
        check(Scroll(-120) && compactNote==a && Scroll(120) && compactNote==c,
            "Wheel wraps in both directions even mid-transition");
        check(Scroll(-60) && compactNote==c && Scroll(-60) && compactNote==a && Scroll(-240) && compactNote==c,
            "High resolution wheel and multiple notches");
        await Task.Delay(290);
        check(!OutgoingTitle.IsVisible && ActivityText.Text==c.Title && ActivityText.Opacity==1,
            "Fast scroll settles on the requested pin");
        RefreshNotes();Compact();
        check(compactNote==c && ActivityText.Text==c.Title,"Refreshing data keeps the selected pin");
        fromNote=true;fromWatch=false;OpenStripItem();
        check(editing==c && !pinBeat.IsEnabled && !Scroll(-120,noteEditor),"Click opens current pin and editor retains wheel input");
        ClosePanel();Compact(true);
        Scroll(-120);
        ApplyCapture(CaptureStatus.Empty with{Mic=true,Microphones=["Handy"]});
        check(ActivityText.Text=="Handy" && !OutgoingTitle.IsVisible && ActivityText.Opacity==1 && !pinBeat.IsEnabled &&
            !Scroll(-120),"Microphone interrupts the roll cleanly");
        ApplyCapture(CaptureStatus.Empty);Compact(true);
        check(ActivityText.Text==a.Title && pinBeat.IsEnabled,"Carousel resumes on return");
        Toast("Тест","Сообщение");
        check(!pinBeat.IsEnabled && !Scroll(-120,Notice),"Alerts own the island during a cycle");
        ClearToast();Compact(true);
        if(Motion)
        {
            // Record the actual control in both directions. Keep unrelated windows out of the recording.
            var frames=new List<(BitmapSource frame,int at)>();
            var clock=System.Diagnostics.Stopwatch.StartNew();
            var background=Paint("#222833");
            void Record()
            {
                UpdateLayout();
                var scene=new DrawingVisual();
                using(var dc=scene.RenderOpen())
                {
                    dc.DrawRectangle(background,null,new Rect(0,0,268,62));
                    dc.DrawRectangle(new VisualBrush(Island),null,new Rect((268-width)/2,14,width,34));
                }
                var image=new RenderTargetBitmap(402,93,144,144,PixelFormats.Pbgra32);
                image.Render(scene);image.Freeze();
                frames.Add((image,(int)clock.ElapsedMilliseconds));
            }
            Record();
            foreach(int delta in new[]{0,-120,120,120})
            {
                await Task.Delay(850);
                if(delta==0)StepPin(1,false);else Scroll(delta);
                long end=clock.ElapsedMilliseconds+(delta==0?385:270);
                do {await Task.Delay(12);Record();}while(clock.ElapsedMilliseconds<end);
            }
            SaveFrames(Directory.CreateDirectory(Path.Combine(dir,"pins")).FullName,frames);
            check(compactNote==a && !OutgoingTitle.IsVisible && Island.ActualWidth==width,
                "Rendered loop with forward and reverse transitions keeps compact width");
        }
        S.Animate=false;
        check(Scroll(120) && ActivityText.Text==c.Title && !OutgoingTitle.IsVisible &&
            ActivityText.RenderTransform.Value.IsIdentity,"Reduced motion keeps wheel navigation");
        ToggleNotePin(b);
        check(compactNote==c && pins.Length==2,"Removing another pin keeps the current one");
        ToggleNotePin(c);
        check(compactNote==a && !pinBeat.IsEnabled && !Scroll(-120),"Removing current pin falls back to remaining title");
        S.Animate=true;ToggleNotePin(b);ToggleWatch();Compact(true);
        check(!CanBrowsePins && !pinBeat.IsEnabled && !Scroll(-120,WatchReading),"Stopwatch suspends the carousel");
        fromNote=false;fromWatch=true;OpenStripItem();
        check(tab==14 && stopwatch.IsRunning,"Clicking elapsed time reopens the running stopwatch");
        ResetWatch();ClosePanel();Compact(true);
    }
}
