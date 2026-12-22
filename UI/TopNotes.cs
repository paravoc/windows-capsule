using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using DynamicIsland.Core;
using static System.Windows.Visibility;

namespace DynamicIsland.UI;

public partial class TopWindow
{
    static readonly SolidColorBrush Gold=Paint("#FFCF5C");
    static Brush NoteInk=>S.Tint?Gold:Brushes.White;
    static Brush NoteFill=>Paint(S.Tint?"#332B19":"#29292D");
    IslandNote? leadNote,editing;
    TextBox? searchNotes,noteEditor;
    TextBlock? savedLabel;
    bool archiveOpen,noteDirty;
    string noteQuery="";
    Action? refillNotes;
    Button? editorPin,editorAlarm;
    Grid? alarmPanel;

    static string When(DateTime date)=>date.Date==DateTime.Today?date.ToString("HH:mm"):date.ToString("d MMM");
    static string DueTime(DateTime date)=>date.Date==DateTime.Today?date.ToString("HH:mm"):date.ToString("d MMM, HH:mm");
    static TextBlock Symbol(string glyph,double size,Brush ink)
    {
        var label=T(glyph,size,false,ink);
        label.FontFamily=Symbols;
        return label;
    }
    Button NoteRow(UIElement content,Action click,string name)
    {
        var button=new Button{Content=content,Style=(Style)FindResource("NoteRow"),Padding=new Thickness(4,0,4,0)};
        button.Click+=(_,_)=>click();
        System.Windows.Automation.AutomationProperties.SetName(button,name);
        return button;
    }
    static Button GoldButton(string caption,Action fn,double width)
    {
        var b=B(caption,fn,width);
        b.Background=NoteInk;b.Foreground=Brushes.Black;b.Padding=new Thickness(4,0,4,0);
        return b;
    }
    static Grid Lines(int top,int bottom)
    {
        var g=new Grid();
        g.RowDefinitions.Add(new RowDefinition{Height=new GridLength(top)});
        g.RowDefinitions.Add(new RowDefinition());
        if(bottom>0)g.RowDefinitions.Add(new RowDefinition{Height=new GridLength(bottom)});
        return g;
    }
    static void InRow(Grid root,UIElement item,int row)
    {
        Grid.SetRow(item,row);root.Children.Add(item);
    }
    void ShowNotesView(FrameworkElement page)
    {
        Pages.Content=page;
        if(!Motion || App.Checking)return;
        var slide=new TranslateTransform(0,5);
        page.RenderTransform=slide;
        Tween(slide,TranslateTransform.YProperty,0,160);
        page.BeginAnimation(OpacityProperty,new DoubleAnimation(.4,1,TimeSpan.FromMilliseconds(125)));
    }

    void InitNotes()
    {
        InitPinCycle();
        AllNotes.Click+=(_,_)=>Page(5);
        AddHomeNote.Click+=(_,_)=>OpenNote(new IslandNote());
        MediaNote.Click+=(_,_)=>{if(leadNote!=null)OpenNote(leadNote);};
        if(!App.Checking && S.Notes.Count>0)Change();
    }
    void RefreshNotes()
    {
        var visible=NoteBook.List(S).Where(n=>!string.IsNullOrWhiteSpace(n.Text)).ToArray();
        leadNote=visible.FirstOrDefault();
        RefreshPins(visible);
        NoteCount.Text=visible.Length==0?"":visible.Length.ToString();
        NotesGlyph.Foreground=AddHomeNote.Foreground=NoteInk;
        AddHomeNote.Background=NoteFill;
        if(leadNote==null)
        {
            var empty=T("Записать мысль или составить список",12,false,Gray);
            empty.HorizontalAlignment=HorizontalAlignment.Center;
            HomeNote.Content=PullButton(NoteRow(empty,()=>OpenNote(new IslandNote()),"Создать заметку"),NewNotePart);
        }
        else HomeNote.Content=Summary(leadNote,visible.Length==1 && !status.Mic && !status.Camera);
        NextNote.Content=visible.Length>1?Summary(visible[1],false):null;
        ShowNoteRows();ShowNoteFooter();
    }
    void ShowNoteRows()
    {
        bool sensor=status.Mic || status.Camera;
        NextNote.Visibility=sensor || NextNote.Content==null?Collapsed:Visible;
        if(leadNote!=null && HomeNote.Content is Button b && b.Tag is bool preview
           && preview!=(!sensor && NextNote.Content==null))
            HomeNote.Content=Summary(leadNote,!sensor && NextNote.Content==null);
    }
    void ShowNoteFooter()
    {
        bool loose=tab==0 && S.Satellites.Any(item=>ValidPart(item.Value) && ValidGroup(item.Key));
        Gather.Visibility=loose?Visible:Collapsed;
        MediaNote.Margin=loose?new Thickness(0,0,95,0):default;
        bool show=tab==0 && media.Active && leadNote!=null;
        MediaNote.Visibility=show?Visible:Collapsed;
        Footer.Visibility=show?Collapsed:Visible;
        if(!show)return;
        var title=T(leadNote!.Title,11.5,true);title.MaxWidth=loose?224:305;title.Margin=new(6,0,8,0);
        MediaNote.Content=Row(Symbol(leadNote.Pinned?"\uE718":"\uE8A5",11,NoteInk),title,Symbol("\uE76C",9,Gray));
    }
    Button Summary(IslandNote note,bool preview)
    {
        var details=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
        details.Children.Add(T(note.Title,13,true));
        if(preview && note.Preview.Length>0)
        {
            var body=T(note.Preview,11.5,false,Gray);body.Margin=new Thickness(0,2,0,0);
            details.Children.Add(body);
        }
        var when=note.RemindAt is DateTime due?Row(Symbol("\uEA8F",11,NoteInk),T("  "+DueTime(due),11,false,NoteInk)):
            Row(T(When(note.Updated),11,false,Gray));
        when.Margin=new Thickness(9,0,1,0);
        var line=Pair(details,when);
        if(note.Pinned)
        {
            var icon=Symbol("\uE718",12,NoteInk);
            details.Margin=new Thickness(22,0,0,0);
            line.Children.Add(icon);
        }
        var result=NoteRow(line,()=>OpenNote(note),note.Title);
        result.Tag=preview;
        return PullButton(result,NotePart(note));
    }

    void NoteKeys(object sender,KeyEventArgs e)
    {
        if(e.Key==Key.Escape && pull!=null){e.Handled=true;CancelPull();return;}
        if(form==Form.Open && tab==5 && Keyboard.Modifiers==ModifierKeys.Control)
        {
            if(e.Key==Key.L && noteEditor is {IsReadOnly:false} editor && alarmPanel?.Visibility!=Visible){CheckLine(editor);e.Handled=true;}
            if(e.Key==Key.N){OpenNote(new IslandNote());e.Handled=true;}
            if(e.Key==Key.F){if(editing!=null)ListNotes();searchNotes?.Focus();searchNotes?.SelectAll();e.Handled=true;}
            if(e.Key==Key.Enter && editing!=null){ListNotes();e.Handled=true;}
            if(e.Key==Key.S && editing!=null){PersistChanges();e.Handled=true;}
        }
        if(e.Key!=Key.Escape)return;
        e.Handled=true;
        if(tab==5 && alarmPanel?.Visibility==Visible && editing!=null)ToggleAlarm(editing);
        else if(tab==5 && editing!=null)ListNotes();
        else if(tab==5 && searchNotes?.Text.Length>0)searchNotes.Clear();
        else if(form==Form.Open && tab is 25 or 26)OpenTelegram();
        else ClosePanel();
    }
    void LeaveNotes()
    {
        if(noteDirty)PersistChanges();
        editing=null;noteEditor=searchNotes=null;
        savedLabel=null;refillNotes=null;
        editorPin=editorAlarm=null;alarmPanel=null;
    }
    void MarkNote()
    {
        noteDirty=true;Change();
        if(savedLabel!=null){savedLabel.Text="Сохраняю…";savedLabel.Foreground=Gray;}
    }
    void PersistChanges()
    {
        persist.Stop();
        if(!dirty && !noteDirty)return;
        bool ok=App.Settings.TrySave();
        dirty=!ok;
        if(!noteDirty)return;
        noteDirty=!ok;
        if(savedLabel!=null)
        {
            savedLabel.Text=ok?"Сохранено":"Не сохранено";
            savedLabel.Foreground=ok?Gray:Paint("#FF827B");
        }
        if(!ok)Footer.Text="Не удалось сохранить заметку на диске";
    }
    void NoteAction()
    {
        MarkNote();PersistChanges();RefreshNotes();Compact();
    }
    void ToggleNotePin(IslandNote note)
    {
        if(note.Archived || string.IsNullOrWhiteSpace(note.Text))return;
        note.Pinned=!note.Pinned;note.Updated=DateTime.Now;
        NoteAction();UpdateEditorButtons();refillNotes?.Invoke();
    }
    void ArchiveNote(IslandNote note)
    {
        if(!note.Archived && Detached(NotePart(note)))ReturnPart(NotePart(note));
        note.Archived=!note.Archived;
        note.Pinned=false;note.RemindAt=null;
        note.Updated=DateTime.Now;
        NoteAction();ListNotes();
    }
    void CheckNoteReminders(DateTime now)
    {
        var due=NoteBook.Due(S,now);
        if(due.Length==0)return;
        foreach(var note in due)
            Toast("Заметка",note.Title,note.Preview,"\uE8A5",7400,true,note.Id);
        NoteAction();UpdateEditorButtons();refillNotes?.Invoke();
    }
    void OpenNotice(bool open)
    {
        var id=currentBanner?.NoteId;
        var telegramId=currentBanner?.TelegramId;
        bool telegramSummary=currentBanner?.TelegramSummary==true;
        ClearToast();
        if(open && (telegramSummary || telegramId.HasValue))
        {
            OpenTelegram();
            return;
        }
        if(telegramId.HasValue){telegram.Remove(telegramId.Value);Compact();}
        if(open && id!=null && S.Notes.FirstOrDefault(n=>!n.Archived && n.Id==id) is { } note)
            OpenNote(note);
    }
}
