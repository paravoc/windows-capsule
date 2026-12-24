using DynamicIsland.Core;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DynamicIsland.UI;

public partial class TopWindow
{
    async Task WidgetProof(Action<bool,string> check, Action<string> snap, string dir)
    {
        S.Animate=S.SteamProgress=S.ShowChanges=S.Tint=S.SplitActivities=true;
        S.LiquidVolume=S.WeatherScene=S.VpnIndicator=S.CoverColors=true;
        OnMusic(new MediaInfo());
        ApplySample(Readout.Empty with{Vpn=true,Volume=46,Battery=92,Download=2.4,Ram=48,Program="Браузер"});
        await SatelliteChecks(check,dir);
        Page(8);UpdateLayout();snap("preferences");
        check(Pages.Content is ScrollViewer{ScrollableHeight:<1},"Preferences fit on one page");
        Page(22);UpdateLayout();
        check(Footer.Text=="←  К настройкам","Settings subpages offer a way back");
        Page(31);snap("ping-settings");
        MixerChecks(check);
        Page(0);UpdateLayout();
        check(idleMixer.IsVisible && !playerMixer.IsVisible && idleMixer.Content is StackPanel row &&
            row.Children.OfType<TextBlock>().Any(label=>label.Text=="Микшер" && label.ActualWidth>0 &&
                label.ActualWidth+label.Margin.Left+label.Margin.Right+.01>=label.DesiredSize.Width && row.ActualWidth<=idleMixer.ActualWidth),
            "Home shows a labeled mixer shortcut without media");
        idleMixer.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        check(tab==27 && mixer!=null,"One click opens the mixer from Home");
        snap("mixer");
        DeviceChecks(check,snap);
        calendarDate=DateTime.Today.AddDays(1);
        var reminder=new IslandNote{Text="Заехать за посылкой",RemindAt=calendarDate.AddHours(18)};
        S.Notes.Add(reminder);
        Page(17);snap("calendar");
        check(FirstCell(new(2024,2,1))==new DateTime(2024,1,29) && FirstCell(new(2025,9,1)).Day==1,
            "Calendar starts on Monday, including a leap February");
        check(Pages.Content is ScrollViewer{ScrollableHeight:<1},"Full calendar visible without scrolling");
        S.Notes.Remove(reminder);
        var cal=(StackPanel)((ScrollViewer)Pages.Content).Content;
        var right=(Border)((Grid)cal.Children[1]).Children[1];
        var editor=(StackPanel)((Grid)right.Child).Children[1];
        ((TextBox)((Border)editor.Children[0]).Child).Text="19:35";
        ((Button)editor.Children[1]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        noteEditor!.Text="Завтра вечером";
        var created=editing!;
        check(S.Notes.Contains(created) && created.RemindAt==calendarDate.AddHours(19).AddMinutes(35),
            "Calendar creates a note with the exact selected date and time");
        Page(0);S.Notes.Remove(created);RefreshNotes();
        S.WeatherCity="Берлин, Германия";S.CityLatitude=52.5;S.CityLongitude=13.4;
        weatherUpdated=DateTime.Now;
        ShowWeather(new(7,61,true));Page(29);snap("weather");
        check(snow.Forecast?.Sky==Sky.Rain && Temperature.Text=="+7°","Current conditions and ambient rain");
        Page(7);UpdateLayout();
        var design=(StackPanel)((ScrollViewer)Pages.Content).Content;
        var motionRow=design.Children.OfType<Grid>().Single(row=>
            row.Children.OfType<TextBlock>().Any(label=>label.Text=="Плавные анимации"));
        var motionSwitch=motionRow.Children.OfType<CheckBox>().Single();
        void SetMotion(bool enabled)
        {
            motionSwitch.IsChecked=enabled;
            motionSwitch.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
        }
        SetMotion(false);
        check(!S.Animate && !Motion && !snow.Playing && snow.Forecast?.Sky==Sky.Rain,
            "The Design switch stops rain without clearing the forecast");
        SetMotion(true);
        double rainStart=snow.SnowTime;
        await Task.Delay(260);
        check(S.Animate && Motion && snow.Playing && snow.SnowTime>rainStart && snow.Forecast?.Sky==Sky.Rain,
            "The Design switch restarts moving rain on the current desktop");
        deviceReadings=[new("demo","Мышь","HyperSpeed · USB",PeripheralKind.Mouse,90)];
        Page(0);ShowDeviceSummary();snap("power-home");
        check(ChargeLink.IsVisible,"A device level is visible on Home without another navigation tab");
        ShowTorrent(new(new(.38,false,1),0));Compact(true);
        check(ExtraText.Text=="≈38%" && SteamLink.IsVisible && !ChargeLink.IsVisible && ExtraGlyph.Foreground==Mint,"Classic download with no file names");
        ShowTorrent(new(new(0,true,1),0));Compact(true);
        check(ExtraText.Text=="…","Classic download with unknown size does not display zero");
        ShowTorrent(new(new(.38,false,1),0));
        ShowTransfer(new(new SteamDownload(42,"Город у моря",0,null,false,Waiting:true),[]));
        check(ExtraText.Text=="…" && SteamLink.Content.ToString()!.Contains("Загрузка"),
            "Steam uses a pending state instead of reporting a false zero");
        ShowTransfer(new(new SteamDownload(42,"Город у моря",.19,TimeSpan.FromMinutes(4),false,Estimated:true),[]));
        Page(6);await Task.Delay(490);snap("steam-estimated");
        check(ExtraText.Text=="≈19%" && SteamLink.Content.ToString()!.Contains("≈19%") && rim.Progress>0,
            "Estimated progress is labeled in the island and on Home");
        var d=new SteamDownload(42,"Город у моря",.63,TimeSpan.FromMinutes(8),false);
        ShowTransfer(new(d,[]));
        Page(6);snap("steam-page");
        check(Pages.Content is ScrollViewer{ScrollableHeight:<1} && ExtraText.Text=="63%","Both clients on one page with Steam priority");
        ShowTransfer(SteamSnapshot.Empty);Compact(true);
        check(ExtraText.Text=="≈38%","Classic progress returns when Steam stops");
        ShowTorrent(UTorrentSnapshot.Empty);ShowTransfer(new(d,[]));
        Page(0);snap("widgets-home");
        check(SteamLink.IsVisible && !ChargeLink.IsVisible && VpnHome.IsVisible && SteamLink.Content.ToString()!.Contains("8 мин"),
            "Active Steam transfer, ETA and VPN on home");
        ClosePanel();await WaitForReveal();await Task.Delay(350);
        snap("steam-compact");
        Point middle=new(Crop.ActualWidth-69,17);
        check(Crop.Clip.FillContains(ExtraGlyph.TranslatePoint(new Point(0,7),Crop)) &&
            Crop.Clip.FillContains(ExtraText.TranslatePoint(new Point(0,7),Crop)),
            "The companion icon and label sit fully inside the second capsule");
        check(!Crop.Clip.FillContains(middle) && Crop.Clip.FillContains(new Point(middle.X+20,17)) &&
            ExtraHost.ActualWidth==72 && rim.Progress==.63 && VpnKey.IsVisible,"Two separated capsules with transfer on rim");
        S.SplitActivities=false;Compact();await Task.Delay(275);
        check(Crop.Clip.FillContains(middle) && ExtraText.Text=="63%","Split switch preserves download indicator");
        S.SplitActivities=true;Compact();await Task.Delay(350);
        ApplyCapture(CaptureStatus.Empty with{Mic=true,Microphones=["Handy"]});
        await Task.Delay(375);snap("steam-mic");
        check(Mic.IsVisible && ExtraText.Text=="63%" && ActivityText.Text=="Handy","Steam and active microphone coexist");
        VolumeChanged(72,false);await Task.Delay(108);snap("volume-wave");
        check(rim.Pulse is >0 and <1 && ExtraText.Text=="72%" && Mic.IsVisible && rim.Progress==.63,
            "Volume ripple keeps mic and underlying transfer progress");
        await Task.Delay(1170);snap("volume-end");
        check(rim.Pulse>=1 && nudge.X==0 && ExtraText.Text=="63%","Volume pulse unwinds and restores the transfer");
        sideX=1;sideY=-1;Compact(true);UpdateLayout();RoundEdges();snap("steam-side");
        check(SideExtra.IsVisible && SideVpn.IsVisible && SideMic.IsVisible && SideExtra.Text.Contains("63%"),"Vertical corner keeps status and transfer");
        sideX=sideY=0;Compact(true);
        ApplyCapture(CaptureStatus.Empty);
        ShowTransfer(new(null,["Город у моря"]));await Task.Delay(396);snap("steam-complete");
        check(Headline.Text=="Загрузка завершена" && SourceName.Text=="Steam" && steamNow==null,"Completed transfer produces a Steam banner");
        ClearToast();await Task.Delay(370);
        check(Crop.Clip.FillContains(new Point(90,17)) && Island.ActualWidth==120 && MiniWeather.IsVisible && rim.Progress==0,"Merge into idle weather capsule");
        snap("weather-compact");
        S.VpnIndicator=false;Compact(true);
        check(!VpnKey.IsVisible && !SideVpn.IsVisible && VpnHome.Visibility==Visibility.Collapsed,"VPN indicator can be disabled");
        S.VpnIndicator=true;
        var bytes=ReadArtwork();
        var track=new MediaInfo{Active=true,Playing=true,Art=bytes,Aumid="Браузер",Title="Вечерний город",Artist="Музыка",Dur=187,Pos=72};
        OnMusic(track);
        check(AlbumWash.Background!=null && albumColor!=null,"SMTC art tints the capsule and player");
        Expand(true);await WaitForReveal();snap("art-player");
        int originalScale=S.Scale;
        S.Scale=0;Shape(Form.Open,424,352,true);UpdateLayout();
        check(playerMixer.IsVisible && !idleMixer.IsVisible && Transport.ActualWidth<=Playing.ActualWidth,
            "Playback controls and labeled mixer shortcut fit at minimum scale");
        playerMixer.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        check(tab==27 && mixer!=null,"One click opens the mixer during playback");
        S.Scale=originalScale;Shape(Form.Open,424,352,true);Page(0);
        S.CoverColors=false;ApplyAlbum();
        check(AlbumWash.Background==null,"Disabling cover colors restores the selected theme");
        S.CoverColors=true;ApplyAlbum();
        ClosePanel();await WaitForReveal();
        ApplyCapture(CaptureStatus.Empty with{Mic=true,Microphones=["Handy"]});
        await Task.Delay(450);snap("music-and-mic");
        check(extraPage==0 && ExtraArt.IsVisible && Mic.IsVisible,"Music cover splits away from active mic");
        ApplyCapture(CaptureStatus.Empty);OnMusic(new MediaInfo());
        ShowWeather(null);
        S.Animate=false;VolumeChanged(24,false);UpdateLayout();snap("volume-reduced");
        check(rim.Pulse==1 && ExtraText.Text=="24%" && nudge.X==0,"Reduced motion keeps volume readable and still");
        EndVolume();UpdateLayout();check(Island.ActualWidth==120,"Volume companion rejoins the clock");
        await RecordWidgets(System.IO.Directory.CreateDirectory(System.IO.Path.Combine(dir,"widgets")).FullName,track,d,check);
    }

    async Task RecordWidgets(string dir,MediaInfo song,SteamDownload download,Action<bool,string> check)
    {
        S.AnchorX=S.AnchorY=.5;S.Animate=true;S.VpnIndicator=false;
        PlaceIn(new System.Drawing.Rectangle(-24000,-24000,2400,1440),false);
        Stage.Background=null;
        Time.Text="16:15";
        Compact(true);
        var frames=new List<(BitmapSource frame,int at)>();
        var clock=System.Diagnostics.Stopwatch.StartNew();
        bool splitInMotion=false,mergeInMotion=false;
        async Task Record(int span,bool joining=false)
        {
            long start=clock.ElapsedMilliseconds;
            do
            {
                UpdateLayout();
                double f=(double)GetValue(SplitProperty);
                if(f is >0 and <1){if(joining)mergeInMotion=true;else splitInMotion=true;}
                var img=new RenderTargetBitmap(510,87,144,144,PixelFormats.Pbgra32);
                var drawing=new DrawingVisual();
                var brush=new VisualBrush(Stage){ViewboxUnits=BrushMappingMode.Absolute,Viewbox=new Rect(Width/2-170,Height/2-29,340,58)};
                using(var dc=drawing.RenderOpen())
                    dc.DrawRectangle(brush,null,new Rect(0,0,340,58));
                img.Render(drawing);img.Freeze();frames.Add((img,(int)clock.ElapsedMilliseconds));
                await Task.Delay(20);
            }while(clock.ElapsedMilliseconds-start<span);
        }
        await Record(300);
        VolumeChanged(65,false);await Record(910);
        VolumeChanged(81,false);await Record(1580,true);
        OnMusic(song);await Record(460);
        ApplyCapture(CaptureStatus.Empty with{Mic=true,Microphones=["Handy"]});
        await Record(970);
        ApplyCapture(CaptureStatus.Empty);OnMusic(new());await Record(580,true);
        ShowTransfer(new(download with{Progress=.33},[]));await Record(620);
        ShowTransfer(new(download,[]));await Record(850);
        ShowTransfer(SteamSnapshot.Empty);await Record(550,true);
        SaveFrames(dir,frames);
        check(splitInMotion && mergeInMotion,"Recorded intermediate frames during both separation and merge");
    }

    static byte[] ReadArtwork()
    {
        using var source=Application.GetResourceStream(new Uri("pack://application:,,,/assets/coast.png")).Stream;
        using var copy=new System.IO.MemoryStream();
        source.CopyTo(copy);return copy.ToArray();
    }
}
