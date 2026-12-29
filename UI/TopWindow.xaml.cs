using DynamicIsland.Core;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms=System.Windows.Forms;
using static System.Windows.Visibility;

namespace DynamicIsland.UI;

public partial class TopWindow : Window
{
    static AppSettings S => App.Settings.Current;
    static readonly FontFamily Symbols = new("Segoe Fluent Icons, Segoe MDL2 Assets");
    static SolidColorBrush Paint(string hex) { var b=new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); b.Freeze(); return b; }
    readonly LiveStatus monitor=new();
    Readout status=Readout.Empty;
    readonly DispatcherTimer pulse=Every(480), banner=Every(3800), persist=Every(550);
    static DispatcherTimer Every(double ms) => new() { Interval=TimeSpan.FromMilliseconds(ms) };
    readonly Stopwatch stopwatch=new();
    readonly Dictionary<int,Button> icons=new();
    const int WeatherTab=7;
    static readonly (string icon,string title)[] Nav = [
        ("\uE80F","Главная"),("\uE916","Таймер"),("\uE708","Тишина"),("\uE9D9","Итоги"),
        ("\uECA5","Полка"),("\uE8A5","Заметки"),("\uE7FC","Игра"),("\uE706","Погода"),("\uE713","Опции")];
    Button micBtn=null!, camBtn=null!, pinBtn=null!, playBtn=null!, likeBtn=null!;
    readonly Button idleMixer, playerMixer, idleBell, idleTelegram;
    bool pinned, reading, closed, hidden, existing, dirty, primed, moving;
    int tickNo, tab;
    string foreground="", lastSong="";
    DateTime lastMeasure=DateTime.Now;
    Point? origin;
    MediaInfo media=new();
    enum Form { Compact, Open, Toast, Peek }
    Form form;
    double Scale => S.Scale switch {0=>.86, 2=>1.15, _=>1};
    static bool Quiet => S.QuietUntil>DateTime.Now;
    static void Restart(DispatcherTimer t) { t.Stop(); t.Start(); }
    static void Save() => App.Settings.Save();
    void Change() { dirty=true; Restart(persist); }
    static Button B(string label, Action click, double width=0, string? tip=null, double font=12)
    {
        var b=new Button{Content=label,FontSize=font,Margin=new Thickness(2),ToolTip=tip};
        if(width>0) b.Width=width;
        b.Click+=(_,_)=>click();
        return b;
    }
    new static Button Icon(string glyph,string tip,Action click,double width=25,double size=13)
    {
        var b=B(glyph,click,width,tip,size);
        b.FontFamily=Symbols; b.FontWeight=FontWeights.Normal; b.Padding=new Thickness(0);
        b.Background=Brushes.Transparent; b.Foreground=Gray; b.Height=25; b.Margin=new Thickness(0);
        System.Windows.Automation.AutomationProperties.SetName(b,tip);
        return b;
    }

    public TopWindow()
    {
        InitializeComponent();
        InitMotion();
        InitWidgets();
        // The clipped background stays alive as the foreground layers trade places.
        Crop.Children.Insert(0,snow);
        Crop.Children.Insert(0,shade);
        Crop.Children.Insert(Crop.Children.IndexOf(AlbumWash)+1,lens);
        timerBeat.Tick+=(_,_)=>TimerStep();
        watchBeat.Tick+=WatchStep;
        ArmTimer();
        InitNotes();
        SensorCard.MouseLeftButtonUp+=(_,_)=>Page(10);
        for(int i=0;i<Nav.Length;i++)
        {
            int k=i;
            var button=Icon(Nav[i].icon,Nav[i].title,()=>Page(k==WeatherTab?32:k),24,12.5);
            Tabs.Children.Add(icons[k]=button);
        }
        Commands.Children.Add(micBtn=Icon("\uE720","Микрофон и программы",()=>Page(10),21,12));
        Commands.Children.Add(camBtn=Icon("\uE722","Устройства",()=>Page(10),21,12));
        Commands.Children.Add(pinBtn=Icon("\uE718","Закрепить",()=>Pin(!pinned),21,12));
        if(!App.Preview)Commands.Children.Add(PullButton(Icon("\uE7A8","Снимок области",Snip,21,12),SnipPart));
        Commands.Children.Add(Icon("\uE921","Свернуть",ClosePanel,19,11));
        Commands.Children.Add(Icon("\uE711","Выход",()=>((App)Application.Current).ExitApp(),19,10));
        for(int i=0;i<4;i++) Beat.Children.Add(new Border {Background=Brushes.White,Width=2,Height=6+i%3*3,CornerRadius=new(1),Margin=new(.8,0,.8,0)});
        Transport.Children.Add(PullButton(Icon("\uE8B1","Перемешать",()=>Send("shuffle"),31,14),ShufflePart));
        Transport.Children.Add(likeBtn=Icon("\uEB51","Избранное",Like,31,15));
        Transport.Children.Add(PullButton(Icon("\uE892","Назад",()=>Send("back"),54,17),PreviousPart));
        Transport.Children.Add(playBtn=Icon("\uE768","Пауза или воспроизведение",()=>Send("play"),39,16));
        playBtn.Height=39; playBtn.Foreground=Brushes.Black; playBtn.Background=Brushes.White;
        Transport.Children.Add(PullButton(Icon("\uE893","Вперёд",()=>Send("next"),54,17),NextPart));
        Transport.Children.Add(playerMixer=MixerShortcut());
        Transport.Children.Add(PullButton(Icon("\uE8FD","Плейлист",()=>Page(11),31,15),LikesPart));
        Transport.Children.Add(PullButton(Icon("\uE8EE","Повтор трека",()=>Send("repeat"),31,15),RepeatPart));
        IdleActions.Children.Add(idleBell=Icon("\uEA8F","Уведомления",()=>Page(9),42,15));
        idleTelegram=Icon("\uE724", "Telegram Desktop · Ctrl + Alt + G", OpenTelegram, 42, 16);
        idleTelegram.Foreground=TelegramBlue;
        IdleActions.Children.Add(idleTelegram);
        IdleActions.Children.Add(idleMixer=MixerShortcut());
        IdleActions.Children.Add(PullButton(Icon("\uEB51","Избранное",()=>Page(11),42,15),LikesPart));
        IdleActions.Children.Add(PullButton(Icon("\uE8EF","Инструменты",()=>Page(12),42,15),ToolsPart));
        Timeline.MouseLeftButtonDown+=(_,e)=>Send("seek",e.GetPosition(Timeline).X/Math.Max(1,Timeline.ActualWidth));
        UsageCard.MouseLeftButtonUp+=(_,_)=>Page(3);
        Output.MouseLeftButtonUp+=(_,_)=>Page(27); Output.PreviewMouseWheel+=Wheel;
        InitHover();
        if(App.Preview)InitPreview();
        else
        {
            InitPulls();
            Footer.Cursor=Cursors.Hand; Footer.MouseLeftButtonUp+=(_,_)=>{if(tab==fromPreferences)Page(8);else if(tab==5)Page(0);else if(tab!=1)Page(tab>8?0:12);};
            Island.MouseRightButtonUp+=(_,e)=>{e.Handled=true; Expand(true,8);};
            PreviewKeyDown+=NoteKeys;
        }
        InitMicro();
        Peek.MouseLeftButtonUp+=(_,_)=>ClearClip();
        Notice.MouseLeftButtonUp+=(_,e)=>OpenNotice(e.GetPosition(Notice).X<Notice.ActualWidth-32*Scale);
        Inline.MouseLeftButtonUp+=(_,_)=>OpenNotice(true);
        banner.Tick+=(_,_)=>ClearToast();
        persist.Tick+=(_,_)=>PersistChanges();
        DragOver+=(_,e)=>{e.Effects=e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; e.Handled=true; };
        Drop+=(_,e)=>{ if(e.Data.GetData(DataFormats.FileDrop) is string[] files){App.FileTray.Add(files); Expand(true,4);} };
        App.Media.MediaUpdated+=OnMusic;
        App.Notifications.Toast+=ReceiveNotification;
        InitTelegramDirect();
        if(!App.Preview)pulse.Tick+=(_,_)=>Tick();
        SourceInitialized+=(_,_)=>{ if(!App.Checking) BindKeys(); };
        if(!App.Checking)
        {
            existing=LiveStatus.HasStoreIsland(); Place();
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged+=OnDisplays;
            Loaded+=(_,_)=>{Place(); Watch(); WatchClipboard(); Tick(); pulse.Start(); sensorPulse.Start();};
            StartUpdates();
        }
        sensorPulse.Tick+=(_,_)=>PollCapture();
        ApplyLook(); Page(0); UpdateTime(); Compact(true);
    }

    void InitPreview()
    {
        Title="Прилив · Предпросмотр";
        ShowInTaskbar=ShowActivated=true;
        AllowDrop=false;
        Tabs.Children.Clear();
        Tabs.Children.Add(new Border{Padding=new Thickness(9,0,9,0),Child=T("Просмотр",12,true,Blue)});
        Tabs.Children.Add(Icon("\uE916","Проверить отскок таймера",()=>TryEffect(true),30,14));
        Tabs.Children.Add(Icon("\uE945","Проверить импульс зарядки",()=>TryEffect(false),30,14));
        micBtn.Visibility=camBtn.Visibility=Collapsed;
        Footer.IsHitTestVisible=false;
        PreviewKeyDown+=(_,e)=>{
            if(e.Key!=Key.Escape)return;
            e.Handled=true;
            Close();
        };
        // Keep the compact clock live without polling sensors or services.
        pulse.Interval=TimeSpan.FromSeconds(1);
        pulse.Tick+=(_,_)=>{
            UpdateTime();
            if(S.IdleDim && form==Form.Compact)DisplaySnow();
        };
        Place();
        Loaded+=(_,_)=>{Place();pulse.Start();Focus();};
    }

    async void TryEffect(bool timer)
    {
        if(!App.Preview || form!=Form.Open)return;
        ClosePanel();
        await Task.Delay(CloseMs+200);
        if(closed || form!=Form.Compact || !IsVisible)return;
        if(timer)TimerPop();else ChargePulse();
    }

    internal void Expand(bool stay,int index=0)
    {
        if(closed || moving)return;
        landing.Stop();
        if(hidden){Show();hidden=false;}
        PauseBanners();
        Pin(stay); Shape(Form.Open,424,352);
        if(index!=0 || tab!=0)Page(index);
        PumpBanners();
        if(stay && !App.Checking) Activate();
    }
    void Pin(bool on)
    {
        pinned=on; pinBtn.Content=on?"\uE77A":"\uE718"; pinBtn.Foreground=on?Brushes.White:Gray;
        pinBtn.ToolTip=on?"Открепить":"Закрепить";
    }
    void ClosePanel()
    {
        if(pull?.Origin==null)CancelPull();
        hoverSeam.Stop();
        blockHover=Island.IsMouseOver;
        PauseBanners();
        Keyboard.ClearFocus();Pin(false);
        ClearSeenTelegram();
        // Keep the actual page on screen as it shrinks. Rebuild Home on the next visit.
        if(tab==5){LeaveNotes();RefreshNotes();}
        Compact(false,true);PumpBanners();
    }
    void ApplyLook()
    {
        SetTints();
        Island.Background=Brushes.Transparent;
        UpdateGlass();
        Wallpaper.Background=null;
        if(S.Photo.Length>0)
        {
            try
            {
                var pic=new BitmapImage();pic.BeginInit();
                pic.UriSource=new Uri(S.Photo);
                pic.CacheOption=BitmapCacheOption.OnLoad;pic.DecodePixelWidth=1050;pic.EndInit();pic.Freeze();
                Wallpaper.Background=new ImageBrush(pic){Stretch=Stretch.UniformToFill,Opacity=.48};
            } catch(Exception) { }
        }
    }
}
