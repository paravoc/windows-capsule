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
    readonly ActivityRim rim=new(){IsHitTestVisible=false};
    readonly TranslateTransform nudge=new();
    readonly DispatcherTimer volumeHold=Every(1200);
    readonly CancellationTokenSource widgetsLifetime=new();
    static readonly DependencyProperty SplitProperty=DependencyProperty.Register("SplitAmount",typeof(double),
        typeof(TopWindow),new PropertyMetadata(0d,(d,_)=>((TopWindow)d).UpdateContour()));
    Geometry? outline;
    int extraPage=-1,fromExtra=-1;
    SteamDownloads? steamReader;
    SteamDownload? steamNow;
    long steamNext;
    bool steamBusy;
    int? volumeLevel;
    bool volumeSilent;
    long lastVolumeEvent;
    Color? albumColor;
    byte[]? artwork;

    void InitWidgets()
    {
        Crop.Children.Add(rim);
        ExtraHost.SizeChanged+=(_,_)=>ExtraView.Opacity=Math.Clamp((ExtraHost.ActualWidth-38)/29,0,1);
        if(!App.Checking)monitor.OutputChanged+=OnOutputChanged;
        DateLine.MouseLeftButtonUp+=(_,_)=>{calendarDate=DateTime.Today;Page(17);};
        SteamLink.Click+=(_,_)=>Page(6);
        Power.MouseLeftButtonUp+=(_,_)=>Page(28);
        ChargeLink.Click+=(_,_)=>Page(28);
        WeatherLink.Click+=(_,_)=>Page(29);
        VpnHome.MouseLeftButtonUp+=(_,_)=>Launch("ms-settings:network-vpn");
        volumeHold.Tick+=(_,_)=>EndVolume();
    }

    void StopWidgets()
    {
        monitor.OutputChanged-=OnOutputChanged;
        volumeHold.Stop();
        widgetsLifetime.Cancel();
        widgetsLifetime.Dispose();
        steamReader=null;
        torrentReader=null;
    }

    void SetContour(Geometry g)
    {
        if(!g.IsFrozen)g.Freeze();
        outline=g;
        UpdateContour();
    }

    void UpdateContour()
    {
        if(outline==null)return;
        double split=shownSide || moving || form!=Form.Compact ? 0 : (double)GetValue(SplitProperty);
        Crop.Clip=ActivityRim.Cut(outline,Crop.ActualWidth,Crop.ActualHeight,Scale,split);
        lens.Contour(Island.CornerRadius,Scale,split);
        rim.Outline(Island.CornerRadius,Scale,split);
    }

    void EnableSteam(bool on)
    {
        S.SteamProgress=on;
        steamNext=0;steamReader=null;
        if(!on)ShowTransfer(SteamSnapshot.Empty);
        else PollSteam();
        UpdatePage();
    }

    async void PollSteam()
    {
        if(!S.SteamProgress || steamBusy || closed || App.Checking || Environment.TickCount64<steamNext)return;
        steamBusy=true;
        steamNext=Environment.TickCount64+(steamNow==null?1900:900);
        var reader=steamReader??=new();
        try
        {
            var result=await Task.Run(reader.Poll);
            if(!closed && reader==steamReader && S.SteamProgress && (steamNow!=result.Active || result.Completed.Length!=0))
                ShowTransfer(result);
        }
        catch(Exception)
        {
            if(!closed && reader==steamReader && steamNow!=null)ShowTransfer(SteamSnapshot.Empty);
        }
        finally { steamBusy=false; }
    }

    static string Percent(SteamDownload d)
    {
        if(d.Waiting)return "…";
        if(d.Installing)return "100%";
        if(d.Progress is >0 and <.01)return "<1%";
        return (d.Estimated?"≈":"")+Math.Clamp((int)Math.Floor(d.Progress*100),0,99)+"%";
    }
    static string SteamText(SteamDownload d)
    {
        if(d.Installing)return "Установка";
        if(d.Waiting)return "Загрузка…";
        string text=Percent(d);
        if(d.Remaining is not {} eta)return text;
        int minutes=(int)Math.Ceiling(eta.TotalMinutes);
        string remaining=minutes<=1?"< 1 мин":minutes<60?$"≈ {minutes} мин":$"≈ {minutes/60} ч {minutes%60} м";
        return text+" · "+(d.Estimated?remaining.Replace("≈ ",""):remaining);
    }
    void ShowTransfer(SteamSnapshot snapshot)
    {
        var active=snapshot.Active;
        bool reset=steamNow?.AppId!=active?.AppId;
        steamNow=active;
        RefreshTransfer(reset);
        foreach(var name in snapshot.Completed)
            Toast("Steam","Загрузка завершена",S.Private?"":name,"\uE896",3950);
    }

    void RefreshTransfer(bool reset)
    {
        var torrent=steamNow==null?torrentNow:null;
        rim.Transfer(steamNow?.Progress??torrent?.Progress,Motion,reset);
        SteamLink.Visibility=steamNow!=null || torrent!=null?Visible:Collapsed;
        ShowDeviceSummary();
        SteamLink.Content=steamNow!=null?"↓  "+SteamText(steamNow):torrent!=null?"µTorrent  "+TorrentText(torrent):"";
        SteamLink.Foreground=torrent!=null?Mint:Blue;
        SteamLink.ToolTip=steamNow!=null?steamNow.Name+" · "+SteamText(steamNow):
            torrent!=null?"µTorrent Classic · "+torrent.Count+" загр. · "+TorrentText(torrent):null;
        Compact();
        if(tab==6)UpdatePage();
    }

    void ApplyAlbum()
    {
        Color? tint=S.CoverColors && S.Tint && media.Active?albumColor:null;
        if(tint is Color c)
        {
            var wash=new LinearGradientBrush(Color.FromArgb(74,c.R,c.G,c.B),Color.FromArgb(6,c.R,c.G,c.B),18);
            wash.Freeze();AlbumWash.Background=wash;
            AlbumWash.BeginAnimation(OpacityProperty,Motion?
                new DoubleAnimation(.2,1,TimeSpan.FromMilliseconds(360)){FillBehavior=FillBehavior.Stop}:null);
            var accent=new SolidColorBrush(c);accent.Freeze();
            Fill.Background=accent;
            playBtn.Background=accent;
            foreach(Border bar in Beat.Children)bar.Background=accent;
            SideMusic.Foreground=accent;
        }
        else
        {
            AlbumWash.Background=null;
            Fill.Background=S.Tint?MusicBrush:Brushes.White;
            playBtn.Background=Brushes.White;
            SideMusic.Foreground=S.Tint?Pink:Brushes.White;
            Brush[] colors=[Blue,Violet,Pink,Amber];
            for(int i=0;i<Beat.Children.Count;i++)((Border)Beat.Children[i]).Background=S.Tint?colors[i%colors.Length]:Brushes.White;
        }
    }

    void ChannelWave(int percent)
    {
        if(!S.LiquidVolume || !Motion || hidden || Quiet || closed || Miniature)return;
        rim.Wave(percent/100d,true);
        // Keep the pointer target fixed when a slider is being dragged.
        if(form!=Form.Compact)return;
        var key=sideX==0?TranslateTransform.XProperty:TranslateTransform.YProperty;
        var pulse=new DoubleAnimationUsingKeyFrames{FillBehavior=FillBehavior.Stop};
        int ms=0;
        foreach(double dx in new[]{0,1.35,-1.05,.68,-.31,0})
        {
            pulse.KeyFrames.Add(new LinearDoubleKeyFrame(dx*Scale,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms))));
            ms+=32;
        }
        nudge.BeginAnimation(key,pulse);
    }
    void OnOutputChanged(int percent,bool silent)
    {
        if(Dispatcher.HasShutdownStarted)return;
        Dispatcher.BeginInvoke(()=>
        {
            if(closed || !S.ShowChanges || !S.LiquidVolume || Quiet || hidden || Miniature)return;
            lastVolumeEvent=Environment.TickCount64;
            VolumeChanged(percent,silent);
        });
    }
    void VolumeChanged(int percent,bool silent)
    {
        ChannelWave(silent?0:percent);
        if(form!=Form.Compact)return;
        volumeLevel=percent;volumeSilent=silent;
        Restart(volumeHold);
        Compact();
    }

    void EndVolume()
    {
        volumeHold.Stop();
        volumeLevel=null;
        if(!S.LiquidVolume || !Motion)rim.Wave(0,false);
        Compact();
    }

    double Extras(bool snap,bool mini,bool mic,bool cam,bool messages,bool music,string mode,bool watch)
    {
        bool vpn=S.VpnIndicator && status.Vpn;
        VpnHome.Visibility=vpn?Visible:Collapsed;
        VpnKey.Visibility=SideVpn.Visibility=vpn && !mini?Visible:Collapsed;
        Time.Margin=vpn && !mini?new Thickness(0,0,9,0):default;
        bool temperature=weatherNow!=null && !Detached(WeatherPart) && !mic && !cam && !music && !messages && !watch && mode=="";
        MiniWeather.Visibility=SideWeather.Visibility=temperature?Visible:Collapsed;
        bool volume=!mini && volumeLevel!=null && !Detached(AudioPart);
        bool torrent=steamNow==null && torrentNow!=null;
        bool transfer=!mini && (steamNow!=null || torrent) && !volume && !Detached(TransferPart);
        bool second=!mini && !volume && !transfer && S.SplitActivities && !SideDocked;
        bool separateMusic=second && media.Playing && !Detached(MusicPart) && (mic || cam || mode!="" || messages || watch);
        bool separateMail=second && !separateMusic && messages && (mic || cam || mode!="" || watch);
        bool extra=volume || transfer || separateMusic;
        bool divide=(extra || separateMail) && !SideDocked && S.SplitActivities;
        // Move the existing Telegram target so clicks and unread counts keep their meaning.
        Grid.SetColumn(TelegramChip,separateMail?5:3);
        if(separateMail)TelegramChip.Width=72;
        TelegramChip.Children[0].Visibility=separateMail?Collapsed:Visible;
        ((StackPanel)TelegramChip.Children[1]).Margin=separateMail?new Thickness(7,0,0,0):default;
        if(separateMusic && music)Beat.Visibility=Collapsed;
        else if(music)Beat.Visibility=Visible;
        if(extra)
        {
            extraPage=volume?27:transfer?6:0;
            ExtraArt.Visibility=separateMusic && showingArt?Visible:Collapsed;
            ExtraArt.Background=separateMusic?Cover.Background:null;
            ExtraGlyph.Text=volume?(volumeSilent?"\uE74F":"\uE767"):transfer?"\uE896":"\uE8D6";
            ExtraGlyph.Foreground=transfer?(torrent?Mint:Blue):volume?Mint:Pink;
            ExtraGlyph.Visibility=ExtraArt.Visibility==Visible?Collapsed:Visible;
            ExtraText.Text=volume?(volumeSilent?"Выкл":volumeLevel+"%"):transfer?(torrent?TorrentText(torrentNow!):Percent(steamNow!)):"♫";
            ExtraHost.ToolTip=volume?"Микшер":transfer?SteamLink.ToolTip:media.Title;
            SideExtra.Text=(volume?(volumeSilent?"":"♪ "):"↓ ")+ExtraText.Text;
            SideExtra.ToolTip=ExtraHost.ToolTip;
            SideExtra.Foreground=ExtraGlyph.Foreground;
        }
        else extraPage=-1;
        SideExtra.Visibility=volume || transfer?Visible:Collapsed;
        Tween(ExtraHost,WidthProperty,extra?72:0,235,snap);
        // Never cut an opening panel, a notice or a moving island in two.
        Tween(this,SplitProperty,divide?1:0,divide?240:145,snap);
        return (extra?72:0)+(separateMail?72-(telegram.Unseen>=10?48:42):0);
    }
}
