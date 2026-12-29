using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DynamicIsland.Core;

namespace DynamicIsland.UI;

public partial class TopWindow
{
    static readonly string[] DayParts=["Авто","Утро","День","Вечер","Ночь"];
    static readonly string[] SkyChoices=["Авто","Ясно","Облачно","Туман","Дождь","Гроза","Снег","Иней"];
    static readonly Brush?[] DayCards=new Brush?[DayParts.Length];
    static Brush SceneCard(int time,DateTime now)
    {
        const double w=70,h=49;
        var drawing=new DrawingVisual();
        using(var dc=drawing.RenderOpen())
        {
            var scene=SkyLandscape.Select(SkyLandscape.Compose(time,1),now,null);
            new SkyLandscape().Draw(dc,scene,w,h,4.14,0,true,true,false,false,1,default);
            var shade=new LinearGradientBrush{StartPoint=new(.5,0),EndPoint=new(.5,1)};
            shade.GradientStops.Add(new(Colors.Transparent,.26));
            shade.GradientStops.Add(new(Color.FromArgb(110,3,7,18),.61));
            shade.GradientStops.Add(new(Color.FromArgb(210,3,7,18),1));
            dc.DrawRectangle(shade,null,new(0,0,w,h));
        }
        var bmp=new RenderTargetBitmap(140,98,192,192,PixelFormats.Pbgra32);
        bmp.Render(drawing);bmp.Freeze();
        var result=new ImageBrush(bmp);result.Freeze();return result;
    }

    // Stroke icons keep the same alignment across Windows font versions.
    static readonly string[] WeatherMarks=[
        "M8,1 A7,7 0 1 1 7.99,1 M5.4,11 L8,4.7 10.6,11 M6.2,9 H9.8",
        "M8,4.5 A3.5,3.5 0 1 1 7.99,4.5 M8,.7 V2 M8,14 V15.3 M.7,8 H2 M14,8 H15.3 M2.8,2.8 L3.7,3.7 M12.3,12.3 L13.2,13.2 M2.8,13.2 L3.7,12.3 M12.3,3.7 L13.2,2.8",
        "M4,12.5 A3,3 0 1 1 4,6.5 A4.3,4.3 0 0 1 12.5,7 A2.8,2.8 0 0 1 12,12.5 Z",
        "M3,3.5 H12 M1,6.5 H7 M10,6.5 H15 M2,9.5 H14 M4,12.5 H9 M12,12.5 H13",
        "M3.3,9 A2.5,2.5 0 0 1 4.2,4 A4,4 0 0 1 12,4 A2.5,2.5 0 0 1 12.7,9 Z M5,11 L4,13.5 M8.7,11 L7.2,15 M12.5,11 L11.6,13.5",
        "M9.3,.9 L3,9 H7.3 L6.5,15.1 13,6.7 H8.4 Z",
        "M8,.8 V15.2 M1.8,4.4 L14.2,11.6 M1.8,11.6 L14.2,4.4 M6,2.5 L8,4 10,2.5 M6,13.5 L8,12 10,13.5 M2,7 L4.5,6 4.2,3.5 M11.8,12.5 L11.5,10 14,9 M2,9 L4.5,10 4.2,12.5 M11.8,3.5 L11.5,6 14,7",
        "M8,1 L14,8 8,15 2,8 Z M8,1 V15 M2,8 H14 M4.5,4 L11.5,12 M4.5,12 L11.5,4"
    ];
    static FrameworkElement WeatherMark(int k,Brush color)=>new System.Windows.Shapes.Path{
        Data=Geometry.Parse(WeatherMarks[k]),Width=16,Height=16,Stroke=color,StrokeThickness=1.35,
        StrokeLineJoin=PenLineJoin.Round,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,
        Margin=new(0,0,5,0),VerticalAlignment=VerticalAlignment.Center};

    void AtmospherePage(StackPanel panel)
    {
        var (time,weather)=SkyLandscape.Decode(S.Atmosphere);
        var main=new StackPanel();
        var more=new StackPanel{Visibility=Visibility.Collapsed};
        var times=new Border[DayParts.Length];
        var skies=new Border[SkyChoices.Length];
        var levels=new Button[3];
        var clock=T("",11,false,Gray);
        var forecast=T("",11,false,Gray);
        var accent=S.Tint?Gold:Brushes.White;
        var ink=S.Tint?Mint:Brushes.White;
        var muted=Paint("#BB151820");
        var selected=Paint(S.Tint?"#153633":"#33333A");
        var enabled=Switch("Фон",S.Snow,v=>{S.Snow=v;DisplaySnow();Highlight();});
        enabled.Width=87;
        enabled.ToolTip="Показывать на островке небо и погодные эффекты";
        if(App.Preview)
            panel.Children.Add(Pair(T("Погода",17,true),B("Свернуть  ›",ClosePanel,108,"Свернуть и посмотреть выбранную сцену")));
        else panel.Children.Add(WeatherHeader(enabled));
        panel.Children.Add(main);panel.Children.Add(more);
        static Grid Heading(string name,FrameworkElement right)
        {
            var h=Pair(T(name,12.5,true),right);
            h.Margin=new(6,0,6,0);h.Height=24;
            return h;
        }
        void Pick(int day,int sky,bool followWeather=false)
        {
            if(S.Snow && time==day && weather==sky && (!followWeather || S.WeatherScene))return;
            if(followWeather)S.WeatherScene=true;
            time=day;weather=sky;
            S.Atmosphere=SkyLandscape.Compose(time,weather);
            S.Snow=true;
            ((Grid)enabled).Children.OfType<CheckBox>().Single().IsChecked=true;
            Change();DisplaySnow();Highlight();
            if(Motion)snow.Reveal(true);
        }
        void Highlight()
        {
            for(int i=0;i<times.Length;i++)
                times[i].BorderBrush=S.Snow && time==i?accent:Brushes.Transparent;
            for(int i=0;i<skies.Length;i++)
            {
                bool on=S.Snow && weather==i;
                skies[i].BorderBrush=on?ink:Brushes.Transparent;
                skies[i].Background=on?selected:muted;
            }
            for(int i=0;i<levels.Length;i++)
            {
                levels[i].Foreground=i==S.SkyStrength?ink:Gray;
                levels[i].Background=i==S.SkyStrength?selected:muted;
            }
            UpdateHint();
        }
        void UpdateHint()
        {
            clock.Text=!S.Snow?"Фон выключен":time==0?"По часам  ·  "+DateTime.Now.ToString("HH:mm"):"";
            forecast.Text=weather!=0?"Только оформление":
                S.WeatherScene && weatherNow is {} live?"По прогнозу  ·  "+live.Caption:"По сезону";
        }
        void ShowDetails(bool value)
        {
            main.Visibility=value?Visibility.Collapsed:Visibility.Visible;
            more.Visibility=value?Visibility.Visible:Visibility.Collapsed;
        }

        main.Children.Add(Heading("Время суток",clock));
        var dayRow=Row();
        var now=DateTime.Now;
        for(int i=0;i<times.Length;i++)
        {
            int k=i;
            var text=T(DayParts[k],11.5,true);
            text.HorizontalAlignment=HorizontalAlignment.Center;text.VerticalAlignment=VerticalAlignment.Bottom;
            text.Margin=new(0,0,0,4);
            var choice=B(DayParts[k],()=>Pick(k,weather),70,k==0?"По часам компьютера":DayParts[k]);
            choice.Height=49;choice.Padding=new(0);choice.Background=Brushes.Transparent;
            choice.Content=times[k]=new Border{
                Width=70,Height=49,CornerRadius=new(11),BorderThickness=new(1.6),Child=text,
                Background=k==0?SceneCard(k,now):DayCards[k]??=SceneCard(k,now)};
            System.Windows.Automation.AutomationProperties.SetName(choice,"Время суток · "+DayParts[k]);
            dayRow.Children.Add(choice);
        }
        main.Children.Add(dayRow);
        main.Children.Add(Heading("Погода",forecast));
        Brush[] colors=[Mint,Gold,Paint("#C2D8F7"),Gray,Blue,Paint("#CEADFF"),Paint("#CCEDFF"),Paint("#89E3F8")];
        for(int row=0;row<2;row++)
        {
            var line=Row();
            for(int i=0;i<4;i++)
            {
                int k=row*4+i;
                var choice=B(SkyChoices[k],()=>Pick(time,k,k==0),89,k==0?"По прогнозу, если он доступен, иначе по сезону":SkyChoices[k]);
                choice.Height=32;choice.Padding=new(0);choice.Background=Brushes.Transparent;
                choice.Content=skies[k]=new Border{Width=89,Height=32,CornerRadius=new(11),BorderThickness=new(1.3),
                    Child=Row(WeatherMark(k,S.Tint?colors[k]:Brushes.White),T(SkyChoices[k],11.5,true))};
                System.Windows.Automation.AutomationProperties.SetName(choice,"Погода · "+SkyChoices[k]);
                line.Children.Add(choice);
            }
            main.Children.Add(line);
        }
        var tune=B("Ещё настройки  ›",()=>ShowDetails(true),113);
        tune.Height=23;tune.Margin=new(0);tune.Padding=new(0);
        tune.Foreground=ink;tune.Background=Brushes.Transparent;
        main.Children.Add(Heading("Интенсивность",tune));
        var strength=Row();
        string[] labels=["Мягко","Обычно","Ярко"];
        for(int i=0;i<levels.Length;i++)
        {
            int k=i;
            var button=B(labels[i],()=>{S.SkyStrength=k;Change();DisplaySnow();Highlight();},119);
            button.Height=26;
            strength.Children.Add(levels[i]=button);
        }
        main.Children.Add(strength);
        more.Children.Add(Pair(T("Дополнительные эффекты",15,true),B("‹  Назад",()=>ShowDetails(false),92)));
        more.Children.Add(Switch("Искры при раскрытии",S.SkySparkles,v=>{S.SkySparkles=v;DisplaySnow();}));
        more.Children.Add(Switch("Вспышки молний во время грозы",S.SkyLightning,v=>{S.SkyLightning=v;DisplaySnow();}));
        more.Children.Add(Switch("Приглушать через 20 секунд покоя",S.IdleDim,v=>{S.IdleDim=v;DisplaySnow();}));
        Highlight();
        refresh=UpdateHint;
    }

    void AtmosphereChecks(Action<bool,string> check,Action<string> snap,string dir)
    {
        var time=new DateTime(2026,6,15,20,30,0);
        var storm=new Conditions(16,95,false);
        var actual=SkyLandscape.Select(0,time,storm);
        check(actual.Hour==20.5 && actual.Sky==Sky.Thunder && !actual.Ice,"Local clock and live thunder");
        check(SkyLandscape.Select(0,time,new Conditions(-2,75,false)).Ice &&
            !SkyLandscape.Select(0,time,null).Ice && SkyLandscape.Select(0,time.AddMonths(6),null).Ice,"Frost and seasonal fallback");
        check(SkyLandscape.Select(2,time,storm).Sky==Sky.Clear && storm.Sky==Sky.Thunder,"Manual sky leaves forecast intact");
        check(SkyLandscape.Decode(7)==(3,5) && SkyLandscape.Decode(8)==(4,7) &&
            SkyLandscape.Decode(1)==(1,1) && SkyLandscape.Decode(4)==(4,1),"Existing scene choices map to time and weather");
        double[] hours=[20.5,6.1,13,18.65,23];
        Sky[] effects=[Sky.Thunder,Sky.Clear,Sky.Cloud,Sky.Mist,Sky.Rain,Sky.Thunder,Sky.Snow,Sky.Snow];
        for(int t=0;t<hours.Length;t++)
        {
            bool match=true;
            for(int w=0;w<effects.Length;w++)
            {
                int mode=SkyLandscape.Compose(t,w);
                var scene=SkyLandscape.Select(mode,time,storm);
                match&=SkyLandscape.Decode(mode)==(t,w) && scene.Hour==hours[t] && scene.Sky==effects[w] && scene.Ice==(w==7);
            }
            check(match,"All weather choices stay independent during "+DayParts[t]);
        }
        S.Animate=true;S.Snow=true;
        snow.Options(7,2,true,true,true,false,false,1);
        check(snow.Rate==12,"Reduced sky refresh rate in games and on low battery");
        S.Atmosphere=4;Expand(true);if(revealing)CompleteReveal();
        Page(0);UpdateLayout();snap("weather-shortcut");
        static IEnumerable<T> Elements<T>(DependencyObject root) where T:DependencyObject
        {
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)
            {
                var child=VisualTreeHelper.GetChild(root,i);
                if(child is T match)yield return match;
                foreach(var nested in Elements<T>(child))yield return nested;
            }
        }
        void Click(Button b){b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));UpdateLayout();}
        Button Section(string name)=>Elements<Button>(Pages).Single(b=>b.Content as string==name);
        Button Option(string name)=>Elements<Button>(Pages).Single(b=>System.Windows.Automation.AutomationProperties.GetName(b)==name);
        Click(icons[WeatherTab]);
        check(tab==32 && icons[WeatherTab].IsVisible && icons[WeatherTab].Width==72 &&
            Elements<Button>(Pages).Count(b=>b.Content is Border)==DayParts.Length+SkyChoices.Length,
            "Weather shortcut shows both independent selectors");
        snap("atmosphere-settings");
        check(Pages.Content is ScrollViewer{ScrollableHeight:<1},"Time, weather and intensity fit without scrolling");
        check(snow.Playing && snow.Rate==(status.GamePid!=0 || (!status.Power && status.Battery is >=0 and <25)?12:24),
            "Atmosphere settings and motion");
        var current=weatherNow;
        var choice=Option("Погода · Гроза");
        Click(choice);
        check(SkyLandscape.Decode(S.Atmosphere)==(4,5) && S.Snow && weatherNow==current,
            "Changing weather preserves the chosen night and actual forecast");
        Click(Option("Время суток · Вечер"));snap("weather-evening-storm");
        check(SkyLandscape.Decode(S.Atmosphere)==(3,5) && choice==Option("Погода · Гроза"),
            "Changing daypart preserves the storm without rebuilding the controls");
        Click(Option("Погода · Облачно"));Click(Option("Время суток · Утро"));snap("weather-morning-cloud");
        check(SkyLandscape.Decode(S.Atmosphere)==(1,2),"Morning clouds");
        Click(Option("Время суток · Авто"));
        check(SkyLandscape.Decode(S.Atmosphere)==(0,2),"Following the clock preserves manual clouds");
        Click(Option("Время суток · Вечер"));Click(choice);
        Click(Section("Ещё настройки  ›"));snap("weather-detail");
        check(Section("‹  Назад").IsVisible && !choice.IsVisible,"Additional weather switches");
        Click(Section("‹  Назад"));
        check(choice.IsVisible && SkyLandscape.Decode(S.Atmosphere)==(3,5),"Return to the same selection");
        Click(Section("Город и прогноз"));
        check(tab==29 && icons[WeatherTab].Width==72 && Elements<TextBox>(Pages).Any(),"Forecast stays in Weather");
        snap("weather-city");
        var follow=Elements<CheckBox>(Pages).Single();
        follow.IsChecked=true;follow.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
        Click(Section("Эффекты"));
        check(tab==32 && SkyLandscape.Decode(S.Atmosphere)==(3,0) && S.WeatherScene && S.Snow,
            "Live weather follows the forecast without resetting evening");
        Click(Option("Время суток · Авто"));
        check(S.Atmosphere==0 && S.WeatherScene && weatherNow==current,"Clock and forecast both follow Auto");
        Page(7);UpdateLayout();snap("motion-options");
        check(!Elements<Button>(Pages).Any(b=>b.Content is Border || b.Content as string is "Графит" or "Закат VI") &&
            Elements<TextBlock>(Pages).Any(t=>t.Text=="Плавные анимации"),"Motion controls stay available without style presets");
    }
}
