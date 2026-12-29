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
    // Private off-screen fixture. Never use live windows, notes or notifications.
    async Task AtmosphereReel(string dir)
    {
        if(!App.Checking || App.Preview)throw new InvalidOperationException();
        S.Scale=1;S.Look=0;S.Photo="";S.Satellites=new();S.Notes.Clear();
        S.Animate=S.Snow=S.SkyLightning=S.SkySparkles=S.Tint=true;S.SkyStrength=2;
        S.IdleDim=S.WeatherScene=false;
        S.AnchorX=.5;S.AnchorY=.5;ApplyLook();SetTints();
        PlaceIn(new System.Drawing.Rectangle(-24000,-24000,3000,1800),false);
        ApplySample(Readout.Empty with{Program="Браузер",Volume=68,Battery=84,Ram=46});
        Compact(true);UpdateLayout();
        var mode=Environment.GetEnvironmentVariable("PRILIV_REEL");
        if(mode=="sky-test")
        {
            var results=new List<string>();
            foreach(bool expanded in new[]{false,true})
            {
                if(expanded){Expand(true);if(revealing)CompleteReveal();UpdateLayout();}
                await Task.Delay(250);
                foreach(int n in new[]{2,4,7,8})
                {
                    S.Atmosphere=n;DisplaySnow();UpdateLayout();
                    int w=(int)Math.Ceiling(snow.ActualWidth),h=(int)Math.Ceiling(snow.ActualHeight);
                    var draw=new DrawingVisual();
                    var bitmap=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
                    void Frame(int i)
                    {
                        snow.Sample(null,i/24.0);
                        using(var dc=draw.RenderOpen())snow.PaintScene(dc);
                    }
                    for(int i=0;i<8;i++)Frame(i);
                    var timer=System.Diagnostics.Stopwatch.StartNew();
                    long b=GC.GetAllocatedBytesForCurrentThread();
                    for(int i=0;i<144;i++)Frame(i);
                    long bytes=GC.GetAllocatedBytesForCurrentThread()-b;
                    double cpu=timer.Elapsed.TotalMilliseconds/144;
                    timer.Restart();
                    for(int i=0;i<32;i++){Frame(i);bitmap.Render(draw);}
                    results.Add($"{w}x{h} {SkyLandscape.Names[n]}: draw {cpu:F3} ms; {bytes/144} B; offscreen {timer.Elapsed.TotalMilliseconds/32:F2} ms/frame");
                }
            }
            File.WriteAllLines(Path.Combine(dir,"metrics.txt"),results);
            return;
        }
        await ExportSky(dir,mode=="sky-proof");
    }

    async Task ExportSky(string dir,bool proof)
    {
        int fps=proof?4:30,w=proof?960:1920,h=proof?540:1080;
        var scene=new (double start,string title,string hint,uint tone)[]{
            (0,"Рассвет","Небо меняется по местному времени",0xff9d79),
            (4,"Ясный день","Облака плывут, свет играет на воде",0x6ee5ff),
            (8,"Закат","К вечеру свет становится теплее",0xff866e),
            (12,"Северное сияние","За горами загораются звёзды",0x68f7db),
            (15.25,"Гроза","Капли на стекле и вспышки вдалеке",0x9caaff),
            (18.35,"Иней","Снег оседает на краю островка",0xbceaff),
            (21.35,"Одно движение","Наведите на часы, чтобы раскрыть панель",0x92d9ff),
            (24,"Живые кнопки","",0xffce88),
            (26.85,"Выберите свой фон","Погода  ›  Эффекты",0x85e2ce),
            (30.15,"Световой импульс","При подключении зарядки по краю пробегает свет",0x71ffd6),
            (32.35,"Мягкий отскок","Когда таймер заканчивается, островок слегка пружинит",0xffc270),
            (34.55,"Тихая ночь","",0x94d8ff)};
        var ci=CultureInfo.GetCultureInfo("ru-RU");
        static double Ease(double x){x=Math.Clamp(x,0,1);return x*x*(3-2*x);}
        static Color Hue(uint c,byte a=255)=>Color.FromArgb(a,(byte)(c>>16),(byte)(c>>8),(byte)c);
        static Color Mix(Color a,Color b,double u)=>Color.FromRgb((byte)(a.R+(b.R-a.R)*u),(byte)(a.G+(b.G-a.G)*u),(byte)(a.B+(b.B-a.B)*u));
        var cursor=Geometry.Parse("M0,0 L1,19 L5.7,14.2 L10,22 L14,20 L10,12.5 L17,12 Z");
        var logo=Geometry.Parse("M0,12 C8,12 8,2 16,2 S24,12 32,12 M0,20 C8,20 8,10 16,10 S24,20 32,20");
        var plain=new Typeface(new FontFamily("Segoe UI"),FontStyles.Normal,FontWeights.Normal,FontStretches.Normal);
        var bold=new Typeface(new FontFamily("Segoe UI Variable, Segoe UI"),FontStyles.Normal,FontWeights.SemiBold,FontStretches.Normal);
        var frame=new RenderTargetBitmap(w,h,96*w/1280d,96*h/720d,PixelFormats.Pbgra32);
        var pixels=new byte[w*h*4];
        using var output=File.Create(Path.Combine(dir,"sky.bgra"));
        int previous=-1;
        for(int i=0;i<36*fps;i++)
        {
            double t=i/(double)fps;
            int k=Array.FindLastIndex(scene,s=>s.start<=t);
            var (at,title,hint,tone)=scene[k];
            double age=t-at;
            double end=k==scene.Length-1?36:scene[k+1].start;
            var tint=Mix(Hue(scene[Math.Max(k-1,0)].tone),Hue(tone),Ease(age/.7));
            var color=new SolidColorBrush(tint);
            double hour=t<12?5.7+6.6*Ease(t/5.75)+10.55*Ease((t-5.75)/6.25):23;
            var now=new DateTime(2026,12,28).AddHours(hour);
            var demo=k switch{4=>7,5 or 6=>8,7=>3,8=>3,10=>3,_=>4};
            double seconds=k switch{4=>2.68+age,5 or 6=>34+(t-18.35),_=>t+8};
            if(k!=previous)
            {
                previous=k;
                S.Atmosphere=k<=3?0:demo;
                DisplaySnow();
                if(k<=3)snow.Forecast=new Conditions(12,0,hour<19);
                snow.Sample(now,seconds);
                if(k==6){Expand(true);StopReveal();}
                if(k==8)Page(32);
                if(k==9){ClosePanel();StopReveal();}
                if(k==10)
                {
                    S.Animate=false;
                    Toast("Таймер","Время вышло","","\uE916",60000,important:true);
                    S.Animate=true;banner.Stop();DisplaySnow();
                }
                if(k==11){ClearToast();Compact(true,true);}
            }
            snow.Sample(now,seconds);
            if(k is 6 or 9 && age<.9)
            {
                double p=Math.Min(1,age/(k==6?.6:.42));
                if(p<1)
                {
                    Island.Width=SpringSize(originWidth,revealWidth,k==6,p);
                    Island.Height=SpringSize(originHeight,revealHeight,k==6,p);
                    BlendPanel();
                }
                else CompleteReveal();
            }
            double minuteBeat=(t%1.5)/.43;
            int m=(int)(t/1.5);
            DateTime Clock(int n)
            {
                double d=n*1.5;
                double clock=d<12?5.7+6.6*Ease(d/5.75)+10.55*Ease((d-5.75)/6.25):23+(n-8)/60d;
                return new DateTime(2026,12,28).AddHours(clock);
            }
            string stamp=Clock(m).ToString("HH:mm");
            if(k==4)stamp="20:14";
            if(k is 5 or 6)stamp="21:59";
            if(k is 7 or 8)stamp="22:00";
            string before=k==7?"21:59":k>3||m==0?stamp:Clock(m-1).ToString("HH:mm");
            RollClock(before,stamp,Math.Min(1,k==7?age/.45:minuteBeat));
            DateLine.Text="понедельник, 28 декабря";
            if(k==7){HoverIcon(idleBell,Math.Clamp((age-.37)/.61,0,1));HoverIcon(icons[8],Math.Clamp((age-1.83)/.52,0,1));}
            if(k==9)SampleCharge(Math.Clamp((age-.58)/1.22,0,1));
            if(k==10){banner.Stop();SampleTimer(Math.Clamp((age-.1)/.79,0,1));}
            UpdateLayout();DrawPosition();UpdateLayout();
            if(i%6==0)await Dispatcher.Yield(DispatcherPriority.Background);
            var view=new DrawingVisual();
            using(var dc=view.RenderOpen())
            {
                void Text(string value,double x,double y,double size,Brush ink,bool strong=false,bool center=false)
                {
                    var line=new FormattedText(value,ci,FlowDirection.LeftToRight,strong?bold:plain,size,ink,w/1280d);
                    dc.DrawText(line,new Point(x-(center?line.Width/2:0),y));
                }
                var surface=new Rect(0,0,1280,720);
                dc.DrawRectangle(new LinearGradientBrush(Hue(0x0b1020),Hue(0x030611),90),null,surface);
                var glow=new RadialGradientBrush(Color.FromArgb(74,tint.R,tint.G,tint.B),Color.FromArgb(0,tint.R,tint.G,tint.B));
                dc.DrawEllipse(glow,null,new(625+Math.Sin(t*.45)*94,305),679,361);
                var mist=new RadialGradientBrush(Hue(0x704eaf,34),Hue(0x704eaf,0));
                dc.DrawEllipse(mist,null,new(770+Math.Cos(t*.5)*180,412),590,289);
                var stars=Paint("#70DEE7FF");
                for(int j=0;j<90;j++)
                {
                    double x=640+629*Math.Sin(142.41*j+t*.004);
                    double y=352+277*Math.Sin(2.667*j);
                    double r=.62+.5*Math.Sin(t+j);
                    dc.DrawEllipse(stars,null,new(x,y),r,r);
                }
                var slate=Paint("#CEDEEAFF");
                dc.PushTransform(new TranslateTransform(57,46));
                dc.DrawGeometry(null,new Pen(color,3.8){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round},logo);
                Text("Прилив",48,-7,24,Brushes.White,true);dc.Pop();
                Text("1.15",1171,41,20,slate);
                double open=Ease((t-21.35)/.31)*(1-Ease((t-30.15)/.41));
                double cx=640+218*open,cy=328+25*open;
                var size=Crop.RenderSize;
                double fold=Math.Clamp((size.Height/Scale-34)/318,0,1);
                double width=(732+16*Math.Sin(t*.86))*(1-fold)+648*fold;
                if(k==10)width=770;
                double scale=Math.Min(width/size.Width,530/size.Height);
                var top=Crop.TranslatePoint(new Point(),Stage);
                double lift=k==10?timerLift.Y*scale:0;
                var card=new Rect(cx-size.Width*scale/2,cy-size.Height*scale/2+lift,size.Width*scale,size.Height*scale);
                var viewBox=new Rect(top,size);
                double curve=card.Height*(.5-.427*fold);
                for(int d=7;d>=1;d--)
                    dc.DrawRoundedRectangle(Paint("#0C000211"),null,
                        new(card.X-4*d,card.Y+17-3*d,card.Width+8*d,card.Height+7*d),curve+4*d,curve+4*d);
                dc.DrawRoundedRectangle(null,new Pen(Paint("#47D6E4FF"),1.4),card,curve,curve);
                dc.DrawRectangle(new VisualBrush(Stage){ViewboxUnits=BrushMappingMode.Absolute,Viewbox=viewBox},null,card);
                Point Center(FrameworkElement el)
                {
                    var p=el.TranslatePoint(new Point(el.ActualWidth/2,el.ActualHeight/2),Crop);
                    return new(card.X+p.X*scale,card.Y+p.Y*scale);
                }
                if(t>=20.49 && t<26.76)
                {
                    Point p=new(460,336);
                    if(k<6)p=new(460+200*(1-Ease((t-20.49)/.84)),336+231*(1-Ease((t-20.49)/.84)));
                    else
                    {
                        var bell=Center(idleBell);var gear=Center(icons[8]);
                        p+= (bell-p)*Ease((t-22.96)/1.42);
                        p+= (gear-p)*Ease((t-24.99)/.82);
                    }
                    dc.PushOpacity(Ease((t-20.49)/.24)*Ease((26.76-t)/.18));
                    dc.PushTransform(new TranslateTransform(p.X+3,p.Y+3));dc.PushTransform(new ScaleTransform(1.34,1.34));
                    dc.DrawGeometry(Brushes.White,new Pen(Paint("#121424"),1.15),cursor);dc.Pop();dc.Pop();dc.Pop();
                }
                double enter=Ease((age+(k==9?-.34:.03))/.32),exit=Ease((end-t)/.22);
                dc.PushOpacity(enter*exit);
                dc.PushTransform(new TranslateTransform(0,(1-enter)*12-(1-exit)*7));
                if(k is 6 or 7 or 8)
                {
                    Text(title,58,286,35,Brushes.White,true);
                    string[] lines=k==6?["Наведите на часы,","чтобы раскрыть панель."]:
                        k==7?["Колокольчик качается,","шестерёнка поворачивается."]:
                        ["Погода  ›  Эффекты","Восемь сцен и режим «Авто»."];
                    for(int j=0;j<lines.Length;j++)Text(lines[j],60,352+30*j,20,j==0?color:slate);
                }
                else
                {
                    Text(title,640,490,43,Brushes.White,true,true);
                    if(hint!="")Text(hint,640,554,22,slate,false,true);
                }
                dc.Pop();dc.Pop();
                for(int j=0;j<scene.Length;j++)
                {
                    double a=scene[j].start/36,b=(j+1==scene.Length?36:scene[j+1].start)/36;
                    double x=62+1156*a,widthBar=1156*(b-a)-6;
                    dc.DrawRoundedRectangle(Paint("#26344B"),null,new(x,656,widthBar,3),1.5,1.5);
                    double progress=Math.Clamp((t/36-a)/(b-a),0,1);
                    if(progress>0)dc.DrawRoundedRectangle(color,null,new(x,656,widthBar*progress,3),1.5,1.5);
                }
                if(t>35.67)dc.DrawRectangle(new SolidColorBrush(Hue(0x040712,(byte)(255*Ease((t-35.67)/.33)))),null,surface);
            }
            frame.Render(view);frame.CopyPixels(pixels,w*4,0);output.Write(pixels);
        }
    }
}
