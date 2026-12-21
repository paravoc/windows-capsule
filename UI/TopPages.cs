using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using DynamicIsland.Core;
using Microsoft.Win32;
using Path=System.IO.Path;
using Forms=System.Windows.Forms;
using static System.Windows.Visibility;

namespace DynamicIsland.UI;

public partial class TopWindow
{
    Action? refresh;
    static TextBlock T(string content,double size=13,bool bold=false,Brush? color=null)=>new()
    {Text=content,FontSize=size,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,
        Foreground=color??Brushes.White,VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};
    static StackPanel Row(params UIElement[] elements)
    {
        var row=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center};
        foreach(var el in elements)row.Children.Add(el);
        return row;
    }
    static Border Box(UIElement child, double height, double pad=10)=>new()
    {Child=child,Height=height,CornerRadius=new(13),Padding=new(pad,3,pad,3),Background=Paint("#FF141416"),Margin=new(0,2,0,2)};
    static TextBox Entry(string text,string hint,bool multiline=false)
    {
        var tb=new TextBox{Text=text,ToolTip=hint,AcceptsReturn=multiline,FontSize=14,
            VerticalAlignment=multiline?VerticalAlignment.Stretch:VerticalAlignment.Center,
            TextWrapping=multiline?TextWrapping.Wrap:TextWrapping.NoWrap,VerticalScrollBarVisibility=multiline?ScrollBarVisibility.Auto:ScrollBarVisibility.Hidden};
        return tb;
    }
    static Grid Pair(UIElement left,UIElement right)
    {
        var g=new Grid();g.ColumnDefinitions.Add(new ColumnDefinition());g.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
        Grid.SetColumn(right,1);g.Children.Add(left);g.Children.Add(right);return g;
    }
    static Button Primary(string name, Action fn,double w)
    {
        var btn=B(name,fn,w);btn.Background=Brushes.White;btn.Foreground=Brushes.Black;return btn;
    }
    FrameworkElement Switch(string label,bool value,Action<bool> apply)
    {
        var box=new CheckBox{IsChecked=value,Style=(Style)FindResource("Switch"),VerticalAlignment=VerticalAlignment.Center,
            LayoutTransform=new ScaleTransform(.77,.77)};
        box.Click+=(_,_)=>{apply(box.IsChecked==true);Change();};
        var line=Pair(T(label,13),box);line.Height=30;line.Margin=new Thickness(5,1,5,1);return line;
    }
    void Page(int id)
    {
        LeaveNotes();
        tab=id;
        foreach(var (i,b) in icons)
        {
            bool yes=i==tab;
            b.Width=yes?72:22.5;
            b.Background=yes?(S.Tint?TabColors[i]:Brushes.White):Brushes.Transparent;b.Foreground=yes?Brushes.Black:S.Tint?TabColors[i]:Gray;
            if(yes)
            {
                var sym=T(Nav[i].icon,11,false,Brushes.Black);sym.FontFamily=Symbols;
                var text=T(" "+Nav[i].title,10.5,true,Brushes.Black);text.FontFamily=FontFamily;
                b.Content=Row(sym,text);
            }
            else b.Content=Nav[i].icon;
        }
        Home.Visibility=id==0?Visible:Collapsed;Pages.Visibility=id==0?Collapsed:Visible;
        refresh=null;
        Pages.Content=null;
        Footer.Cursor=id==1?Cursors.Arrow:Cursors.Hand;
        Footer.Text=id==0?"Dynamic Island   ·   инструменты":id>8?"←  На главную":"Dynamic Island   ·   инструменты";
        ShowNoteFooter();
        if(id==0){RefreshNotes();return;}
        if(id==5){Pin(true);archiveOpen=false;noteQuery="";ListNotes();return;}
        var pnl=new StackPanel();
        var scroll=new ScrollViewer{Content=pnl,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        Pages.Content=scroll;
        if(Motion && !App.Checking)
        {
            var tr=new TranslateTransform();
            pnl.RenderTransform=tr;
            tr.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(5,0,TimeSpan.FromMilliseconds(125)){EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut}});
            pnl.BeginAnimation(OpacityProperty,new DoubleAnimation(.25,1,TimeSpan.FromMilliseconds(125)));
        }
        var c=pnl.Children;
        void Heading(string label,string caption="")
        {
            var h=Pair(T(label,17,true),T(caption,11,false,Gray));h.Height=33;h.Margin=new Thickness(5,0,5,3);c.Add(h);
        }
        void Add(UIElement el)=>c.Add(el);
        switch(id)
        {
            case 1:
                BuildTimer(pnl);
                break;
            case 14:
                BuildStopwatch(pnl);
                break;
            case 2:
                Heading("Не беспокоить","для островка");
                var quietText=T("",21,true);quietText.HorizontalAlignment=HorizontalAlignment.Center;Add(Box(quietText,86));
                refresh=()=>quietText.Text=Quiet?"Тихо до "+S.QuietUntil.ToString("HH:mm"):"Уведомления включены";
                Add(Row(B("15 мин",()=>SetQuiet(15),87),B("30 мин",()=>SetQuiet(30),87),B("1 час",()=>SetQuiet(60),87),B("2 часа",()=>SetQuiet(120),87)));
                Add(Primary(Quiet?"Снять паузу":"Отключить на час",()=>SetQuiet(Quiet?0:60),260));
                Add(B("Настройки уведомлений Windows",()=>Launch("ms-settings:notifications")));
                Add(Row(T("Таймер и напоминания остаются активны",11,false,Gray)));
                break;
            case 3:
                Heading("Сегодня",DateTime.Now.ToString("d MMMM"));
                var cards=Row();
                foreach(var (n,label) in new[]{(Short(S.Usage.Values.Sum()),"в приложениях"),(S.TimerCount.ToString(),"таймеров"),(S.Tracks.ToString(),"треков")})
                {
                    var col=new StackPanel{Width=100,VerticalAlignment=VerticalAlignment.Center};
                    col.Children.Add(T(n,16,true));col.Children.Add(T(label,11,false,Gray));var card=Box(col,55);card.Margin=new(2);cards.Children.Add(card);
                }
                Add(cards);
                Add(Switch("Считать время в приложениях",S.TrackUsage,v=>S.TrackUsage=v));
                foreach(var kv in S.Usage.OrderByDescending(x=>x.Value).Take(20))
                    Add(Box(Pair(T(kv.Key,13,true),T(Short(kv.Value),12,false,Gray)),35));
                break;
            case 4:
                Heading("Программы и файлы","перетащи на островок");
                Add(Row(Primary("＋  Программа",ChooseProgram,130),B("Добавить файл",ChooseFile,125),B("Устройства",()=>Page(10),105)));
                foreach(string path in S.Programs.ToArray())Add(FileRow(path,true));
                foreach(string path in App.FileTray.Items.ToArray())Add(FileRow(path,false));
                if(S.Programs.Count+App.FileTray.Items.Count==0)
                {
                    var msg=T("Полка пуста. Файлы останутся на своих местах.",12,false,Gray);
                    msg.HorizontalAlignment=HorizontalAlignment.Center;Add(Box(msg,100));
                }
                break;
            case 6:
                Heading("Игровой режим");
                Add(Switch("Показывать FPS поверх игр",S.ShowGameFps,v=>{S.ShowGameFps=v;manualGame=excludedGame=0;gameFps=null;Compact();}));
                var fps=T("",15,true,Mint);Add(Box(fps,35));
                var cpu=T("",15,true);var net=T("",15,true);var session=T("");
                Add(Box(cpu,31));Add(Box(net,31));Add(Box(session,31));
                refresh=()=>{
                    fps.Text=!S.ShowGameFps?"Счётчик FPS выключен":gameFps.HasValue?$"{gameFps} FPS   ·   {(status.ReportedFps.HasValue?"VODKA · данные игры":foreground)}":status.GamePid!=0?(frames.Problem==""?"Считаю кадры…":frames.Problem):"Ctrl + Alt + F   ·   включить в окне игры";
                    cpu.Text=$"ЦП   {(status.Cpu<0?"…":status.Cpu+"%")}       ОЗУ   {status.Ram}%";
                    net.Text=$"↓  {status.Download:F1} МБ/с        ↑  {status.Upload:F1} МБ/с";
                    session.Text=foreground+"    ·    "+Short((int)(DateTime.Now-sessionStart).TotalSeconds);};
                Add(Row(B("Перерыв через 30 минут",()=>Remind(30,"Пора отдохнуть от экрана"),201),B("Итоги дня",()=>Page(3),110)));
                break;
            case 7:
                Heading("Дизайн","9 стилей");
                string[] styles=["Чёрный","Графит","Лагуна","Слива","Мокко","Ночь","Лес","Пепел","Закат VI"];
                string[] colors=["#202023","#30394F","#185450","#5E366B","#6D4536","#223D69","#28543B","#454549","#963967"];
                for(int r=0;r<3;r++)
                {
                    var row=Row();
                    for(int j=0;j<3;j++)
                    {
                        int k=r*3+j;
                        var b=B((k==S.Look && S.Photo==""?"✓  ":"")+styles[k],()=>{S.Look=k;S.Photo="";ApplyLook();Change();Page(7);},118);
                        b.Background=Paint(colors[k]);row.Children.Add(b);
                    }
                    Add(row);
                }
                Add(Row(B("Фото для фона",ChoosePhoto,145),B("Размер и положение",()=>Page(15),173)));
                Add(Row(B("Микрофон и цвета",()=>Page(20),165),B("Движение",()=>Page(15),145)));
                Add(Switch("Снег на островке",S.Snow,v=>{S.Snow=v;DisplaySnow();}));
                Add(Switch("Плавные анимации",S.Animate,v=>{S.Animate=v;Compact(true);DisplaySnow();}));
                Add(Switch("Цветные акценты",S.Tint,v=>{S.Tint=v;SetTints();Page(7);}));
                Add(Switch("Визуализатор звука плеера",S.ShowVisualizer,v=>{S.ShowVisualizer=v;if(!v)App.Visualizer.Stop();}));
                break;
            case 8:
                Heading("Настройки","локальная версия");
                Add(Row(B("Уведомления",()=>Page(9),122),B("Экран",()=>Page(15),102),B("Звук и камера",()=>Page(10),125)));
                Add(Row(B("Буфер обмена и снимки",()=>Page(21),173),B("Цвет микрофона",()=>Page(20),158)));
                Add(Switch("Закреплённые заметки в капсуле",S.ShowPinnedNote,v=>{S.ShowPinnedNote=v;RefreshNotes();Compact(true);}));
                Add(Switch("Скрывать поверх полноэкранных окон",S.FullScreen,v=>S.FullScreen=v));
                Add(Switch("Смена трека",S.MusicAlerts,v=>S.MusicAlerts=v));
                Add(Switch("Раскладка, звук, батарея и диски",S.ShowChanges,v=>S.ShowChanges=v));
                Add(Switch("Завершение загрузок браузера",S.MonitorDownloads,v=>{S.MonitorDownloads=v;Watch();}));
                Add(Row(B("Инструменты",()=>Page(12),146),B("Горячие клавиши",()=>Page(16),163)));

                break;
            case 9:
                Heading("Уведомления",App.Notifications.Available?"Подключено к Windows":"Нет доступа");
                Add(Switch("Показывать новые уведомления Windows",S.ShowNotifications,Connect));
                Add(Switch("Скрывать имя и содержимое",S.Private,v=>{S.Private=v;ResetBanners();}));
                Add(T("Приложения через запятую. Пустое поле — все.",12,false,Gray));
                var filter=Entry(S.Filter,"Telegram, Discord");filter.TextChanged+=(_,_)=>{S.Filter=filter.Text;Change();};filter.GotFocus+=(_,_)=>Pin(true);
                Add(Box(filter,39));
                Add(B("Показать пример",()=>{ClosePanel();Toast("Dynamic Island","Островок на связи","Пример уведомления","\uEA8F",3700,true);}));
                Add(B("Не беспокоить",()=>Page(2)));
                break;
            case 10:
                Heading("Звук и устройства");
                var mic=T("",12,true);var video=T("",12,true);var mute=T("",11,false,Gray);
                Add(Box(mic,35));Add(Box(video,35));
                Add(Box(Pair(mute,B("Вкл / выкл",MuteMic,88)),37));
                var slider=new Slider{Minimum=0,Maximum=100,Value=Math.Max(0,status.Volume),IsMoveToPointEnabled=true,VerticalAlignment=VerticalAlignment.Center,Margin=new(0,0,8,0)};
                slider.ValueChanged+=(_,_)=>{if(!App.Checking)LiveStatus.Adjust(false,(int)slider.Value);};
                Add(Box(Pair(slider,B("Звук",()=>{if(!App.Checking)LiveStatus.Adjust(false);},75)),40));
                refresh=()=>{
                    var state=status.Capture;
                    mic.Text=status.Mic?"● Микрофон   ·   "+(state.Microphones.Length>0?Names(state.Microphones):"используется"):"Микрофон свободен";
                    video.Text=status.Camera?"● Камера   ·   "+(state.Cameras.Length>0?Names(state.Cameras):"используется"):"Камера свободна";
                    mic.ToolTip=mic.Text;video.ToolTip=video.Text;mic.Foreground=status.Mic?MicTint:Gray;video.Foreground=status.Camera?Green:Gray;
                    mute.Text="Микрофон связи "+(status.Muted?"выкл.":"вкл.")+"   ·   "+status.Input;mute.ToolTip=status.Input;};
                Add(B("Значок и цвет микрофона",()=>Page(20)));
                Add(T(status.Speakers.Length>0?status.Speakers:"Нет устройства вывода",12,false,Gray));
                var devices=T("Bluetooth · проверка…",12,true);Add(Box(devices,46));devices.TextWrapping=TextWrapping.Wrap;
                if(!App.Checking)_=Bluetooth(devices);
                break;
            case 11:
                Heading("Любимые треки",S.Likes.Count+"");
                if(S.Likes.Count==0)Add(Box(T("Нажми ♥ на карточке трека, чтобы добавить его.",12,false,Gray),70));
                foreach(string name in S.Likes.ToArray())Add(Box(Pair(T(name),Icon("\uE711","Убрать",()=>{S.Likes.Remove(name);Change();Page(11);})),39));
                break;
            case 12:
                Heading("Инструменты");
                Add(Row(B("Снимок области",Snip,157),B("Калькулятор",()=>Launch("calculator:"),157)));
                Add(Row(B("Календарь",()=>Page(17),157),B("Файлы",()=>Page(4),157)));
                Add(Row(B("Bluetooth и звук",()=>Page(10),157),B("Избранное",()=>Page(11),157)));
                Add(Row(B("Уведомления",()=>Page(9),157),B("Секундомер",()=>Page(14),157)));
                Add(Row(B("Discord",()=>Page(18),157),B("Напоминание",()=>Page(13),157)));
                Add(Row(B("О программе",()=>Page(19),157),B("Экран и запуск",()=>Page(15),157)));
                break;
            case 13:
                Pin(true);Heading("Напоминание",S.Reminder?.ToString("dd.MM в HH:mm")??"");
                var msgBox=Entry(S.Reminder.HasValue?S.ReminderText:NoteBook.List(S).FirstOrDefault()?.Title??"","Текст напоминания");
                Add(Box(msgBox,58));
                var deltas=Row();
                foreach(int m in new[]{5,15,30,60})deltas.Children.Add(B($"+{m} мин",()=>Remind(m,msgBox.Text),84));
                Add(deltas);
                if(S.Reminder!=null)Add(B("Отменить напоминание",()=>{S.Reminder=null;S.ReminderText="";Change();Page(13);}));
                Add(B("К заметке",()=>Page(5)));
                break;
            case 15:
                Heading("Размер и положение");
                var sizes=Row();var sides=Row();
                for(int i=0;i<3;i++)
                {
                    int j=i;
                    string[] scale=["86%","100%","115%"], position=["Слева","По центру","Справа"];
                    sizes.Children.Add(B((j==S.Scale?"✓ ":"")+scale[j],()=>{S.Scale=j;Shape(Form.Open,424,352);Page(15);Change();},112));
                    sides.Children.Add(B((j==S.Position?"✓ ":"")+position[j],()=>{S.Position=j;S.AnchorX=S.AnchorY=-1;Place();Pin(true);Page(15);Change();},112));
                }
                Add(sizes);Add(sides);
                Add(Switch("У нижнего края",S.Bottom,v=>{S.Bottom=v;S.AnchorX=S.AnchorY=-1;Pin(true);Place();}));
                Add(Switch("Притягивать к углам и краям",S.Magnetic,v=>{S.Magnetic=v;Place();}));
                Add(Switch("Зафиксировать положение",S.Locked,v=>S.Locked=v));
                Add(B("Экран "+(S.Monitor+1)+"  /  "+Forms.Screen.AllScreens.Length+"   →",()=>{S.Monitor=(S.Monitor+1)%Forms.Screen.AllScreens.Length;Place();Pin(true);Page(15);Change();}));
                Add(Switch("Запускать при входе в Windows",!App.Checking && StartupService.IsEnabled,v=>{if(!App.Checking)StartupService.SetEnabled(v);}));
                Add(Row(T("Потяни капсулу или большие часы на главной",11,false,Gray)));
                break;
            case 16:
                Heading("Горячие клавиши","Ctrl + Alt");
                foreach(var (k,label) in new[]{(32,"Пробел · раскрыть"),(73,"I · раскрыть"),(70,"F · FPS для текущего окна"),(84,"T · таймер"),(77,"M · микрофон"),(88,"X · снимок"),(75,"K · инструменты"),(81,"Q · выход")})
                    Add(Box(Pair(T(label,12),T(keys.ContainsKey(k)?"доступно":"занято",11,false,Gray)),27));
                break;
            case 17:
                var cal=new Calendar { HorizontalAlignment=HorizontalAlignment.Center,LayoutTransform=new ScaleTransform(1.38,1.38)};
                Add(cal);break;
            case 20:
                Heading("Микрофон","значок и подсветка");
                var colorsLine=Row();
                string[] titles=["Мята","Янтарь","Небо","Коралл","Сирень"];
                for(int i=0;i<MicColors.Length;i++)
                {
                    int n=i;
                    var tile=B((S.MicColor==n?"✓ ":"")+titles[n],()=>{S.MicColor=n;SetTints();Compact(true);Change();Page(20);},70,null,11);
                    tile.Background=MicColors[i];tile.Foreground=Brushes.Black;colorsLine.Children.Add(tile);
                }
                Add(colorsLine);
                var choices=Row();
                for(int i=0;i<3;i++)
                {
                    int n=i;
                    var ic=Icon(new[]{"\uE720","\uE9D9","\uE91F"}[i],new[]{"Микрофон","Полоски","Точка"}[i],
                        ()=>{S.MicSymbol=n;SetTints();Change();Page(20);},87,16);
                    ic.Margin=new(5);ic.Foreground=S.MicSymbol==n?Brushes.Black:MicTint;
                    ic.Background=S.MicSymbol==n?MicTint:Paint("#232329");choices.Children.Add(ic);
                }
                Add(choices);
                Add(Switch("Имя приложения в свёрнутом островке",S.ShowNames,v=>{S.ShowNames=v;Compact(true);}));
                Add(Switch("Цветные акценты",S.Tint,v=>{S.Tint=v;SetTints();Page(20);}));
                Add(Row(B("Звук и устройства",()=>Page(10),156),B("К оформлению",()=>Page(7),151)));
                Add(Row(T("Цветной значок показывает доступ к микрофону.",11,false,Gray)));
                break;
            case 21:
                Heading("Буфер обмена","без истории");
                Add(Switch("Показывать копирование и снимки",S.ShowClipboard,v=>{S.ShowClipboard=v;WatchClipboard();}));
                Add(Switch("Скрывать текст и миниатюры",S.PrivateClipboard,v=>{S.PrivateClipboard=v;WatchClipboard();}));
                var note=T("На островке появится одна строка или миниатюра с размерами. Во время демонстрации экрана другие люди могут увидеть текст и коды.",12,false,Gray);
                note.TextWrapping=TextWrapping.Wrap;Add(Box(note,85));
                Add(Row(B("Пример текста",()=>{ClosePanel();ShowClip(new("Скопировано","Встречаемся в 19:30 у входа",null,"Заметки",false,false));},155),
                    B("Снимок области",Snip,149)));
                break;
            case 19:
                Heading("Dynamic Island",typeof(App).Assembly.GetName().Version?.ToString(2)+" • личная сборка");
                Add(T("Основа — kadrxy/Dynamic-Island",13,true));
                using (var stream=typeof(App).Assembly.GetManifestResourceStream("DynamicIsland.LICENSE"))
                {
                    if(stream!=null)
                    {
                        using var reader=new StreamReader(stream);
                        var lic=T(reader.ReadToEnd(),11,false,Gray);lic.TextWrapping=TextWrapping.Wrap;Add(lic);
                    }
                }
                break;
            case 18:
                Heading("Discord");
                var d=App.Discord.State;
                Add(Box(T(d.InChannel?d.ChannelName:"Нет активного голосового канала"),50));
                foreach(var m in d.Members)Add(T((m.Speaking?"●  ":"")+m.Name,14,true,m.Speaking?Green:Gray));
                Add(B("Открыть настройки исходного приложения",()=>{Pin(true);((App)Application.Current).OpenSettings();}));
                break;
        }
        UpdatePage();
    }
    void UpdatePage()=>refresh?.Invoke();

    void SetQuiet(int min){S.QuietUntil=DateTime.Now.AddMinutes(min);Change();Page(2);}
    void Remind(int minutes,string text){S.Reminder=DateTime.Now.AddMinutes(minutes);S.ReminderText=text;Change();Toast("Напоминание","Через "+minutes+" мин",important:true);}
    async void Connect(bool on)
    {
        if(App.Checking)return;
        Pin(true);
        if(on)await App.Notifications.InitAsync();else { App.Notifications.Dispose();ResetBanners(); }
        S.ShowNotifications=App.Notifications.Available;Change();
        if(tab==9)Page(9);
    }
    async Task Bluetooth(TextBlock info)
    {
        try
        {
            var list=await BluetoothService.GetConnectedAsync();
            info.Text=list.Count==0?"Нет подключённых устройств Bluetooth":string.Join("    ·    ",list.Select(x=>x.Name+(x.Battery.HasValue?" "+x.Battery+"%":"")));
            info.ToolTip=info.Text;
        }catch(Exception){info.Text="Данные Bluetooth недоступны";}
    }
    void ChooseProgram()
    {
        Pin(true);var dlg=new OpenFileDialog{Filter="Программы и ярлыки|*.exe;*.lnk",DereferenceLinks=false};
        if(dlg.ShowDialog(this)==true && !S.Programs.Contains(dlg.FileName)){S.Programs.Add(dlg.FileName);Change();Page(4);}
    }
    void ChooseFile()
    {
        Pin(true);var dlg=new OpenFileDialog{Multiselect=true};
        if(dlg.ShowDialog(this)==true){App.FileTray.Add(dlg.FileNames);Page(4);}
    }
    void ChoosePhoto()
    {
        Pin(true);var dlg=new OpenFileDialog{Filter="Фотографии|*.png;*.jpg;*.jpeg;*.bmp"};
        if(dlg.ShowDialog(this)==true){S.Photo=dlg.FileName;ApplyLook();Change();Page(7);}
    }
    Border FileRow(string path,bool program)
    {
        var text=T(Path.GetFileName(path),13,true);text.ToolTip=path;text.Cursor=Cursors.Hand;
        Point anchor=default;bool dragged=false;
        text.MouseLeftButtonDown+=(_,e)=>{anchor=e.GetPosition(text);dragged=false;};
        text.MouseMove+=(_,e)=>{
            if(e.LeftButton==MouseButtonState.Pressed && !dragged && (e.GetPosition(text)-anchor).Length>8)
            {
                dragged=true;DragDrop.DoDragDrop(text,new DataObject(DataFormats.FileDrop,new[]{path}),DragDropEffects.Copy);
            }
        };
        text.MouseLeftButtonUp+=(_,_)=>{if(!dragged)Launch(path);};
        return Box(Pair(text,Icon("\uE711","Убрать с полки",()=>{if(program){S.Programs.Remove(path);Change();}else App.FileTray.Remove(path);Page(4);})),37);
    }
    void Launch(string path)
    {
        if(App.Checking)return;
        try{Process.Start(new ProcessStartInfo(path){UseShellExecute=true});}
        catch(Exception){Toast("Открытие","Не удалось открыть",important:true);}
    }
    async void Snip(){ClosePanel();await Task.Delay(330);Launch("ms-screenclip:");}
}
