using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DynamicIsland.Core;

namespace DynamicIsland.UI;

public partial class TopWindow
{
    // An opt-in export on the isolated verification desktop. Real controls,
    // fictional data and a synthetic pointer, no desktop capture.
    async Task RenderReel(string dir)
    {
        if(!App.Checking)throw new InvalidOperationException();
        bool proof=Environment.GetEnvironmentVariable("PRILIV_REEL")=="proof";
        int fps=proof?4:30,w=proof?1280:1920,h=proof?720:1080;
        var (begin,finish)=Environment.GetEnvironmentVariable("PRILIV_CUT") switch
        {
            "desk"=>(0,21),"tools"=>(21,43),"dock"=>(43,60),_=>(0,60)
        };
        S.Scale=1;S.Look=0;S.Satellites=new();S.Notes.Clear();
        S.PeripheralPower=S.VpnIndicator=S.Magnetic=S.Animate=S.Tint=S.Snow=S.VerticalDock=true;
        S.ShowClipboard=true;S.PrivateClipboard=S.Private=false;
        S.AnchorX=.5;S.AnchorY=0;ApplyLook();SetTints();
        var area=new System.Drawing.Rectangle(-24000,-24000,3000,1800);
        PlaceIn(area,false);
        ApplySample(Readout.Empty with{Program="Браузер",Volume=68,Battery=84,Ram=46});
        Compact(true);UpdateLayout();
        var dpi=VisualTreeHelper.GetDpi(Crop);
        Point zero=default;
        const int px=410,py=176;
        Point P(double x,double y)=>new(zero.X+(x-px)*dpi.DpiScaleX,zero.Y+(y-py)*dpi.DpiScaleY);
        Point L(Point p)=>new(px+(p.X-zero.X)/dpi.DpiScaleX,py+(p.Y-zero.Y)/dpi.DpiScaleY);
        Point Origin(FrameworkElement el)=>L(el.PointToScreen(new Point(el.ActualWidth/2,el.ActualHeight/2)));
        if(Crop.PointToScreen(new Point()).X>0)throw new InvalidOperationException("Bad presentation desktop");
        var cursor=Geometry.Parse("M0,0 L1,19 L5.7,14.2 L10,22 L14,20 L10,12.5 L17,12 Z");
        var teal=Paint("#67F0DF");var light=Paint("#D7E8FC");
        var gradient=new LinearGradientBrush(Color.FromRgb(88,250,214),Color.FromRgb(121,175,255),25);
        var wave=Geometry.Parse("M0,19 C11,19 12,5 23,5 S36,19 47,19 M0,31 C11,31 12,17 23,17 S36,31 47,31");
        var logo=new Pen(gradient,5){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
        var chapters=new (double at,string a,string b,string c,string d)[]{
            (1.1,"Наведите","на часы","Панель раскроется","поверх рабочего стола."),
            (5.2,"Заметки","и планы","Закрепите важное.","Оно останется на виду."),
            (7.7,"Календарь","на месяц","Выберите день и добавьте","дело или напоминание."),
            (10,"Таймер","до часа","Выберите минуты и секунды","колёсиком мыши."),
            (12.65,"Точный","секундомер","Время видно даже","на свёрнутом островке."),
            (15.05,"Микрофон","и камера","Сразу видно, какое","приложение их использует."),
            (17.05,"Сообщения","из чатов","Уведомления Telegram","появляются над окнами."),
            (18.9,"Буфер","обмена","Текст, превью снимка","и размер изображения."),
            (21,"Музыка","и видео","Управляйте треком","прямо с панели."),
            (24,"Микшер","громкости","Сделайте музыку тише,","не меняя звук браузера."),
            (27,"Погода","рядом","Укажите город или включите","геолокацию Windows."),
            (30,"Заряд","устройств","Телефон, мышь, геймпад","и наушники в одном списке."),
            (33,"Игра","в цифрах","Следите за FPS и пингом","в поддерживаемых играх."),
            (35.5,"Прогресс","загрузок","Steam и µTorrent Classic","на одной панели."),
            (38,"Ваши","настройки","Выберите уведомления","и быстрые действия."),
            (40.5,"Цвет","и движение","Настройте фон, акценты","и анимацию островка."),
            (43,"Потяните","за значок","Вынесите микшер","на рабочий стол."),
            (46.35,"Соберите","свой набор","Подведите один виджет","к другому и отпустите."),
            (49.8,"Отдельный","островок","Заряд телефона и мыши","останется под рукой."),
            (53.15,"У края","экрана","Потяните за точки слева.","В углу получится квадрат.")};
        static double E(double x){x=Math.Clamp(x,0,1);return x*x*(3-2*x);}
        static Point To(Point a,Point b,double t,double bend=0)=>a+(b-a)*t+new Vector(0,bend*Math.Sin(Math.PI*t));
        var endPoints=new[]{new Point(1050,390),new Point(1050,350),new Point(1050,221),new Point(1263,13)};
        double[] press={43.8,47.15,50.55,53.8},release={45.9,49.2,52.5,55.7};
        string power="";
        Point[] starts=new Point[4];
        int active=-1;
        var thumb=new BitmapImage(new Uri("pack://application:,,,/assets/coast.png"));
        var homePointer=new Point(540,482);
        Point dest=default,aim=default;
        double ring=-1,pointerOpacity=1;
        var actions=new (double at,int page)[]{(3.35,-1),(3.9,0),(5.2,1),(7.7,2),(10,3),(12.65,4),
            (14.72,-2),(15.05,-3),(17.05,-4),(18.9,-5),(19.9,-6),(21,5),(24,6),(27,7),(30,8),
            (33,9),(38,10),(40.5,11),(43,0)};
        string output=Path.Combine(dir,"tide.bgra");
        using var stream=File.Create(output);
        var pixels=new byte[w*h*4];
        var frame=new RenderTargetBitmap(w,h,96*w/1280d,96*h/720d,PixelFormats.Pbgra32);

        for(int i=begin*fps;i<finish*fps;i++)
        {
            double t=i/(double)fps;
            int k=Array.FindLastIndex(chapters,ch=>ch.at<=t);
            int phase=Array.FindLastIndex(actions,ch=>ch.at<=t);
            double age=phase<0?t:t-actions[phase].at;
            int page=phase<0?-10:actions[phase].page;
            if(phase!=active)
            {
                active=phase;
                if(page==-1)HoverAt(true,false);
                if(page==0 && t<5){if(revealing)CompleteReveal();S.AnchorY=.5;PlaceIn(area,false);}
                if(page==-2){TourPage(0,0);ClosePanel();}
                if(page==-3)
                {
                    if(revealing)CompleteReveal();
                    ApplyCapture(CaptureStatus.Empty with{Mic=true,Camera=true,Microphones=["Handy"],Cameras=["Камера"]});
                }
                if(page==-4)
                {
                    ApplyCapture(CaptureStatus.Empty);
                    Toast("Telegram","Планы на вечер","Встречаемся в 19:30 у входа","\uE724",60000,telegramId:1);
                }
                if(page==-5){ResetBanners();ShowClip(new("Скопировано","Встречаемся в 19:30",null,"Заметки",false,false));}
                if(page==-6){ResetBanners();ShowClip(new("Снимок экрана","1920 × 1080  ·  624 КБ",thumb,"Ножницы",true,true));}
                if(page==5 || t>=43){ResetBanners();S.AnchorY=.5;PlaceIn(area,false);}
                if(page>=0)TourPage(page,0);
                if(t>=43)
                {
                    deviceReadings=[new("studio-phone","Телефон","Bluetooth",PeripheralKind.Phone,82),
                        new("studio-m","Мышь","USB",PeripheralKind.Mouse,63)];
                    ShowDeviceSummary();power=GroupKey(PowerParts());UpdateLayout();
                    zero=Crop.PointToScreen(new Point());
                    var desktop=P(0,0);var corner=P(1280,672);
                    proofArea=System.Drawing.Rectangle.FromLTRB((int)Math.Round(desktop.X),(int)Math.Round(desktop.Y),
                        (int)Math.Round(corner.X),(int)Math.Round(corner.Y));
                    starts=[Origin(idleMixer),Origin(WeatherLink),Origin(ChargeLink),new Point(934,221)];
                }
            }
            if(page>=0)TourPage(page,age);
            if(page is -4 or -5 or -6)banner.Stop();
            if(t>=43)
            {
                int g=t<46.35?0:t<49.8?1:t<53.15?2:3;
                var from=starts[g];var to=endPoints[g];
                dest=t<press[g]?To(g==0?homePointer:endPoints[g-1],from,E((t-press[g]+.78)/.67),20):
                    To(from,to,E((t-press[g])/(release[g]-press[g])),g==0?-30:g==1?8:g==2?18:0);
                ring=(t-press[g])/.38;
                if(t>=press[g] && t<release[g])
                {
                    if(pull==null)
                    {
                        var mini=g==3?satellites[power]:null;
                        FrameworkElement src=g switch{0=>idleMixer,1=>WeatherLink,2=>ChargeLink,_=>mini!.Handle};
                        pull=new(src,g switch{0=>AudioPart,1=>WeatherPart,_=>power},P(from.X,from.Y),mini);
                    }
                    MovePart(P(dest.X,dest.Y));
                }
                else if(pull!=null)EndPart(P(to.X,to.Y));
            }
            await Dispatcher.Yield(DispatcherPriority.Background);
            Time.Text=BigTime.Text="16:15";
            DateLine.Text=DateTime.Today.ToString("dddd, d MMMM",CultureInfo.GetCultureInfo("ru-RU"));
            UpdateLayout();
            var view=new DrawingVisual();
            using(var dc=view.RenderOpen())
            {
                TideDesktop.Draw(dc,t);
                void Text(string value,double x,double y,double size,Brush ink,bool bold=false,bool center=false)
                {
                    var type=new Typeface(new FontFamily("Segoe UI"),FontStyles.Normal,
                        bold?FontWeights.Bold:FontWeights.Normal,FontStretches.Normal);
                    var line=new FormattedText(value,CultureInfo.GetCultureInfo("ru-RU"),FlowDirection.LeftToRight,
                        type,size,ink,w/1280d);
                    dc.DrawText(line,new Point(x-(center?line.Width/2:0),y));
                }
                double scene=1-E((t-56.8)/.55);
                double logoIn=E((t-.85)/.48)*scene;
                dc.PushOpacity(logoIn);
                dc.PushTransform(new TranslateTransform(62,60));
                dc.PushTransform(new ScaleTransform(.73,.73));dc.DrawGeometry(null,logo,wave);dc.Pop();
                Text("Прилив",48,-7,26,Brushes.White,true);dc.Pop();dc.Pop();
                if(k>=0 && scene>0)
                {
                    var (at,a,b,c,d)=chapters[k];
                    double enter=E((t-at)/.32),leave=k+1<chapters.Length?E((t-chapters[k+1].at+.21)/.21):0;
                    dc.PushOpacity(scene);
                    dc.DrawRoundedRectangle(Paint("#455F7B"),null,new Rect(64,185,158,3),1.5,1.5);
                    dc.DrawRoundedRectangle(teal,null,new Rect(64,185,158*t/57,3),1.5,1.5);
                    dc.PushOpacity(enter*(1-leave));
                    dc.PushTransform(new TranslateTransform(0,14*(1-enter)-10*leave));
                    Text(a,60,205,49,Brushes.White,true);Text(b,60,258,49,gradient,true);
                    Text(c,64,349,21,light);Text(d,64,380,21,light);
                    dc.Pop();dc.Pop();dc.Pop();
                }
                if(scene>0)
                {
                    dc.PushOpacity(scene);
                    double intro=E((t-3.85)/1.07);
                    double group=E((t-42.65)/.88);
                    double focus=E((t-14.84)/.48)*(1-E((t-20.57)/.43));
                    double cx=640+178*intro-196*group;
                    double cy=(74*intro+102*group)+focus*175;
                    double scale=1+.44*intro-.44*group+.49*focus;
                    var size=Crop.RenderSize;
                    var rect=new Rect(cx-size.Width*scale/2,cy,size.Width*scale,size.Height*scale);
                    for(int j=5;j>=1;j--)dc.DrawRoundedRectangle(Paint("#09000819"),null,
                        new Rect(rect.X-3*j,rect.Y+9-3*j,rect.Width+6*j,rect.Height+6*j),23+3*j,23+3*j);
                    dc.DrawRectangle(new VisualBrush(Stage){ViewboxUnits=BrushMappingMode.Absolute,
                        Viewbox=new Rect(Crop.TranslatePoint(new Point(),Stage),size)},null,rect);
                    void Draw(MiniShell shell)
                    {
                        if(!shell.IsVisible)return;
                        shell.UpdateLayout();
                        var v=shell.Visual;var vs=v.RenderSize;
                        var center=L(v.PointToScreen(new Point(vs.Width/2,vs.Height/2)));
                        dc.PushOpacity(shell.Opacity);
                        dc.DrawRectangle(new VisualBrush(v){ViewboxUnits=BrushMappingMode.Absolute,Viewbox=new Rect(vs)},
                            null,new Rect(center.X-vs.Width/2,center.Y-vs.Height/2,vs.Width,vs.Height));
                        dc.Pop();
                    }
                    foreach(var part in satellites.Values)if(part!=pull?.Preview)Draw(part);
                    if(pull?.Preview is {} preview)Draw(preview);
                    if(t<43)
                    {
                        Point On(FrameworkElement element)
                        {
                            var v=element.TranslatePoint(new Point(element.ActualWidth/2,element.ActualHeight/2),Crop);
                            return new Point(rect.X+v.X*scale,rect.Y+v.Y*scale);
                        }
                        var idle=new Point(627,17);
                        pointerOpacity=0;ring=-1;
                        if(t<5.55)
                        {
                            dest=To(new Point(910,420),idle,E((t-1.42)/1.93),-16);
                            if(t>=3.9 && t<5.2)aim=On(AllNotes);
                            if(t>=3.9)dest=To(idle,aim,E((t-3.92)/1.15));
                            pointerOpacity=1-E((t-5.3)/.25);ring=(t-5.18)/.36;
                        }
                        else if(t>9 && t<10.5)
                        {
                            if(t<10)aim=On(icons[1]);
                            dest=To(new Point(836,337),aim,E((t-9.08)/.81),-15);
                            pointerOpacity=E((t-9)/.22)*(1-E((t-10.22)/.28));ring=(t-10)/.36;
                        }
                        else if(t>22.35 && t<24.42)
                        {
                            if(t<24)aim=On(playerMixer);
                            dest=To(new Point(749,328),aim,E((t-22.72)/1.12),-18);
                            pointerOpacity=E((t-22.35)/.29)*(1-E((t-24.2)/.22));ring=(t-24)/.36;
                        }
                        else if(t>24.42 && t<26.9)
                        {
                            dest=To(new Point(951,406),new Point(843,406),E((t-24.55)/1.4));
                            pointerOpacity=E((t-24.42)/.24)*(1-E((t-26.38)/.43));
                        }
                        else if(t>31.8 && t<33.4 || t>36.9 && t<38.4 || t>39.55 && t<40.95)
                        {
                            double click=t<34?33:t<39?38:40.5;
                            if(t<click)aim=On(icons[click==33?6:click==38?8:7]);
                            dest=To(new Point(917,344),aim,E((t-click+.92)/.82),-22);
                            pointerOpacity=E((t-click+1)/.2)*(1-E((t-click-.19)/.2));ring=(t-click)/.36;
                        }
                    }
                    else pointerOpacity=E((t-43.12)/.3)*(1-E((t-55.8)/.38));
                    dc.PushOpacity(pointerOpacity);
                    dc.PushTransform(new TranslateTransform(dest.X,dest.Y));
                    if(ring>=0 && ring<=1)
                    {
                        dc.PushOpacity(1-ring);
                        dc.DrawEllipse(null,new Pen(teal,2),new Point(),8+24*ring,8+24*ring);dc.Pop();
                    }
                    dc.DrawGeometry(Brushes.White,new Pen(Brushes.Black,1.15),cursor);
                    dc.Pop();dc.Pop();dc.Pop();
                }
                if(scene<1)
                {
                    dc.PushOpacity(1-scene);
                    dc.PushTransform(new TranslateTransform(0,16*scene-47));
                    dc.PushTransform(new TranslateTransform(604,182));
                    dc.PushTransform(new ScaleTransform(1.55,1.55));
                    dc.DrawGeometry(null,logo,wave);dc.Pop();dc.Pop();
                    Text("Прилив",640,231,96,Brushes.White,true,true);
                    Text("Всё на своём месте",640,370,29,light,false,true);
                    Text($"Windows 11     /     v{UpdateService.Current}",640,438,16,teal,true,true);
                    dc.Pop();dc.Pop();
                }
            }
            frame.Clear();frame.Render(view);
            frame.CopyPixels(pixels,w*4,0);stream.Write(pixels);
        }
        if(finish==60 && (satellites.Count!=2 || !satellites[power].Has(Members(power)[1]) ||
            !satellites.Values.Any(g=>g.Has(AudioPart) && g.Has(WeatherPart)) || satellites[power].Dock.Y!=-1 || satellites[power].Dock.X!=1 || satellites[power].CornerProgress!=1))
            throw new InvalidOperationException("Unexpected end of reel");
        proofArea=null;
    }
}
