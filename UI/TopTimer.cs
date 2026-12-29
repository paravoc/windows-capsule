using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using static System.Windows.Visibility;

namespace DynamicIsland.UI;

public partial class TopWindow
{
    readonly DispatcherTimer timerBeat=Every(1000);
    TimerDrum? minuteDrum,secondDrum;
    MinuteDial? timerDial;
    bool Running=>S.TimerUntil.HasValue;
    int paused=>Math.Clamp(S.PauseMilliseconds,0,3600000);
    int DurationSeconds=>Math.Clamp(S.TimerSeconds??Math.Clamp(S.Minutes,1,60)*60,1,3600);
    int LeftMilliseconds=>Running?(int)Math.Clamp(Math.Ceiling((S.TimerUntil!.Value-DateTime.Now).TotalMilliseconds),0,3600000):
        paused>0?paused:DurationSeconds*1000;
    int Remaining=>(LeftMilliseconds+999)/1000;
    static string FormatDuration(int seconds)=>$"{seconds/60:00}:{seconds%60:00}";
    string TimerText=>FormatDuration(Remaining);
    void ArmTimer()
    {
        timerBeat.Stop();
        if(!Running || closed)return;
        // Align with the next change of the displayed second, independently of hardware polling.
        int left=LeftMilliseconds;
        timerBeat.Interval=TimeSpan.FromMilliseconds(left==0?1:(left-1)%1000+1);
        timerBeat.Start();
    }
    void TimerStep()
    {
        timerBeat.Stop();
        if(closed || !Running)return;
        if(S.TimerUntil<=DateTime.Now)
        {
            S.TimerUntil=null;S.PauseMilliseconds=0;S.TimerCount++;Change();
            var previous=currentBanner;
            Toast("Таймер","Время вышло","Можно сделать перерыв","\uE916",6500,true);
            if(currentBanner!=null && !ReferenceEquals(currentBanner,previous))TimerPop();
        }
        ArmTimer();Compact();if(tab==1)UpdatePage();
    }
    void ToggleTimer()
    {
        if(Running)
        {
            int left=LeftMilliseconds;
            if(left==0){TimerStep();return;}
            S.PauseMilliseconds=left;S.TimerUntil=null;
        }
        else
        {
            int left=LeftMilliseconds;
            S.TimerUntil=DateTime.Now.AddMilliseconds(left);S.PauseMilliseconds=0;
        }
        AfterTimerChange();
    }
    void AfterTimerChange()
    {
        Change();ArmTimer();Compact();if(tab==1)UpdatePage();
        RefreshPart(TimerPart);
    }
    void ResetTimer()
    {
        S.TimerUntil=null;S.PauseMilliseconds=0;
        AfterTimerChange();
    }
    void SelectSeconds(int seconds)
    {
        if(Running)return;
        seconds=Math.Clamp(seconds,1,3600);
        if(S.TimerSeconds==seconds && paused==0)return;
        S.TimerSeconds=seconds;S.PauseMilliseconds=0;
        Change();if(tab==1)UpdatePage();
    }
    int typedOther;
    void SetComponent(bool minutes,int value,bool pair)
    {
        if(!pair)typedOther=minutes?Remaining%60:Remaining/60*60;
        SelectSeconds((minutes?60*value:value)+typedOther);
    }
    void BuildTimer(StackPanel panel)
    {
        var accent=S.Tint?Amber:Paint("#EFF3FA");
        var dark=Paint("#1C1C1F");
        var area=new Grid{Width=362,Height=148,Margin=new(0,3,0,4)};
        var dial=timerDial=new MinuteDial(accent,SelectSeconds){HorizontalAlignment=HorizontalAlignment.Left};
        var center=new StackPanel{HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Center,Width=144,IsHitTestVisible=false};
        var bell=T("\uEA8F",13,false,accent);
        bell.FontFamily=Symbols;bell.HorizontalAlignment=HorizontalAlignment.Center;bell.Margin=new(0,0,0,4);
        var endAt=T("",16,true);endAt.HorizontalAlignment=HorizontalAlignment.Center;
        endAt.FontFamily=new("Consolas");
        center.Children.Add(bell);center.Children.Add(endAt);
        area.Children.Add(dial);area.Children.Add(center);
        var drums=new Grid{Width=194,Height=142,HorizontalAlignment=HorizontalAlignment.Right};
        var selection=new Border{CornerRadius=new(15),Height=48,Background=dark};
        drums.Children.Add(selection);
        var mm=minuteDrum=new TimerDrum(true,accent,n=>SelectSeconds(Remaining+60*n),(n,pair)=>SetComponent(true,n,pair),ToggleTimer);
        var ss=secondDrum=new TimerDrum(false,accent,n=>SelectSeconds(Remaining+n),(n,pair)=>SetComponent(false,n,pair),ToggleTimer);
        var divider=new Border{Width=1,Height=24,Background=Paint("#46464A"),VerticalAlignment=VerticalAlignment.Center};
        drums.Children.Add(Row(mm,divider,ss));
        area.Children.Add(drums);
        var toggle=B("",ToggleTimer,202);
        toggle.Height=35;toggle.FontSize=13;
        var reset=B("Сбросить",ResetTimer,150);reset.Height=35;
        var presets=Row();
        var quick=new List<(int seconds,Button button)>();
        foreach(int m in new[]{1,5,15,25,45,60})
        {
            var button=B(m+" мин",()=>SelectSeconds(m*60),56,null,11.5);
            button.Padding=new(1,0,1,0);button.Height=27;
            quick.Add((m*60,button));presets.Children.Add(button);
        }
        presets.Margin=new(0,0,0,5);
        var timerTab=Primary("Таймер",()=>Page(1),124);
        var watchTab=B("Секундомер",()=>Page(14),124);
        PullFrom(timerTab,TimerPart);
        PullFrom(toggle,TimerPart);
        PullFrom(watchTab,WatchPart);
        var pages=Row(timerTab,watchTab);
        panel.Children.Add(pages);panel.Children.Add(area);panel.Children.Add(presets);
        panel.Children.Add(Row(toggle,reset));
        Footer.Text="Колёсико, перетаскивание или ввод цифр";
        bool first=true,wasRunning=false;
        refresh=()=>{
            int seconds=Remaining;
            bool edit=!Running;
            if(first || wasRunning!=Running)
            {
                wasRunning=Running;
                mm.Editable=ss.Editable=dial.Editable=edit;
            }
            dial.Cursor=edit?Cursors.Hand:Cursors.Arrow;
            mm.ShowValue(seconds/60,Motion);ss.ShowValue(seconds%60,Motion);
            double fraction=Running || paused>0?LeftMilliseconds/(DurationSeconds*1000d):seconds/3600d;
            Tween(dial,MinuteDial.SweepProperty,Math.Clamp(fraction,0,1),dial.IsMouseCaptured?98:345,first || !Motion);
            first=false;
            bell.Text=paused>0?"\uE769":"\uEA8F";
            endAt.Text=paused>0?"Пауза":(S.TimerUntil??DateTime.Now.AddSeconds(seconds)).ToString("HH:mm:ss");
            toggle.Content=Running?"Пауза":paused>0?"Продолжить":"Начать";
            toggle.Background=Running?dark:accent;toggle.Foreground=Running?accent:Brushes.Black;
            foreach(var (duration,button) in quick)
            {
                bool on=duration==DurationSeconds && paused==0;
                button.IsEnabled=edit;
                button.Background=on?accent:dark;
                button.Foreground=on?Brushes.Black:Gray;
            }
            Footer.Text=Running?"До сигнала   ·   "+FormatDuration(seconds):"Колёсико, перетаскивание или ввод цифр";
        };
    }
}
