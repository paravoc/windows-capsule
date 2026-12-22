using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DynamicIsland.Core;
using static System.Windows.Visibility;

namespace DynamicIsland.UI;

public partial class TopWindow
{
    void OpenNote(IslandNote note)
    {
        if(moving || closed)return;
        if(tab!=5 || form!=Form.Open)Expand(true,5);
        LeaveNotes();Pin(true);
        editing=note;
        if(!note.Archived && !S.Notes.Contains(note)){archiveOpen=false;noteQuery="";}
        var page=Lines(38,42);
        var back=Icon("\uE72B",note.Archived?"В архив":"Все заметки",ListNotes,31,15);
        back.Foreground=NoteInk;
        var title=T(note.Archived?"Архив":S.Notes.Contains(note)?"Заметка":"Новая заметка",14,true);
        title.Margin=new Thickness(4,0,9,0);
        var saved=savedLabel=T("",11,false,Gray);
        var pin=editorPin=Icon("\uE718","Закрепить",()=>ToggleNotePin(note),34,15);
        pin.Visibility=note.Archived?Collapsed:Visible;
        var done=GoldButton("Готово",()=>{noteQuery="";ListNotes();},77);
        var heading=Row(back,title);
        heading.HorizontalAlignment=HorizontalAlignment.Left;
        var bar=Pair(Pair(heading,saved),Row(pin,done));
        saved.Margin=new Thickness(0,0,6,0);
        bar.Margin=new Thickness(0,0,0,5);
        page.Children.Add(bar);

        var editor=noteEditor=Entry(note.Text,"Текст заметки",true);
        editor.AcceptsTab=false;editor.IsReadOnly=note.Archived;
        editor.SelectionBrush=NoteInk;editor.SelectionOpacity=.32;
        editor.FontSize=14;editor.CaretBrush=NoteInk;
        editor.VerticalContentAlignment=VerticalAlignment.Top;
        editor.SpellCheck.IsEnabled=false;
        var hint=T("Первая строка станет заголовком",13,false,Gray);
        hint.VerticalAlignment=VerticalAlignment.Top;hint.Margin=new Thickness(2,1,0,0);
        hint.IsHitTestVisible=false;hint.Visibility=editor.Text.Length==0?Visible:Collapsed;
        var canvas=Box(new Grid{Children={editor,hint}},double.NaN,12);
        canvas.Padding=new Thickness(13,11,10,9);
        InRow(page,canvas,1);

        var alarm=editorAlarm=B("Напомнить",()=>ToggleAlarm(note),134);
        var copy=Icon("\uE8C8","Копировать",()=>{
            try
            {
                if(editor.Text.Length==0 || App.Checking)return;
                Clipboard.SetText(editor.SelectionLength>0?editor.SelectedText:editor.Text);
                Footer.Text="Текст скопирован";
            }
            catch(Exception){Footer.Text="Не удалось скопировать текст";}
        },34,15);
        var paste=Icon("\uE77F","Вставить текст",()=>{
            editor.Focus();
            try{if(!App.Checking)editor.Paste();}catch(Exception){Footer.Text="Не удалось вставить текст";}
        },34,15);
        var todo=Icon("\uE73A","Пункт списка · нажми ещё раз, чтобы отметить",()=>CheckLine(editor),34,16);
        todo.Foreground=NoteInk;
        var archive=B("В архив",()=>ArchiveNote(note),100,"Убрать из списка и отключить напоминание");
        if(note.Archived)
        {
            var erase=B("Удалить",()=>{},103);
            erase.Foreground=Paint("#FF857C");
            bool confirm=false;
            erase.Click+=(_,_)=>{
                if(!confirm)
                {
                    confirm=true;erase.Content="Удалить?";Footer.Text="Нажми ещё раз, чтобы удалить навсегда";
                    return;
                }
                S.Notes.Remove(note);NoteAction();ListNotes();
            };
            var restore=GoldButton("Восстановить",()=>ArchiveNote(note),144);
            InRow(page,Pair(Row(restore,copy),erase),2);
            Footer.Text="Восстанови заметку, чтобы изменить её";
        }
        else
        {
            InRow(page,Pair(Row(alarm,todo,copy,paste),archive),2);
            var overlay=alarmPanel=BuildNoteAlarm(note);overlay.Visibility=Collapsed;
            InRow(page,overlay,1);
            Footer.Text="Первая строка — заголовок     ·     Ctrl + Enter   готово";
        }
        void Changed()
        {
            hint.Visibility=editor.Text.Length==0?Visible:Collapsed;
            archive.IsEnabled=S.Notes.Contains(note);
            copy.IsEnabled=editor.Text.Length>0;
            UpdateEditorButtons();
        }
        editor.TextChanged+=(_,_)=>{
            if(note.Archived || editing!=note)return;
            note.Text=editor.Text;note.Updated=DateTime.Now;
            if(!S.Notes.Contains(note) && !string.IsNullOrWhiteSpace(note.Text))S.Notes.Add(note);
            if(S.Notes.Contains(note))
            {
                title.Text="Заметка";MarkNote();
                if(string.IsNullOrWhiteSpace(note.Text))
                {
                    note.Pinned=false;note.RemindAt=null;
                }
            }
            Changed();
        };
        editor.PreviewMouseLeftButtonDown+=(_,e)=>{
            if(!editor.IsReadOnly && ToggleCheckAt(editor,e.GetPosition(editor)))e.Handled=true;
        };
        editor.PreviewKeyDown+=(_,e)=>{
            if(e.Key==Key.Enter && Keyboard.Modifiers==ModifierKeys.None && !editor.IsReadOnly)
                e.Handled=ContinueList(editor);
        };
        Changed();ShowNotesView(page);
        if(!App.Checking)Dispatcher.BeginInvoke(()=>{
            if(noteEditor!=editor || form!=Form.Open)return;
            editor.Focus();editor.CaretIndex=editor.Text.Length;
        });
    }
    void UpdateEditorButtons()
    {
        if(editing is not { } note || editorPin==null || editorAlarm==null)return;
        editorPin.IsEnabled=editorAlarm.IsEnabled=!string.IsNullOrWhiteSpace(note.Text) && !note.Archived;
        editorPin.Foreground=note.Pinned?NoteInk:Gray;
        editorPin.Background=note.Pinned?NoteFill:Brushes.Transparent;
        editorPin.Content=note.Pinned?"\uE77A":"\uE718";
        editorPin.ToolTip=note.Pinned?"Открепить":"Закрепить на островке";
        editorAlarm.Content=note.RemindAt is DateTime due?DueTime(due):"Напомнить";
        editorAlarm.Foreground=note.RemindAt.HasValue?NoteInk:Brushes.White;
    }
    static bool ToggleCheckAt(TextBox box,Point point)
    {
        int at=box.GetCharacterIndexFromPoint(point,false);
        if(at<0 || at>=box.Text.Length || box.Text[at] is not ('☐' or '☑'))return false;
        if(at+1>=box.Text.Length || box.Text[at+1]!=' ')return false;
        if(at>0 && box.Text[at-1]!='\n')return false;
        box.Focus();box.CaretIndex=at;
        CheckLine(box);
        return true;
    }
    static void CheckLine(TextBox box)
    {
        box.Focus();
        int caret=box.CaretIndex;
        int start=caret==0?0:box.Text.LastIndexOf('\n',caret-1)+1;
        string prefix=box.Text.Length>=start+2?box.Text.Substring(start,2):"";
        bool marked=prefix is "☐ " or "☑ ";
        box.Select(start,marked?2:0);
        box.SelectedText=prefix=="☐ "?"☑ ":"☐ ";
        box.CaretIndex=Math.Max(start+2,caret+(marked?0:2));
    }
    static bool ContinueList(TextBox box)
    {
        int at=box.CaretIndex;
        if(at==0 || box.SelectionLength!=0)return false;
        int start=box.Text.LastIndexOf('\n',at-1)+1;
        if(at-start<2 || box.Text.Substring(start,2) is not ("☐ " or "☑ "))return false;
        if(at==start+2 && (at==box.Text.Length || box.Text[at] is '\r' or '\n'))
        {
            box.Select(start,2);box.SelectedText="";box.CaretIndex=start;
        }
        else
        {
            box.SelectedText=Environment.NewLine+"☐ ";box.CaretIndex=at+Environment.NewLine.Length+2;
        }
        return true;
    }

    void ToggleAlarm(IslandNote note)
    {
        if(alarmPanel==null)return;
        alarmPanel.Visibility=alarmPanel.Visibility==Visible?Collapsed:Visible;
        if(alarmPanel.Visibility==Collapsed){Footer.Text="Ctrl + Enter   готово";noteEditor?.Focus();return;}
        Footer.Text=note.RemindAt.HasValue?"Напоминание на "+DueTime(note.RemindAt.Value):"Выбери время напоминания";
    }
    void SetNoteAlarm(IslandNote note,DateTime? at)
    {
        note.RemindAt=at;
        NoteAction();UpdateEditorButtons();
        if(alarmPanel!=null)alarmPanel.Visibility=Collapsed;
        if(!noteDirty)Footer.Text=at.HasValue?"Напомню "+at.Value.ToString("d MMMM в HH:mm"):"Напоминание отключено";
        noteEditor?.Focus();
    }
    Grid BuildNoteAlarm(IslandNote note)
    {
        var items=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
        var heading=Pair(T("Напомнить",16,true),Icon("\uE711","Закрыть",()=>ToggleAlarm(note),25,11));
        heading.Margin=new Thickness(5,0,5,7);items.Children.Add(heading);
        var presets=Row();
        foreach(int minutes in new[]{5,15,30,60})
            presets.Children.Add(B(minutes==60?"1 час":minutes+" мин",()=>SetNoteAlarm(note,DateTime.Now.AddMinutes(minutes)),80));
        items.Children.Add(presets);
        var clock=Entry((note.RemindAt??DateTime.Now.AddHours(1)).ToString("HH:mm"),"Часы и минуты");
        clock.HorizontalContentAlignment=HorizontalAlignment.Center;clock.FontFamily=new("Consolas");clock.FontSize=16;
        clock.MaxLength=5;clock.Width=65;
        void SetTime()
        {
            if(!TimeOnly.TryParseExact(clock.Text.Trim(),["H:mm","HH:mm"],System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None,out var time))
            { Footer.Text="Проверь время   ·   ЧЧ:ММ";clock.Focus();return; }
            var date=(note.RemindAt?.Date??DateTime.Today).Add(time.ToTimeSpan());
            SetNoteAlarm(note,date<=DateTime.Now?date.AddDays(1):date);
        }
        clock.PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Enter){e.Handled=true;SetTime();}};
        var exact=Row(T("Время   ",12,false,Gray),Box(clock,31,8),GoldButton("Поставить",SetTime,106));
        exact.Margin=new Thickness(0,9,0,4);items.Children.Add(exact);
        var clear=B("Отключить напоминание",()=>SetNoteAlarm(note,null),210);
        var info=T("Прошедшее время переносится на завтра",11,false,Gray);
        items.Children.Add(Row(clear,info));
        var overlay=new Grid{Children={Box(items,double.NaN)}};
        overlay.IsVisibleChanged+=(_,_)=>{
            clear.Visibility=note.RemindAt.HasValue?Visible:Collapsed;info.Visibility=note.RemindAt.HasValue?Collapsed:Visible;
        };
        return overlay;
    }
}
