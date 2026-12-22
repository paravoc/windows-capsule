using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using DynamicIsland.Core;

namespace DynamicIsland.UI;

public partial class TopWindow
{
    DateTime calendarDate=DateTime.Today;
    static DateTime MonthStart(DateTime d)=>new(d.Year,d.Month,1);
    static DateTime FirstCell(DateTime d)
    {
        var first=MonthStart(d);
        return first.AddDays(-((int)first.DayOfWeek+6)%7);
    }

    void CalendarPage(StackPanel page)
    {
        var selected=calendarDate.Date;
        var today=DateTime.Today;
        void Select(DateTime day){calendarDate=day;Page(17);}
        var month=T(selected.ToString("MMMM yyyy"),15,true);
        PullFrom(month,CalendarPart);
        month.Width=121;month.TextAlignment=TextAlignment.Center;
        var prev=Icon("\uE76B","Предыдущий месяц",()=>Select(selected.AddMonths(-1)),29);
        var next=Icon("\uE76C","Следующий месяц",()=>Select(selected.AddMonths(1)),29);
        prev.IsEnabled=selected.Year>2;next.IsEnabled=selected.Year<9998;
        var todayButton=B("Сегодня",()=>Select(today),83,font:11);
        todayButton.Foreground=Blue;todayButton.Height=25;
        var bar=Pair(Row(prev,month,next),todayButton);
        bar.Margin=new(9,0,3,7);
        page.Children.Add(bar);
        var due=NoteBook.List(S).Where(n=>n.RemindAt!=null && n.Text.Trim().Length!=0)
            .OrderBy(n=>n.RemindAt).ToLookup(n=>n.RemindAt!.Value.Date);
        var grid=new UniformGrid{Columns=7,Rows=7};
        foreach(string name in new[]{"Пн","Вт","Ср","Чт","Пт","Сб","Вс"})
        {
            var day=T(name,11,false,name is "Сб" or "Вс"?Pink:Gray);
            day.TextAlignment=TextAlignment.Center;grid.Children.Add(day);
        }
        var first=FirstCell(selected);
        for(int i=0;i<42;i++)
        {
            var date=first.AddDays(i);
            var active=date==selected;
            var marked=due.Contains(date) || S.Reminder?.Date==date;
            var tile=B("",()=>Select(date),tip:date.ToString("D"));
            tile.Height=25;tile.Margin=new(1);tile.Padding=new(0);
            tile.Background=active?Blue:date==today?Paint("#233344"):Brushes.Transparent;
            var color=active?Brushes.Black:date.Month!=selected.Month?Paint("#686875"):
                date==today?Blue:date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday?Pink:Brushes.White;
            var day=T(date.Day.ToString(),11.5,active || today==date,color);
            day.TextAlignment=TextAlignment.Center;
            var cell=new Grid{Height=25,Children={day}};
            if(marked)cell.Children.Add(new Border{CornerRadius=new(2),Width=4,Height=3,
                VerticalAlignment=VerticalAlignment.Bottom,Background=active?Brushes.Black:Gold,Margin=new(0,0,0,1)});
            tile.Content=cell;
            System.Windows.Automation.AutomationProperties.SetName(tile,date.ToString("D")+(marked?", напоминание":""));
            grid.Children.Add(tile);
        }

        var agenda=new StackPanel();
        var caption=T(selected.ToString("d MMMM"),14,true);
        caption.Margin=new(4,5,0,4);agenda.Children.Add(caption);
        if(S.Reminder is {} reminder && reminder.Date==selected)
            agenda.Children.Add(PullButton(NoteRow(T(reminder.ToString("HH:mm")+"  "+S.ReminderText,11,false,Mint),()=>Page(13),"Напоминание"),ReminderPart));
        foreach(var note in due[selected])
        {
            var lines=new StackPanel();
            lines.Children.Add(T(note.RemindAt!.Value.ToString("HH:mm"),11,true,Gold));
            lines.Children.Add(T(note.Title,12));
            var item=NoteRow(lines,()=>OpenNote(note),note.Title);
            PullFrom(item,NotePart(note));
            item.Height=40;item.ToolTip=note.Title;
            agenda.Children.Add(item);
        }
        if(agenda.Children.Count==1)
        {
            var vacant=T("Нет напоминаний",11,false,Gray);vacant.Margin=new(4,4,0,0);
            agenda.Children.Add(vacant);
        }
        var right=Lines(0,73);
        InRow(right,new ScrollViewer{Content=agenda,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled},1);
        var proposed=selected==today?DateTime.Now.AddHours(1):selected.AddHours(9);
        if(proposed.Date>selected)proposed=selected.AddDays(1).AddMinutes(-1);
        var clock=Entry(proposed.ToString("HH:mm"),"Время напоминания");
        clock.HorizontalContentAlignment=HorizontalAlignment.Center;clock.FontFamily=new("Consolas");clock.MaxLength=5;
        clock.GotFocus+=(_,_)=>Pin(true);
        var line=Box(clock,27);line.Background=Paint("#26262C");line.Width=114;
        void Add()
        {
            if(!TimeOnly.TryParseExact(clock.Text.Trim(),["H:mm","HH:mm"],CultureInfo.InvariantCulture,
                DateTimeStyles.None,out var time) || selected+time.ToTimeSpan()<=DateTime.Now)
            {
                Footer.Text="Выбери будущее время в формате ЧЧ:ММ";
                clock.Focus();clock.SelectAll();return;
            }
            OpenNote(new IslandNote{RemindAt=selected+time.ToTimeSpan()});
        }
        clock.KeyDown+=(_,e)=>{if(e.Key==Key.Enter){e.Handled=true;Add();}};
        var add=GoldButton("+  Заметка",Add,114);add.Height=27;
        clock.IsEnabled=add.IsEnabled=selected>=today;
        InRow(right,new StackPanel{Children={line,add}},2);
        var agendaCard=Box(right,207,6);agendaCard.Width=143;agendaCard.Margin=new(7,2,0,2);
        page.Children.Add(Pair(Box(grid,207,5),agendaCard));
        var hint=T("Выбери день и время, затем запиши напоминание",11,false,Gray);
        hint.Margin=new(5,5,0,0);
        page.Children.Add(hint);
        refresh=()=>{if(today!=DateTime.Today || due[selected].Any(x=>x.RemindAt?.Date!=selected))Page(17);};
    }
}
