using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DynamicIsland.Core;
using static System.Windows.Visibility;

namespace DynamicIsland.UI;

public partial class TopWindow
{
    readonly GameFrames frames=new();
    int? gameFps;
    uint manualGame,excludedGame;
    void ChooseGame()
    {
        uint pid=LiveStatus.ForegroundPid();
        if(pid==0)return;
        bool enable=!(S.ShowGameFps && (manualGame==pid || status.GamePid==pid && gameFps>0));
        if(enable){manualGame=pid;excludedGame=0;S.ShowGameFps=true;}
        else{manualGame=0;excludedGame=pid;}
        gameFps=null;ClearHud();
        Change();Compact();
        Toast("Игра",enable?"FPS для текущего окна":"Счётчик FPS выключен","","\uE7FC",1250);
    }
    static string Clock(double seconds) => TimeSpan.FromSeconds(Math.Max(0,seconds)).ToString(seconds>=3600?@"h\:mm\:ss":@"m\:ss");
    static string Short(int seconds)=>seconds>=3600?$"{seconds/3600} ч {seconds%3600/60} мин":seconds>=60?$"{seconds/60} мин":$"{seconds} с";
    int currentSeconds;
    DateTime sessionStart=DateTime.Now;
    readonly float[] levels=new float[AudioVisualizerService.BarCount];
    readonly DispatcherTimer musicFrames=Every(65);
    bool showingArt;
    string album="";
    private void OnMusic(MediaInfo song)
    {
        if(closed)return;
        var id=song.Title+" · "+song.Artist;
        if(song.Playing && lastSong!=id)
        {
            if(lastSong!="" && S.MusicAlerts && form==Form.Compact) Toast("Сейчас играет",song.Title,song.Artist,"\uE8D6",2650);
            lastSong=id;S.Tracks++;
        }
        media=song;
        SyncMusicFrames();
        Playing.Visibility=song.Active?Visible:Collapsed;
        NoSong.Visibility=song.Active?Collapsed:Visible;
        ShowNoteFooter();
        Song.Text=song.Title;Artist.Text=string.IsNullOrWhiteSpace(song.Artist)?song.Aumid:song.Artist+" · "+song.Aumid.Split('!')[0].Replace(".exe","");
        playBtn.Content=song.Playing?"\uE769":"\uE768";
        if(album!=id || !ReferenceEquals(artwork,song.Art))
        {
            album=id;artwork=song.Art;
            ImageSource? src=null;
            if(song.Art!=null)try{
                using var buffer=new MemoryStream(song.Art);
                var pic=new BitmapImage();pic.BeginInit();pic.CacheOption=BitmapCacheOption.OnLoad;
                pic.DecodePixelWidth=160;pic.StreamSource=buffer;pic.EndInit();pic.Freeze();src=pic;
            }catch(Exception){}
            showingArt=src!=null;
            Cover.Background=src==null?(S.Tint?MusicBrush:Paint("#222225")):new ImageBrush(src){Stretch=Stretch.UniformToFill};
            CoverNote.Visibility=src==null?Visible:Collapsed;
            albumColor=showingArt?AlbumColorExtractor.Extract(song.Art!):null;
            ApplyAlbum();
        }
        likeBtn.Foreground=S.Likes.Contains(id)?Paint("#F46982"):Gray;
        DrawPosition();Compact();
    }
    void SyncMusicFrames()
    {
        bool play=media.Playing && !App.Checking && !GameGlass && !closed;
        if(play && S.ShowVisualizer && !App.Visualizer.Running)App.Visualizer.Start();
        if((!play || !S.ShowVisualizer) && App.Visualizer.Running)App.Visualizer.Stop();
        if(play!=musicFrames.IsEnabled)musicFrames.IsEnabled=play;
    }
    void Bars(object? sender,EventArgs e)
    {
        if(!media.Playing || hidden || Beat.Visibility!=Visible || form!=Form.Compact)return;
        if(S.ShowVisualizer)App.Visualizer.GetTargets(levels);
        int i=0;
        foreach(Border bar in Beat.Children)
        {
            double progress=S.ShowVisualizer && App.Visualizer.Running?Math.Clamp(levels[i*4],0,1):
                (.5+.5*Math.Sin(Environment.TickCount64*.011+i*2.35));
            bar.Height=3+progress*13;i++;
        }
    }
    void Like()
    {
        string id=media.Title+" · "+media.Artist;
        if(!S.Likes.Remove(id)) S.Likes.Insert(0,id);
        likeBtn.Foreground=S.Likes.Contains(id)?Paint("#FF6982"):Gray;Change();
    }
    async void Send(string key,double fraction=0)
    {
        if(App.Checking)return;
        if(!await App.Media.Send(key,fraction))Toast("Плеер","Команда недоступна для этого плеера");
    }
    void DrawPosition()
    {
        if(!media.Active)return;
        var pos=media.Pos+(media.Playing && media.PosAt.Year>2000?(DateTime.Now-media.PosAt).TotalSeconds:0);
        pos=Math.Clamp(pos,0,Math.Max(0,media.Dur));
        Elapsed.Text=Clock(pos);LengthText.Text=Clock(media.Dur);
        Fill.Width=media.Dur>0?(Timeline.ActualWidth>0?Timeline.ActualWidth:286)*pos/media.Dur:0;
    }
    void UpdateTime()
    {
        var now=DateTime.Now;
        SetClock(now.ToString("HH:mm"));
        DateLine.Text=now.ToString("dddd, d MMMM");
        if(S.Day!=now.ToString("yyyyMMdd"))
        {
            S.Day=now.ToString("yyyyMMdd"); S.Usage.Clear(); S.TimerCount=S.Tracks=0;sessionStart=now;
        }
        if(S.TimerUntil<=now)TimerStep();
        CheckNoteReminders(now);
        if(S.Reminder<=now)
        {
            S.Reminder=null;Change();
            Toast("Напоминание",S.ReminderText.Length==0?"Проверь заметку":S.ReminderText,"","\uE823",7400,true);
            S.ReminderText="";
        }
        if(S.QuietUntil!=default && now>=S.QuietUntil) { S.QuietUntil=default; if(tab==2) Page(2); }
        if(form==Form.Open)UpdatePage();
        DrawPosition();
    }
    async void Tick()
    {
        if(closed || reading || App.Checking)return;
        reading=true;
        try
        {
            UpdateTime();
            PollDevices();
            PollSteam();
            PollTorrent();
            PollWeather();
            RemindTelegram(DateTimeOffset.Now);
            var metrics=(form==Form.Open && tab==6) || Detached(CpuPart);
            bool enabled=S.ShowGameFps,pingEnabled=S.ShowGamePing,glassGames=S.GlassInGames;
            uint manual=manualGame,excluded=excludedGame;
            var sample=await Task.Run(()=>monitor.Read(metrics,enabled || pingEnabled || glassGames,manual,pingEnabled));
            bool Obsolete()=>closed || enabled!=S.ShowGameFps || pingEnabled!=S.ShowGamePing ||
                glassGames!=S.GlassInGames || manual!=manualGame || excluded!=excludedGame;
            if(Obsolete())return;
            if(excluded!=0 && sample.GamePid==excluded)sample=sample with{GamePid=0,ReportedFps=null,ReportedPing=null};
            if(tickNo++%16==0)
            {
                bool other=LiveStatus.HasStoreIsland();
                if(existing!=other){existing=other;Place();}
            }
            if(tickNo%60==0 && S.TrackUsage) Change();
            bool hide=S.FullScreen && sample.Fullscreen && sample.GamePid==0 && !moving;
            if(hide!=hidden)
            {
                hidden=hide;
                if(hidden){ClosePanel();Hide();}else { Show();DisplaySnow();PumpBanners(); }
            }
            // Recover visibility before waiting for a frame provider to warm up.
            if(sample.GamePid!=0 && host!=null && !hidden)
                GameOverlay.EnsureAbove(host.Handle,sample.GamePid);
            var fps=await Task.Run(()=>enabled?frames.Sample(sample):frames.Sample(0));
            if(Obsolete())return;
            gameFps=fps;
            if(captureReady)sample=sample with {Mic=status.Mic,Camera=status.Camera,Capture=status.Capture};
            ApplySample(sample);
        }
        catch(Exception ex){if(tickNo==0) AppLog.WriteException("System indicators",ex);}
        finally {reading=false;}
    }
    static Geometry Ring(int percent)
    {
        double f=Math.Clamp(percent,0,100)/100d, a=Math.PI*2*f;
        var end=new Point(17.5+15*Math.Sin(a),17.5-15*Math.Cos(a));
        return f>=1?new EllipseGeometry(new Point(17.5,17.5),15,15):
            new PathGeometry([new PathFigure(new Point(17.5,2.5),[new ArcSegment(end,new Size(15,15),0,f>.5,SweepDirection.Clockwise,true)],false)]);
    }
    void ApplySample(Readout next)
    {
        var now=DateTime.Now;
        if(primed && S.ShowChanges && S.LiquidVolume && !Quiet && !hidden && !Miniature && !App.Checking &&
            Environment.TickCount64-lastVolumeEvent>625 && next.Volume>=0 && status.Volume>=0 && next.Speakers==status.Speakers &&
            (next.Volume!=status.Volume || next.Silent!=status.Silent))
            VolumeChanged(next.Volume,next.Silent);
        if(primed && S.ShowChanges && form==Form.Compact && !next.Mic && !next.Camera && !App.Checking)
        {
            if(status.Power!=next.Power && next.Battery>=0)
                Toast("Батарея",next.Power?"Зарядка подключена":"Питание от батареи",next.Battery+"%","\uE945");
            else if(next.Battery>=0 && next.Battery<=20 && status.Battery>20 && !next.Power)
                Toast("Батарея","Пора подключить зарядку",next.Battery+"%","\uEBA0",4200,true);
            else if(next.Speakers!=status.Speakers && next.Speakers.Length>0) Toast("Звук",next.Speakers,"Устройство вывода","\uE7F5");
            else if(!S.LiquidVolume && (next.Silent!=status.Silent || next.Volume!=status.Volume)) Toast("Громкость",next.Silent?"Звук выключен":next.Volume+"%","", "\uE767",1300);
            else if(next.Caps!=status.Caps) Toast("Клавиатура",next.Caps?"Caps Lock включён":"Caps Lock выключен","","\uE765",1250);
            else if(next.Layout!=status.Layout && next.Layout.Length>0 && status.Layout.Length>0) Toast("Раскладка",next.Layout,"","\uE765",1150);
            else if(next.Drives.Except(status.Drives).FirstOrDefault() is string added)Toast("Накопитель","Подключён диск "+added,"","\uE88E");
            else if(status.Drives.Except(next.Drives).FirstOrDefault() is string removed)Toast("Накопитель","Отключён диск "+removed,"","\uE88E");
        }
        ChargeEdge(next);
        bool gameChanged=(status.GamePid!=0)!=(next.GamePid!=0);
        primed=true;status=next;
        if(gameChanged && form!=Form.Compact)DisplaySnow();
        ReadHud(next);
        SyncSatellites();
        RefreshCapture();
        DownloadRate.Text=$"↓ {next.Download:F1} МБ/с";
        Ram.Text=$"ОЗУ {next.Ram}%";
        Power.Text=next.Battery<0?"От сети":(next.Power?"⚡ ":"▰ ")+next.Battery+"%";
        Output.Text=next.Silent?"Звук выкл.":next.Volume<0?"":"◉  "+next.Volume+"%";
        if(next.Program!="" && next.Program!=foreground)
        {
            foreground=next.Program;sessionStart=now;
            ProgramIcon.Source=null;ProgramSymbol.Visibility=Visible;
            if(!App.Checking)_=FindIcon(foreground);
        }
        string name=foreground.Length==0?"Рабочий стол":foreground;
        if(now>=lastMeasure.AddSeconds(1))
        {
            int steps=(int)(now-lastMeasure).TotalSeconds;
            if(S.TrackUsage && name!="Перерыв" && steps<=4)S.Usage[name]=S.Usage.GetValueOrDefault(name)+steps;
            lastMeasure=lastMeasure.AddSeconds(steps);
        }
        currentSeconds=S.Usage.GetValueOrDefault(name);
        ProgramName.Text=name=="explorer"?"Проводник":name;
        ProgramTotal.Text=S.TrackUsage?"сегодня "+Short(currentSeconds):"текущее приложение";
        ProgramTime.Text=(now-sessionStart).ToString(@"hh\:mm\:ss");
        Compact();
        if(form==Form.Open)UpdatePage();
    }
    async Task FindIcon(string name)
    {
        if(name is "" or "Перерыв")return;
        var icon=await Task.Run(()=>AppIconResolver.Resolve(name));
        if(closed || name!=foreground || icon==null)return;
        ProgramIcon.Source=icon;
        ProgramSymbol.Visibility=Collapsed;
    }
    void MuteMic()
    {
        if(App.Checking)return;
        if(!LiveStatus.Adjust(true)) Toast("Микрофон","Нет доступного микрофона",important:true);
        else Toast("Микрофон для связи",status.Muted?"Микрофон включён":"Микрофон выключен",status.Input,"\uE720",1600,true);
    }
    void Wheel(object sender,MouseWheelEventArgs e)
    {
        if(!App.Checking)LiveStatus.Adjust(false,status.Volume+Math.Sign(e.Delta)*4);
        e.Handled=true;
    }
    FileSystemWatcher? downloads;
    void Watch()
    {
        downloads?.Dispose();downloads=null;
        if(!S.MonitorDownloads || App.Checking)return;
        var dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Downloads");
        if(!Directory.Exists(dir))return;
        try
        {
            downloads=new FileSystemWatcher(dir){NotifyFilter=NotifyFilters.FileName};
            downloads.Renamed+=(_,e)=>{
                if(e.OldName?.EndsWith(".crdownload",StringComparison.OrdinalIgnoreCase)==true || e.OldName?.EndsWith(".part",StringComparison.OrdinalIgnoreCase)==true)
                    Dispatcher.BeginInvoke(()=>Toast("Загрузки","Загрузка завершена",S.Private?"":e.Name??"","\uE896"));
            };
            downloads.EnableRaisingEvents=true;
        }catch(Exception){}
    }
    [DllImport("user32")] static extern bool RegisterHotKey(nint wnd,int id,uint mod,uint key);
    [DllImport("user32")] static extern bool UnregisterHotKey(nint wnd,int id);
    HwndSource? host;
    readonly Dictionary<int,Action> keys=new();
    void BindKeys()
    {
        musicFrames.Tick+=Bars;
        host=HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
        host!.AddHook(Hook);
        void KeyBind(int key,Action action){if(RegisterHotKey(host.Handle,key,0x4003,(uint)key))keys[key]=action;}
        KeyBind(0x20,()=>{if(form==Form.Open)ClosePanel();else Expand(true);});
        KeyBind('I',()=>{if(form==Form.Open)ClosePanel();else Expand(true);});
        KeyBind('F',ChooseGame);
        KeyBind('P',SelectPing);
        KeyBind('G',()=>OpenTelegram());
        KeyBind('T',ToggleTimer); KeyBind('M',MuteMic);KeyBind('K',()=>Expand(true,12));
        KeyBind('X',Snip);KeyBind('Q',()=>((App)Application.Current).ExitApp());
    }
    nint Hook(nint h,int m,nint w,nint l,ref bool handled)
    {
        if(m==0x312 && keys.TryGetValue((int)w,out var fn)){handled=true;Dispatcher.BeginInvoke(fn);}return 0;
    }
    internal void Finish()
    {
        closed=true;
        pickPing?.Close();
        StopSatellites();
        StopMixer();
        StopDevices();
        StopWidgets();
        hoverSeam.Stop();
        WatchOutsideClicks(false);
        openSound?.Dispose();
        updateTimer.Stop();
        updater.Cancel();
        App.Notifications.Toast-=ReceiveNotification;
        telegramDirect?.Shutdown();
        telegram.Clear();
        CancelDragFrame();landing.Stop();StopInertia();StopReveal();
        snow.Set(false,false,Scale,false);
        foreach(var t in new[]{pulse,banner,persist,musicFrames,timerBeat,watchBeat,pinBeat})t.Stop();
        if(host!=null) { foreach(int id in keys.Keys)UnregisterHotKey(host.Handle,id);host.RemoveHook(Hook); }
        sensorPulse.Stop();clipboard?.Dispose();monitor.Dispose();frames.Dispose();ResetBanners();
        downloads?.Dispose();Microsoft.Win32.SystemEvents.DisplaySettingsChanged-=OnDisplays;
        if(!App.Checking)Save();
    }
}
