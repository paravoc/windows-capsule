using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DynamicIsland.Core;
using static System.Windows.Visibility;

namespace DynamicIsland.UI;

public partial class TopWindow
{
    void ListNotes()
    {
        LeaveNotes();RefreshNotes();Compact();
        var page=Lines(41,0);
        var search=searchNotes=Entry(noteQuery,"Поиск по тексту");
        search.FontSize=13;search.Margin=new Thickness(25,0,24,0);
        var hint=T(archiveOpen?"Поиск в архиве":"Поиск по заметкам",12,false,Gray);
        hint.Margin=new Thickness(26,0,0,0);hint.IsHitTestVisible=false;
        var glass=Symbol("\uE721",13,Gray);glass.Margin=new Thickness(4,0,0,0);
        var clear=Icon("\uE711","Очистить поиск",()=>{search.Clear();search.Focus();},22,10);
        clear.HorizontalAlignment=HorizontalAlignment.Right;
        var field=Box(new Grid{Children={glass,hint,search,clear}},32,6);
        field.Margin=new Thickness(0,0,6,0);
        var archive=Icon(archiveOpen?"\uE72B":"\uE7B8",archiveOpen?"К заметкам":"Архив",()=>{
            archiveOpen=!archiveOpen;noteQuery="";ListNotes();
        },32,15);
        archive.Height=32;archive.Background=archiveOpen?NoteFill:Paint("#1C1C1F");
        archive.Foreground=archiveOpen?NoteInk:Brushes.White;
        var add=GoldButton("+  Новая",()=>OpenNote(new IslandNote()),87);
        PullFrom(add,NewNotePart);
        add.Margin=new Thickness(6,0,0,0);add.Height=32;
        var header=Pair(field,Row(archive,add));
        header.Margin=new Thickness(2,0,2,7);
        page.Children.Add(header);

        var rows=new StackPanel();
        var scroll=new ScrollViewer{Content=rows,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,CanContentScroll=false};
        InRow(page,scroll,1);
        void FillNotes()
        {
            var found=NoteBook.List(S,noteQuery,archiveOpen).ToArray();
            rows.Children.Clear();
            hint.Visibility=noteQuery.Length==0?Visible:Collapsed;
            clear.Visibility=noteQuery.Length==0?Collapsed:Visible;
            Footer.Text=archiveOpen?"Архив    ·    "+found.Length:"Ctrl + N   новая заметка      ·      Ctrl + F   поиск";
            if(found.Length==0)
            {
                var empty=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
                var icon=Symbol(noteQuery.Length>0?"\uE721":archiveOpen?"\uE7B8":"\uE8A5",24,NoteInk);
                var title=T(noteQuery.Length>0?"Ничего не найдено":archiveOpen?"Архив пуст":"Здесь будут твои заметки",15,true);
                title.Margin=new Thickness(0,9,0,4);
                var line=T(noteQuery.Length>0?"Попробуй другое слово":archiveOpen?"Восстановленные записи вернутся в список":"Нажми «Новая», чтобы записать первую мысль",12,false,Gray);
                foreach(var el in new[]{icon,title,line}){el.HorizontalAlignment=HorizontalAlignment.Center;empty.Children.Add(el);}
                rows.Children.Add(Box(empty,204));
                return;
            }
            foreach(var note in found)
            {
                var pin=Icon(note.Pinned?"\uE77A":"\uE718",note.Pinned?"Открепить":"Закрепить на островке",()=>ToggleNotePin(note),30,14);
                pin.Foreground=note.Pinned?NoteInk:Gray;
                var text=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
                var title=T(note.Title,13.5,true);
                text.Children.Add(title);
                var preview=note.Preview;
                if(preview.Length>0)
                {
                    var sub=T(preview,11.5,false,Gray);sub.Margin=new Thickness(0,2,0,0);
                    text.Children.Add(sub);
                }
                var stamp=note.RemindAt is DateTime when?
                    Row(Symbol("\uEA8F",11,NoteInk),T("  "+DueTime(when),11,false,NoteInk)):
                    Row(T(When(note.Updated),11,false,Gray));
                stamp.Margin=new Thickness(9,0,5,0);
                var content=Pair(text,stamp);
                var open=NoteRow(content,()=>OpenNote(note),note.Title);
                if(!archiveOpen)PullFrom(open,NotePart(note));
                var restore=Icon("\uE7A7","Восстановить",()=>ArchiveNote(note),30,14);
                restore.Foreground=Mint;
                var item=Pair(open,archiveOpen?restore:pin);
                var card=Box(item,51,7);card.Margin=new Thickness(1,1,3,4);
                if(note.Pinned)card.Background=NoteFill;
                rows.Children.Add(card);
            }
        }
        search.TextChanged+=(_,_)=>{noteQuery=search.Text;scroll.ScrollToTop();FillNotes();};
        search.PreviewKeyDown+=(_,e)=>{
            if(e.Key==System.Windows.Input.Key.Enter && NoteBook.List(S,noteQuery,archiveOpen).FirstOrDefault() is { } first)
            {e.Handled=true;OpenNote(first);}
        };
        refillNotes=FillNotes;
        FillNotes();ShowNotesView(page);
    }
}
