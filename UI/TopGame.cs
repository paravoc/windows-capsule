using DynamicIsland.Core;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace DynamicIsland.UI;

public partial class TopWindow
{
    UTorrentDownloads? torrentReader;
    UTorrentDownload? torrentNow;
    long torrentNext;
    bool torrentBusy;

    void EnableTorrent(bool on)
    {
        S.TorrentProgress=on;
        torrentNext=0;torrentReader=null;
        if(!on)ShowTorrent(UTorrentSnapshot.Empty);
        else PollTorrent();
        UpdatePage();
    }

    async void PollTorrent()
    {
        if(!S.TorrentProgress || torrentBusy || closed || App.Checking || Environment.TickCount64<torrentNext)return;
        torrentBusy=true;
        torrentNext=Environment.TickCount64+4000;
        var reader=torrentReader??=new();
        try
        {
            var result=await Task.Run(reader.Poll);
            if(!closed && reader==torrentReader && S.TorrentProgress && (torrentNow!=result.Active || result.Completed>0))
                ShowTorrent(result);
        }
        catch(Exception)
        {
            if(!closed && reader==torrentReader && torrentNow!=null)ShowTorrent(UTorrentSnapshot.Empty);
        }
        finally {torrentBusy=false;}
    }

    static string TorrentText(UTorrentDownload d) => d.Waiting?"…":d.Progress<.01?"<1%":
        "≈"+Math.Clamp((int)Math.Floor(d.Progress*100),1,99)+"%";
    void ShowTorrent(UTorrentSnapshot snapshot)
    {
        bool reset=torrentNow==null || snapshot.Active==null;
        torrentNow=snapshot.Active;
        if(steamNow==null)RefreshTransfer(reset);
        else if(tab==6)UpdatePage();
        if(snapshot.Completed>0)Toast("µTorrent Classic",snapshot.Completed==1?"Загрузка завершена":
            "Загрузок завершено · "+snapshot.Completed,"","\uE896",3950);
    }

    void GamePage(StackPanel panel)
    {
        var c=panel.Children;
        var pingButton=B("Пинг  ·  Ctrl + Alt + P  ›",()=>Page(31),155,"Как показать пинг в игре",11.5);
        PullFrom(pingButton,PingPart);
        pingButton.Foreground=S.Tint?Mint:Brushes.White;
        pingButton.Height=26;
        c.Add(Pair(T("Игры и загрузки",17,true),pingButton));
        var options=new UniformGrid{Rows=1,Columns=3};
        options.Children.Add(Switch("Счётчик FPS",S.ShowGameFps,v=>{
            S.ShowGameFps=v;manualGame=excludedGame=0;gameFps=null;Compact();
        }));
        options.Children.Add(Switch("Пинг игры",S.ShowGamePing,v=>{S.ShowGamePing=v;ClearHud();Compact();}));
        var glassOption=Switch(GlassButton(6),S.GlassInGames,SetGameGlass);
        glassOption.ToolTip="Стекло в играх";
        options.Children.Add(glassOption);
        c.Add(options);
        var fps=T("",12,true,Mint);
        var latency=T("",11,true,Gray);
        PullFrom(fps,GamePart);PullFrom(latency,PingPart);
        c.Add(Box(Pair(fps,latency),30));

        var transfers=new UniformGrid{Rows=1,Columns=2};
        c.Add(transfers);
        (TextBlock info,TextBlock progress,ProgressBar bar) DownloadCard(string name,Brush ink,bool enabled,Action<bool> apply)
        {
            var info=T("",11.5,false,Gray);
            var progress=T("",11,true,ink);
            var line=Pair(info,progress);line.Margin=new(5,0,5,0);
            PullFrom(line,TransferPart);
            var bar=new ProgressBar{Minimum=0,Maximum=1,Height=3,Background=Paint("#282D35"),Foreground=ink,
                BorderThickness=new(0),Margin=new(5,6,5,0)};
            PullFrom(bar,TransferPart);
            var card=Box(new StackPanel{Children={Switch(name,enabled,apply),line,bar}},69,6);
            card.Margin=new(2,3,2,2);
            transfers.Children.Add(card);
            return (info,progress,bar);
        }
        var steam=DownloadCard("Steam",Blue,S.SteamProgress,EnableSteam);
        var torrent=DownloadCard("µTorrent Classic",Mint,S.TorrentProgress,EnableTorrent);
        torrent.info.ToolTip="Оценка по последнему сохранению µTorrent. Для нескольких загрузок показан средний процент.";
        var cpu=T("",11.5,true);var net=T("",11.5,true);var session=T("",11,false,Gray);
        PullFrom(cpu,CpuPart);PullFrom(net,NetworkPart);PullFrom(session,UsagePart);
        c.Add(Box(Pair(cpu,net),27));
        c.Add(session);
        c.Add(Row(B("Перерыв через 30 минут",()=>Remind(30,"Пора отдохнуть от экрана"),201),B("Итоги дня",()=>Page(3),110)));
        refresh=()=>{
            steam.info.Text=!S.SteamProgress?"Отключено":steamNow==null?"Нет загрузок":steamNow.Name;
            steam.progress.Text=steamNow is {} d?"  "+SteamText(d):"";
            steam.bar.Value=steamNow?.Progress??0;
            steam.bar.IsIndeterminate=steamNow?.Waiting==true;
            steam.info.ToolTip=steamNow==null?null:SteamLink.ToolTip;
            steam.progress.ToolTip=steamNow?.Estimated==true?"Оценка между обновлениями счётчиков Steam":null;
            torrent.info.Text=!S.TorrentProgress?"Отключено":torrentNow==null?"Нет загрузок":
                torrentNow.Count==1?"Идёт загрузка":"Загрузок · "+torrentNow.Count;
            torrent.progress.Text=torrentNow is {} t?"  "+TorrentText(t):"";
            torrent.bar.Value=torrentNow?.Progress??0;
            torrent.bar.IsIndeterminate=torrentNow?.Waiting==true;
            fps.Text=!S.ShowGameFps?"Счётчик FPS выключен":gameFps.HasValue?$"{gameFps} FPS   ·   {(status.ReportedFps.HasValue?"VODKA":foreground)}":
                status.GamePid!=0?(frames.Problem==""?"Считаю кадры…":frames.Problem):"Ctrl + Alt + F   ·   включить в игре";
            latency.Text=!S.ShowGamePing?"":GameMilliseconds is int ms?$"   {ms} мс":
                S.PingAreas.Count>0?"   Областей · "+S.PingAreas.Count:"   Пинг  ·  из игры";
            cpu.Text=$"ЦП   {(status.Cpu<0?"…":status.Cpu+"%")}     ОЗУ   {status.Ram}%";
            net.Text=$"↓ {status.Download:F1} МБ/с     ↑ {status.Upload:F1} МБ/с";
            session.Text="  "+foreground+"    ·    "+Short((int)(DateTime.Now-sessionStart).TotalSeconds);
        };
    }
}
