using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace DynamicIsland.UI;

public partial class TopWindow
{
    readonly DispatcherTimer watchBeat=Every(100);
    string WatchText=>FormatWatch(stopwatch.Elapsed,true);

    double DisplayWatch(bool show,bool snap)
    {
        WatchChip.Visibility=show?Visibility.Visible:Visibility.Collapsed;
        if(!show)return 0;
        WatchReading.Foreground=S.Tint?Amber:Brushes.White;
        WatchReading.Text=WatchText;
        // Every digit has the same width, including when the timer runs alongside.
        double width=34+WatchReading.Text.Length*7.5;
        Tween(WatchChip,WidthProperty,width,262,snap);
        return width;
    }

    static string FormatWatch(TimeSpan elapsed,bool compact)
    {
        long hours=elapsed.Ticks/TimeSpan.TicksPerHour;
        if(compact && hours==0)return elapsed.ToString(@"mm\:ss\.f");
        return compact?$"{hours:00}:{elapsed.Minutes:00}:{elapsed.Seconds:00}":
            $"{hours:00}:{elapsed.Minutes:00}:{elapsed.Seconds:00}.{elapsed.Milliseconds/100}";
    }

    void ToggleWatch()
    {
        if(stopwatch.IsRunning)stopwatch.Stop();
        else stopwatch.Start();
        AfterWatchChange();
    }

    void ResetWatch()
    {
        stopwatch.Reset();
        AfterWatchChange();
    }

    void AfterWatchChange()
    {
        watchBeat.Stop();
        if(stopwatch.IsRunning)ArmWatch();
        RefreshPart(WatchPart);
        Compact();
        if(tab==14)UpdatePage();
    }

    // Sample elapsed time at digit boundaries. A busy dispatcher must not slow the stopwatch.
    void ArmWatch()
    {
        watchBeat.Interval=TimeSpan.FromMilliseconds(100-stopwatch.ElapsedMilliseconds%100);
        watchBeat.Start();
    }

    void WatchStep(object? sender,EventArgs e)
    {
        watchBeat.Stop();
        if(closed || !stopwatch.IsRunning)return;
        RefreshPart(WatchPart);
        if(!hidden && form==Form.Compact && WatchChip.Visibility==Visibility.Visible)
        {
            var value=WatchText;
            if(WatchReading.Text.Length!=value.Length)Compact();
            else if(WatchReading.Text!=value)WatchReading.Text=value;
        }
        else if(form==Form.Open && tab==14)UpdatePage();
        ArmWatch();
    }

    void BuildStopwatch(StackPanel panel)
    {
        var accent=S.Tint?Amber:Brushes.White;
        var dark=Paint("#1C1C1F");
        var digits=T("",49,true);
        digits.FontFamily=new("Consolas");
        digits.HorizontalAlignment=HorizontalAlignment.Center;
        var scale=Row();
        scale.Margin=new(0,12,0,0);
        var dim=Paint("#515156");
        for(int i=0;i<60;i++)
            scale.Children.Add(new Border{Width=2,Height=i%5==0?16:8,CornerRadius=new(1),
                Margin=new(1,0,2,0),VerticalAlignment=VerticalAlignment.Center,Background=dim});
        var face=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
        face.Children.Add(digits);
        face.Children.Add(scale);
        var card=Box(face,162);
        card.Margin=new(8);
        var toggle=B("",ToggleWatch,202,null,13);
        var reset=B("Сброс",ResetWatch,150);
        toggle.Height=reset.Height=35;
        var timerTab=B("Таймер",()=>Page(1),124);
        var watchTab=Primary("Секундомер",()=>Page(14),124);
        PullFrom(timerTab,TimerPart);
        PullFrom(watchTab,WatchPart);
        PullFrom(card,WatchPart);
        PullFrom(toggle,WatchPart);
        panel.Children.Add(Row(timerTab,watchTab));
        panel.Children.Add(card);
        panel.Children.Add(Row(toggle,reset));
        int previous=-1;
        refresh=()=>{
            var elapsed=stopwatch.Elapsed;
            bool running=stopwatch.IsRunning;
            digits.Text=FormatWatch(elapsed,false);
            digits.FontSize=digits.Text.Length<=12?49:560d/digits.Text.Length;
            if(previous!=elapsed.Seconds)
            {
                previous=elapsed.Seconds;
                for(int i=0;i<60;i++)
                    ((Border)scale.Children[i]).Background=i<previous?accent:dim;
            }
            toggle.Content=running?"Пауза":elapsed>TimeSpan.Zero?"Продолжить":"Старт";
            toggle.Background=running?dark:accent;
            toggle.Foreground=running?accent:Brushes.Black;
            reset.IsEnabled=running || elapsed>TimeSpan.Zero;
        };
    }
}
