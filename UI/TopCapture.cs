using DynamicIsland.Core;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using static System.Windows.Visibility;

namespace DynamicIsland.UI;

public partial class TopWindow
{
    ClipboardStatus? clipboard;
    void WatchClipboard()
    {
        ClearClip();
        clipboard?.Dispose();clipboard=null;
        if(!App.Checking && S.ShowClipboard && host!=null)
            clipboard=new ClipboardStatus(host.Handle,ShowClip,()=>status.Capture){Private=S.PrivateClipboard};
    }

    readonly DispatcherTimer sensorPulse=Every(140);
    bool checkingSensors, captureReady;
    string lightKey="",lastDevice="",lastMode="";
    DateTime showOwnerUntil;
    static readonly SolidColorBrush Gray=Paint("#ABABB1"), Amber=Paint("#FF9F14"), Green=Paint("#51D987");
    static readonly SolidColorBrush Blue=Paint("#60B6FF"), Mint=Paint("#3BEA98"), Violet=Paint("#B099FF"), Pink=Paint("#FF7498");
    static readonly SolidColorBrush[] MicColors=[Mint,Amber,Blue,Pink,Violet];
    static readonly SolidColorBrush[] TabColors=[Blue,Amber,Violet,Mint,Blue,Paint("#FFCF65"),Green,Paint("#FFCA57"),Paint("#ABC5EC")];
    static SolidColorBrush MicTint=>MicColors[Math.Clamp(S.MicColor,0,MicColors.Length-1)];
    static readonly LinearGradientBrush MusicBrush=new(Pink.Color,Paint("#8745ED").Color,55);
    static string Names(string[] apps)=>string.Join(", ",apps);
    static string ShortOwner(string[] apps)=>apps.Length==0?"":(apps.FirstOrDefault(x=>x=="Handy")??apps[0])+(apps.Length>1?" +"+(apps.Length-1):"");
    async void PollCapture()
    {
        if(checkingSensors || closed || App.Checking)return;
        checkingSensors=true;
        try
        {
            var next=await Task.Run(monitor.ReadCapture);
            if(!closed){ApplyCapture(next);captureReady=true;}
        }
        catch(Exception){ /* A detached device can disappear between enumerations. */ }
        finally {checkingSensors=false;}
    }
    void ApplyCapture(CaptureStatus next)
    {
        var old=status.Capture;
        if(old.Mic==next.Mic && old.Camera==next.Camera && old.ActiveMuted==next.ActiveMuted &&
            old.MicStopped==next.MicStopped && old.CameraStopped==next.CameraStopped &&
            next.Microphones.SequenceEqual(old.Microphones) && next.Cameras.SequenceEqual(old.Cameras))return;
        status=status with {Mic=next.Mic,Camera=next.Camera,Capture=next};
        RefreshCapture();RefreshNoticeSensors();Compact();
        if(form==Form.Open && tab==10)UpdatePage();
    }
    void SetTints()
    {
        DownloadRate.Foreground=S.Tint?Mint:Gray;
        Ram.Foreground=S.Tint?Violet:Gray;
        Output.Foreground=S.Tint?Blue:Gray;
        Power.Foreground=S.Tint?Amber:Gray;
        ProgramTime.Foreground=S.Tint?Blue:Brushes.White;
        ProgramSymbol.Foreground=S.Tint?Blue:Gray;
        RefreshNotes();
        Brush[] idleColors = [Amber, TelegramBlue, Blue, Pink, Violet];
        for(int i=0;i<IdleActions.Children.Count;i++)
            ((Button)IdleActions.Children[i]).Foreground=S.Tint && i < idleColors.Length ? idleColors[i] : Gray;
        playerMixer.Foreground=idleMixer.Foreground=S.Tint?Blue:Brushes.White;
        playerMixer.Background=idleMixer.Background=Paint(S.Tint?"#162C42":"#29292D");
        if(!showingArt)Cover.Background=S.Tint?MusicBrush:Paint("#222225");
        ApplyAlbum();
        ShowDeviceSummary();
        MicCore.Fill=MicLine.Stroke=AltMic.Foreground=MicTint;
        MicShape.Visibility=S.MicSymbol==0?Visible:Collapsed;
        AltMic.Visibility=S.MicSymbol==0?Collapsed:Visible;
        AltMic.Text=S.MicSymbol==1?"\uE9D9":"\uE91F";
        lightKey="";
        RefreshCapture();
    }
    void RefreshCapture()
    {
        var c=status.Capture;
        bool mic=status.Mic,cam=status.Camera;
        var owner=mic?ShortOwner(c.Microphones):cam?ShortOwner(c.Cameras):"";
        var key=$"{mic}/{cam}/{owner}";
        if(lastDevice!=key)
        {
            lastDevice=key;
            showOwnerUntil=DateTime.Now.AddSeconds(3);
            if((mic || cam) && currentBanner?.Kind is BannerKind.Transient or BannerKind.Clipboard)ClearToast();
        }
        micBtn.Foreground=mic?MicTint:status.Muted?Paint("#FF8073"):Gray;
        micBtn.Content=mic?c.ActiveMuted==true?"\uEC54":"\uE720":status.Muted?"\uEC54":"\uE720";
        micBtn.ToolTip=mic?"Микрофон · "+(c.Microphones.Length>0?Names(c.Microphones):"используется"):"Звук и микрофон";
        camBtn.Foreground=cam?Green:Gray;
        camBtn.ToolTip=cam?"Камера · "+(c.Cameras.Length>0?Names(c.Cameras):"используется"):"Камера и Bluetooth";
        var color=mic?MicTint:Green;
        bool active=mic||cam;
        PeekDot.Visibility=active?Visible:Collapsed;PeekDot.Fill=color;
        NoticeDot.Visibility=active?Visible:Collapsed;NoticeDot.Fill=color;
        if(active && SensorCard.Visibility!=Visible && Motion)
            SensorCard.BeginAnimation(OpacityProperty,new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(205)));
        SensorCard.Visibility=active?Visible:Collapsed;
        SensorGlyph.Text=mic?"\uE720":"\uE722";
        SensorGlyph.Foreground=SensorMode.Foreground=color;
        SensorCard.Background=new SolidColorBrush(Color.FromArgb(34,color.Color.R,color.Color.G,color.Color.B));
        SensorName.Text=Names(c.Microphones.Concat(c.Cameras).Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
        if(SensorName.Text.Length==0)SensorName.Text="Приложение не определено";
        SensorMode.Text=cam && mic?"Микрофон и камера":mic?c.ActiveMuted==true?"Микрофон заглушён":"Микрофон активен":"Камера активна";
        ShowNoteRows();
        TrackRow.Height=new GridLength(active?39:58);
        TrackSeek.Height=new GridLength(active?19:26);
        Cover.Height=Cover.Width=active?37:52;
        playBtn.Height=playBtn.Width=active?28:39;
    }
    void LightsFor(bool mic,bool cam,bool idle,bool snap)
    {
        var key=$"{mic}/{cam}/{idle}/{S.MicColor}/{status.Capture.ActiveMuted}/{S.Tint}/{Running}/{Quiet}/{GameGlass}/{Motion}";
        if(key==lightKey && !snap)return;
        lightKey=key;
        Mic.Visibility=mic?Visible:Collapsed; Cam.Visibility=cam?Visible:Collapsed;
        CrossMic.Visibility=mic && status.Capture.ActiveMuted==true?Visible:Collapsed;
        Cam.Margin=new Thickness(mic?4:0,0,0,0);
        Beat.Visibility=idle?Collapsed:Visible;
        Sun.Visibility=mic||cam?Visible:Collapsed;
        Sun.Margin=mic||cam?new Thickness(0,0,-2,-12):new Thickness(0,0,2,-10);
        if(!mic && !cam){Sun.RenderTransform=Transform.Identity;return;}
        var b=mic?MicTint:Green;
        var color=b.Color;
        var halo=new RadialGradientBrush();
        halo.GradientStops.Add(new GradientStop(Color.FromArgb(180,color.R,color.G,color.B),0));
        halo.GradientStops.Add(new GradientStop(Color.FromArgb(68,color.R,color.G,color.B),.36));
        halo.GradientStops.Add(new GradientStop(Color.FromArgb(0,color.R,color.G,color.B),1));
        halo.Freeze();Aura.Fill=halo;Beacon.Fill=b;
        var pulse=new ScaleTransform();
        Sun.RenderTransformOrigin=new Point(.5,.5);Sun.RenderTransform=pulse;
        if((mic||cam) && Motion && !snap && !GameGlass)
        {
            var breathe=new DoubleAnimation(.91,1.08,TimeSpan.FromMilliseconds(890))
                {AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever,EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut}};
            pulse.BeginAnimation(ScaleTransform.ScaleXProperty,breathe);
            pulse.BeginAnimation(ScaleTransform.ScaleYProperty,breathe);
        }
    }
    readonly SnowScene snow=new();
    bool busyStrip;
    void DisplaySnow()
    {
        UpdateGlass();
        bool show=S.Snow && !hidden && !closed && !GameGlass;
        if(show)
        {
            snow.Forecast=S.WeatherScene?weatherNow:null;
            snow.Options(S.Atmosphere,S.SkyStrength,S.SkyLightning,S.SkySparkles,
                status.GamePid!=0 || (!status.Power && status.Battery is >=0 and <25),
                form==Form.Open && tab!=0,MiniWeather.Visibility==Visible,S.Photo!=""?.25:1,GlassEnabled);
        }
        snow.Set(show,show && Motion,Scale,busyStrip || form!=Form.Compact);
        bool rest=form==Form.Compact && !busyStrip && !moving && !Island.IsMouseOver && !hidden;
        if(!rest)lastActivityAt=Environment.TickCount64;
        bool dim=rest && S.IdleDim && Environment.TickCount64-lastActivityAt>20000;
        Tween(Island,OpacityProperty,dim?.93:1,dim?960:150,!Motion);
    }
    long lastActivityAt=Environment.TickCount64;
    void Compact(bool snap=false,bool force=false)
    {
        bool mini=moving;
        var c=status.Capture;
        bool mic=status.Mic,cam=status.Camera;
        bool music=!mini && media.Playing && !Detached(MusicPart) && !mic && !cam;
        bool timer=Running && !Detached(TimerPart);
        LightsFor(mic,cam,!music,snap);
        var now=DateTime.Now;
        bool fps=S.ShowGameFps && gameFps>0 && status.GamePid!=0;
        bool hasPing=GameMilliseconds>0;
        var owner=mic?ShortOwner(c.Microphones):cam?ShortOwner(c.Cameras):"";
        bool name=S.ShowNames && owner!="" && (now<showOwnerUntil || (!timer && !fps && !hasPing));
        bool recentMic=c.MicStopped>c.CameraStopped;
        var stopped=recentMic?c.MicStopped:c.CameraStopped;
        var last=recentMic?c.RecentMic:c.RecentCamera;
        bool done=S.ShowNames && !cam && !mic && last!="" && now>=stopped && (now-stopped).TotalMilliseconds<1050;
        string text=name?owner:done?last:timer?TimerText:fps?$"{gameFps} FPS":hasPing?"":Quiet?"Тише":"";
        string mode=name?"owner":done?"done":timer?"time":fps?"fps":hasPing?"ping":Quiet?"quiet":"";
        bool watch=stopwatch.IsRunning && !mini && !Detached(WatchPart);
        if(mode=="" && !mini && !watch && !mic && !cam && !music && status.GamePid==0 && compactNote!=null)
        {
            text=compactNote.Title;
            mode="note";
        }
        bool note=mode=="note";
        bool messages=!mini && TelegramEnabled && telegram.Unseen>0;
        ActivityEnd.Visibility=mic || cam || music?Visible:Collapsed;
        TelegramChip.Visibility=messages?Visible:Collapsed;
        TelegramChip.Width=telegram.Unseen>=10?48:42;
        TelegramCount.Text=messages?telegram.Unseen.ToString():"";
        TelegramGlyph.Foreground=S.Tint?TelegramBlue:Brushes.White;
        if(mini)text=mode="";
        busyStrip=watch || mic || cam || music || messages || mode!="" || (!mini && status.GamePid!=0);
        bool timerArc=mode=="time" && !mic && !cam && !music;
        MiniTimer.Visibility=timerArc?Visible:Collapsed;
        if(timerArc)
        {
            MiniSweep.Stroke=S.Tint?Amber:Brushes.White;
            MiniSweep.Data=Ring(Math.Clamp((int)Math.Round(100d*Remaining/DurationSeconds),1,100));
        }
        var accent=name?(mic?MicTint:Green):done?Gray:timer?Amber:fps?Mint:Violet;
        ActivityIcon.FontFamily=note?Symbols:FontFamily;
        ActivityIcon.FontSize=note?11:14;
        ActivityIcon.Foreground=note?NoteInk:S.Tint || name?accent:Gray;
        ActivityIcon.Text=note?"\uE718":mini||name||timerArc?"":done?"✓":timer?"◷":fps||hasPing?"":Quiet?"☾":"";
        ActivityText.Foreground=done?Gray:name || (mode=="fps" && S.Tint)?accent:Brushes.White;
        ActivityTitles.Width=note?pinTextWidth:double.NaN;
        ActivityText.MaxWidth=note?125:140;
        ActivityText.FontFamily=name||done||note?FontFamily:Time.FontFamily;
        ActivityText.Text=text;
        Title=mode=="fps"?"Прилив · "+text:"Прилив";
        double middle=text.Length==0?0:note?pinTextWidth+29:mode=="fps"?79:timerArc?64:name||done?Math.Clamp(text.Length*8+(done?31:24),66,165):Math.Max(92,text.Length*8+27);
        bool ping=PaintPing(mode is "fps" or "ping",fps);
        if(ping)middle+=fps?44:62;
        bool quick=snap || (!force && form!=Form.Compact);
        var total=middle+DisplayWatch(watch,quick || mini);
        double width=120+(total>0?total-1.333333:0)+(!mini && mic && cam?16:0);
        if(total>0 && !mic && !cam && !music)width-=timerArc?22:43;
        if(messages)width+=TelegramChip.Width-(total==0 && !mic && !cam && !music?22:0);
        width+=Extras(quick,mini,mic,cam,messages,music,mode,watch);
        if(mode!=lastMode || quick)
        {
            EndPinSlide();
            lastMode=mode;
            if(!quick && Motion && middle>0)
                Activity.BeginAnimation(OpacityProperty,new DoubleAnimation(.05,1,TimeSpan.FromMilliseconds(215)));
            else Activity.BeginAnimation(OpacityProperty,null);
        }
        Tween(Activity,WidthProperty,middle,262,quick || mini);
        Tween(Strip,WidthProperty,width,mini?FoldMs:262,quick,!mini);
        Tween(Capsule,WidthProperty,width*Scale,mini?FoldMs:262,quick,!mini);
        Capsule.Height=34*Scale;
        SideActivity.Visibility=text.Length>0?Visible:Collapsed;
        SideTimer.Visibility=timerArc?Visible:Collapsed;
        SideActivity.Text=text;
        SideActivity.ToolTip=text;
        SideActivity.Foreground=ActivityText.Foreground;
        SideWatch.Visibility=watch?Visible:Collapsed;
        SideSensors.Visibility=mic||cam||music?Visible:Collapsed;
        SideMic.Visibility=mic?Visible:Collapsed;
        SideMic.Foreground=status.Capture.ActiveMuted==true?Gray:MicTint;
        SideCam.Visibility=cam?Visible:Collapsed;
        SideMusic.Visibility=music?Visible:Collapsed;
        SideTelegram.Visibility=messages?Visible:Collapsed;
        compactWidth=SideDocked?50:width;
        compactHeight=SideDocked?Math.Max(76,48+(text.Length>0?19:0)+(ping?15:0)+(watch?20:0)+(mic||cam||music?25:0)+(messages?23:0)+
            (SideExtra.Visibility==Visible?20:0)+(SideVpn.Visibility==Visible?14:0)+(SideWeather.Visibility==Visible?15:0)):34;
        SideCapsule.Width=50*Scale;
        SideCapsule.Height=compactHeight*Scale;
        if(force || form==Form.Compact)Shape(Form.Compact,compactWidth,compactHeight,snap);
    }
}
