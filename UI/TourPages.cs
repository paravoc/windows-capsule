using DynamicIsland.Core;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DynamicIsland.UI;

public partial class TopWindow
{
    int tourStep=-1;
    int tourLook;
    Action<double>? tourFrame;

    // The movie runs on its own clock. In verification mode SettingsService
    // has no file, and the normal polling loop and device callbacks are off.
    void TourPage(int step,double seconds)
    {
        if(!App.Checking)throw new InvalidOperationException("Tour pages require an isolated verification window.");
        if(step is <0 or >11)throw new ArgumentOutOfRangeException(nameof(step));
        if(tourStep!=step)
        {
            if(tourStep<0)PrepareTour();
            if(tourStep==3)S.TimerUntil=null;
            if(tourStep==4)stopwatch.Reset();
            if(tourStep==5)OnMusic(new MediaInfo());
            if(tourStep==9)
            {
                gameFps=null;
                ShowTransfer(SteamSnapshot.Empty);
                ShowTorrent(UTorrentSnapshot.Empty);
                TourHomeStatus();
            }
            if(tourStep==11){S.Look=tourLook;ApplyLook();}
            tourStep=step;
            tourFrame=null;
            if(form!=Form.Open)Shape(Form.Open,424,352,true);
            Pin(true);
            switch(step)
            {
                case 0:
                    Page(0);
                    break;
                case 1:
                    Page(5);
                    break;
                case 2:
                    calendarDate=DateTime.Today.AddDays(1);
                    Page(17);
                    break;
                case 3:
                    TourTimer();
                    break;
                case 4:
                    TourWatch();
                    break;
                case 5:
                    Page(0);
                    OnMusic(new MediaInfo{Active=true,Playing=true,Title="След на воде",Artist="Вечерний рейс",
                        Aumid="Музыка",Dur=187,Pos=72,Art=TourArtwork()});
                    tourFrame=t=>{media.Pos=72+t;DrawPosition();};
                    break;
                case 6:
                    Page(27);
                    var levels=MixerPreview();
                    tourFrame=t=>{
                        double f=Math.Clamp((t-.55)/1.4,0,1);
                        int target=77-(int)Math.Round(42*f*f*(3-2*f));
                        if(levels.Apps[1].Level==target)return;
                        levels.Apps[1]=levels.Apps[1] with {Level=target};
                        mixer!.Show(levels);
                    };
                    break;
                case 7:
                    Page(29);
                    break;
                case 8:
                    Page(28);
                    break;
                case 9:
                    Page(6);
                    foreground="Открытый мир";
                    sessionStart=DateTime.Now.AddMinutes(-24);
                    ShowTorrent(new(new(.38,false,1),0));
                    tourFrame=TourGame;
                    break;
                case 10:
                    Page(8);
                    break;
                case 11:
                    S.Look=2;
                    ApplyLook();
                    Page(7);
                    break;
            }
            UpdateLayout();
        }
        tourFrame?.Invoke(Math.Max(0,seconds));
    }

    void PrepareTour()
    {
        timerBeat.Stop();watchBeat.Stop();stopwatch.Reset();
        S.TimerUntil=null;S.PauseMilliseconds=0;S.TimerSeconds=300;
        S.SteamProgress=S.TorrentProgress=S.ShowGameFps=S.ShowGamePing=true;
        S.WeatherScene=S.Tint=S.CoverColors=S.PeripheralPower=true;
        tourLook=S.Look;
        var day=DateTime.Today;
        var tomorrow=day.AddDays(1);
        S.Notes=[
            new(){Text="Планы на выходные\nВзять камеру и карту для прогулки",Pinned=true,Updated=day.AddHours(15)},
            new(){Text="Заехать за книгой\nЗаказ ждёт в магазине у метро",RemindAt=tomorrow.AddHours(11),Updated=day.AddHours(14)},
            new(){Text="На выставку\nВстречаемся у главного входа",RemindAt=tomorrow.AddHours(18).AddMinutes(30),Updated=day.AddHours(12)},
            new(){Text="В дорогу\n☑ Наушники     ☐ Зарядка     ☐ Вода",Updated=day.AddHours(10)}
        ];
        S.WeatherCity="Сочи, Россия";S.CityLatitude=43.6;S.CityLongitude=39.7;S.WeatherLocation=false;
        weatherUpdated=day.AddHours(16).AddMinutes(10);
        ShowWeather(new(19,1,true));
        deviceReadings=[
            new("demo-phone","Смартфон","Bluetooth",PeripheralKind.Phone,82,Charging:true),
            new("demo-mouse","Беспроводная мышь","USB",PeripheralKind.Mouse,63),
            new("demo-pad","Геймпад","Bluetooth LE",PeripheralKind.Controller,18),
            new("demo-headset","Наушники","Bluetooth",PeripheralKind.Headphones,94)
        ];
        deviceReadingTime=day.AddHours(16).AddMinutes(15);
        ShowDeviceSummary();
        ResetBanners();
        OnMusic(new MediaInfo());
        TourHomeStatus();
        SetTints();
    }

    void TourHomeStatus()
    {
        ApplySample(Readout.Empty with{Program="Браузер",Cpu=18,Ram=46,Volume=68,Battery=84,
            Download=3.2,Upload=.8,Speakers="Наушники",Layout="RU"});
        ProgramTime.Text="00:18:42";
        ProgramTotal.Text="сегодня 1 ч 12 мин";
    }

    StackPanel TourPanel=>(StackPanel)((ScrollViewer)Pages.Content).Content;

    void TourTimer()
    {
        S.TimerUntil=DateTime.Now.AddMinutes(5);
        Page(1);
        var area=(Grid)TourPanel.Children[1];
        var center=area.Children.OfType<StackPanel>().Single();
        var endAt=(TextBlock)center.Children[1];
        // Drive the same drums and dial by fractional video time, including
        // the one-step 00 -> 59 roll, even when rendering faster than real time.
        tourFrame=t=>{
            int tick=(int)t;
            int now=Math.Max(0,300-tick);
            int previous=Math.Min(300,now+1);
            double blend=tick==0?1:1-Math.Pow(1-Math.Min(1,(t-tick)/.205),3);
            minuteDrum!.SetValue(TimerDrum.PositionProperty,previous/60+(now/60-previous/60)*blend);
            secondDrum!.SetValue(TimerDrum.PositionProperty,now%60+1-blend);
            timerDial!.SetValue(MinuteDial.SweepProperty,Math.Clamp(1-t/300,0,1));
            endAt.Text="16:20:00";
            Footer.Text="До сигнала   ·   "+FormatDuration(now);
        };
    }

    void TourWatch()
    {
        stopwatch.Restart();
        Page(14);
        var face=(StackPanel)((Border)TourPanel.Children[1]).Child;
        var digits=(TextBlock)face.Children[0];
        var scale=(StackPanel)face.Children[1];
        var dim=Paint("#515156");
        tourFrame=t=>{
            var elapsed=TimeSpan.FromSeconds(24.6+t);
            digits.Text=FormatWatch(elapsed,false);
            for(int i=0;i<scale.Children.Count;i++)
                ((Border)scale.Children[i]).Background=i<elapsed.Seconds?Amber:dim;
        };
    }

    void TourGame(double t)
    {
        int frame=(int)(t*2);
        gameFps=(frame%3) switch {0=>144,1=>141,_=>143};
        status=status with {GamePid=1,Program=foreground,ReportedPing=24+(frame*3)%5,
            Cpu=36+frame%4,Ram=57,Download=18.4+frame%3*.4,Upload=1.1};
        ShowTransfer(new(new SteamDownload(42,"Маяк",Math.Min(.99,.623+t*.014),
            TimeSpan.FromSeconds(Math.Max(1,27-t)),false),[]));
    }

    // A small original dusk seascape, encoded in memory for the normal SMTC
    // cover decoder and palette extractor. No files or media sessions required.
    static byte[] TourArtwork()
    {
        var art=new DrawingVisual();
        using(var dc=art.RenderOpen())
        {
            var sky=new LinearGradientBrush{StartPoint=new(.3,0),EndPoint=new(.6,.75)};
            sky.GradientStops.Add(new(Paint("#272574").Color,0));
            sky.GradientStops.Add(new(Paint("#BC488D").Color,.43));
            sky.GradientStops.Add(new(Paint("#FF915F").Color,.78));
            sky.GradientStops.Add(new(Paint("#FFE577").Color,1));
            dc.DrawRectangle(sky,null,new Rect(0,0,160,160));
            dc.DrawEllipse(Paint("#FFF3A1"),null,new Point(103,67),32,32);
            dc.DrawGeometry(Paint("#853583"),null,Geometry.Parse("M0,70 L39,58 80,81 110,89 160,55 160,107 0,107 Z"));
            dc.DrawGeometry(Paint("#452572"),null,Geometry.Parse("M0,64 L36,76 61,75 112,105 0,105 Z"));
            dc.DrawRectangle(new LinearGradientBrush(Paint("#F86E87").Color,Paint("#362774").Color,90),
                null,new Rect(0,99,160,61));
            for(int i=0;i<9;i++)
            {
                double w=(9-i)*4;
                dc.DrawRoundedRectangle(Paint("#FFCC7A"),null,new Rect(102-w/2+Math.Sin(i*2)*4,100+5*i,w,2),1,1);
            }
            dc.DrawGeometry(Paint("#191C52"),null,Geometry.Parse("M0,86 Q27,89 42,106 L78,113 37,121 86,133 135,128 160,111 160,160 0,160 Z"));
            foreach(var p in new Point[]{new(24,28),new(60,40),new(128,18),new(80,14)})
                dc.DrawEllipse(Brushes.White,null,p,1.5,1.5);
        }
        var bmp=new RenderTargetBitmap(160,160,96,96,PixelFormats.Pbgra32);
        bmp.Render(art);
        var png=new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bmp));
        using var buffer=new MemoryStream();
        png.Save(buffer);
        return buffer.ToArray();
    }
}
