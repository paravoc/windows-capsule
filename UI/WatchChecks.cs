using DynamicIsland.Core;
using System.Windows;
using System.Windows.Controls;

namespace DynamicIsland.UI;

public partial class TopWindow
{
    async Task WatchProof(Action<bool,string> check,Action<string> snap)
    {
        StackPanel Screen()=>(StackPanel)((ScrollViewer)Pages.Content).Content;
        TextBlock Digits()=>((StackPanel)Screen().Children.OfType<Border>().Single().Child)
            .Children.OfType<TextBlock>().Single();
        Button Control(string caption)=>Screen().Children.OfType<StackPanel>()
            .SelectMany(row=>row.Children.OfType<Button>()).Single(b=>Equals(b.Content,caption));
        void Click(string caption)
        {
            UpdateLayout();
            var button=Control(caption);
            if(!button.IsVisible || !button.IsEnabled)throw new Exception("Unavailable stopwatch action "+caption);
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }

        var longRun=new TimeSpan(1,2,3,4,500);
        check(FormatWatch(TimeSpan.FromMilliseconds(3599999),true)=="59:59.9"
            && FormatWatch(TimeSpan.FromHours(1),true)=="01:00:00"
            && FormatWatch(longRun,true)=="26:03:04" && FormatWatch(longRun,false)=="26:03:04.5",
            "Stopwatch preserves total hours and switches format at one hour");
        Expand(true,1);
        Click("Секундомер");
        check(tab==14 && Digits().Text=="00:00:00.0" && !Control("Сброс").IsEnabled,"Stopwatch opens from timer");
        Click("Старт");
        await Task.Delay(425);
        check(stopwatch.IsRunning && watchBeat.IsEnabled && Digits().Text!="00:00:00.0" && Control("Пауза").IsEnabled,
            "Start advances the expanded stopwatch independently of system polling");
        ClosePanel();
        await Task.Delay(360);
        snap("watch-compact");
        var first=WatchReading.Text;
        check(WatchChip.IsVisible && WatchGlyph.IsVisible && WatchReading.IsVisible && first.Length==7
            && WatchChip.ActualWidth>=WatchReading.ActualWidth+WatchGlyph.ActualWidth,
            "Running stopwatch fits the compact island");
        await Task.Delay(275);
        check(WatchReading.Text!=first,"Compact tenths advance without another layout or system sample");

        SelectSeconds(300);ToggleTimer();Compact(true);
        snap("watch-timer");
        check(WatchChip.IsVisible && lastMode=="time" && MiniTimer.IsVisible && Running && stopwatch.IsRunning,
            "Countdown and stopwatch appear together");
        ResetTimer();
        ApplyCapture(CaptureStatus.Empty with{Mic=true,Microphones=["Handy"]});
        Compact(true);snap("watch-mic");
        check(WatchChip.IsVisible && Mic.IsVisible && ActivityText.Text=="Handy",
            "Microphone and app name remain visible beside stopwatch");
        ApplyCapture(CaptureStatus.Empty);

        Expand(true,14);
        await Task.Delay(405);
        snap("watch-page");
        Click("Пауза");
        var frozen=stopwatch.Elapsed;
        check(!stopwatch.IsRunning && !watchBeat.IsEnabled && Digits().Text==FormatWatch(frozen,false),
            "Pause freezes the precise reading and stops repainting");
        ClosePanel();Compact(true);
        await Task.Delay(240);
        check(stopwatch.Elapsed==frozen && !WatchChip.IsVisible && lastMode=="note" && ActivityText.Text==compactNote?.Title,
            "Paused stopwatch yields to pinned notes");
        Expand(true,14);
        Click("Продолжить");
        await Task.Delay(265);
        check(stopwatch.IsRunning && watchBeat.IsEnabled && stopwatch.Elapsed>frozen,"Resume continues the same measurement");
        Click("Сброс");
        check(!watchBeat.IsEnabled && !stopwatch.IsRunning && stopwatch.Elapsed==TimeSpan.Zero
            && Digits().Text=="00:00:00.0" && Control("Старт").IsEnabled,"Reset clears the running stopwatch");
        ClosePanel();Compact(true);
        check(!WatchChip.IsVisible && lastMode=="note","Reset restores compact notes");
    }
}
