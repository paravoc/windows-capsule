using DynamicIsland.Core;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Windows.Devices.Geolocation;

namespace DynamicIsland.UI;

public partial class TopWindow
{
    Conditions? weatherNow;
    DateTime weatherUpdated,weatherNext;
    int weatherVersion,searchVersion;
    bool weatherBusy;
    string weatherStatus="";
    bool HasCity=>S.CityLatitude is {} lat && S.CityLongitude is {} lon && Weather.Valid(lat,lon)
                  && !string.IsNullOrWhiteSpace(S.WeatherCity);

    void ShowWeather(Conditions? sky)
    {
        weatherNow=sky;
        Temperature.Text=sky?.Temperature??(weatherBusy?"Ищу…":"Погода");
        Temperature.Foreground=sky==null?Gray:Brushes.White;
        Temperature.FontSize=sky==null?12:15;
        SkyGlyph.Text=sky?.Icon??"☁";
        SkyGlyph.Foreground=sky?.Sky==Sky.Clear && sky.Day?Gold:Blue;
        MiniWeather.Text=SideWeather.Text=sky==null?"":sky.Icon+" "+sky.Temperature;
        MiniWeather.Foreground=SideWeather.Foreground=SkyGlyph.Foreground;
        string tooltip=sky==null?"Настроить погоду":$"{WeatherLabel} · {sky.Caption} · {weatherUpdated:HH:mm} · Open-Meteo";
        MiniWeather.ToolTip=SideWeather.ToolTip=tooltip;
        WeatherLink.ToolTip=tooltip+"\nПотяни за край островка, чтобы отделить";
        Compact();
        DisplaySnow();
        if(tab==29)UpdatePage();
    }

    string WeatherLabel=>S.WeatherLocation?"По геолокации":HasCity?S.WeatherCity:"Выбери место";

    void ConfigureWeather(PlaceResult? city,bool locate)
    {
        weatherVersion++;
        weatherBusy=false;
        S.WeatherLocation=locate;
        S.WeatherCity=city?.Name??"";
        S.CityLatitude=city?.Lat;S.CityLongitude=city?.Lon;
        weatherNext=default;
        weatherStatus="";
        Change();
        ShowWeather(null);
        PollWeather(locate);
    }

    async void PollWeather(bool requestAccess=false)
    {
        if(App.Checking || closed || weatherBusy || (!S.WeatherLocation && !HasCity) || DateTime.Now<weatherNext)return;
        int version=weatherVersion;
        bool locating=S.WeatherLocation;
        var token=widgetsLifetime.Token;
        weatherBusy=true;
        weatherStatus=locating?"Определяю местоположение…":"Обновляю данные…";
        try
        {
            double lat,lon;
            if(locating)
            {
                if(requestAccess)
                {
                    Pin(true);
                    Activate();
                    if(await Geolocator.RequestAccessAsync()!=GeolocationAccessStatus.Allowed)
                        throw new UnauthorizedAccessException();
                }
                if(version!=weatherVersion || closed)return;
                var geo=new Geolocator{DesiredAccuracy=PositionAccuracy.Default};
                // Background refresh uses previously granted access and never prompts.
                if(geo.LocationStatus is PositionStatus.Disabled or PositionStatus.NotAvailable)
                    throw new UnauthorizedAccessException();
                var fix=await geo.GetGeopositionAsync().AsTask(token);
                lat=fix.Coordinate.Point.Position.Latitude;
                lon=fix.Coordinate.Point.Position.Longitude;
            }
            else {lat=S.CityLatitude!.Value;lon=S.CityLongitude!.Value;}
            if(version!=weatherVersion || closed)return;
            locating=false;
            var sky=await Weather.Current(lat,lon,token);
            if(version!=weatherVersion || closed)return;
            weatherUpdated=DateTime.Now;
            weatherNext=weatherUpdated.AddMinutes(20);
            weatherStatus="";
            weatherNow=sky;
        }
        catch(Exception)
        {
            if(version!=weatherVersion || closed)return;
            weatherNext=DateTime.Now.AddMinutes(10);
            if(locating || DateTime.Now-weatherUpdated>TimeSpan.FromHours(1))weatherNow=null;
            weatherStatus=locating?"Геолокация недоступна. Введи город ниже.":"Нет данных. Попробую позже.";
            if(requestAccess && locating){S.WeatherLocation=false;Change();}
        }
        finally
        {
            if(!closed && version==weatherVersion)
            {
                weatherBusy=false;
                ShowWeather(weatherNow);
            }
        }
    }

    Grid WeatherHeader(UIElement action)
    {
        Button Section(string text,int page,double width)
        {
            var button=B(text,()=>{if(tab!=page)Page(page);},width);
            button.Height=26;
            button.Foreground=tab==page?Brushes.Black:Gray;
            button.Background=tab==page?(S.Tint?Gold:Brushes.White):Brushes.Transparent;
            return button;
        }
        var tabs=new Border{
            Background=Paint("#191A20"),CornerRadius=new(15),
            HorizontalAlignment=HorizontalAlignment.Left,
            Child=Row(Section("Эффекты",32,92),Section("Город и прогноз",29,130))
        };
        var header=Pair(tabs,action);
        header.Margin=new(5,1,3,3);
        return header;
    }

    void WeatherPage(StackPanel pnl)
    {
        int pageVersion=++searchVersion;
        var place=T("",15,true);
        var reading=T("",12,false,Gray);
        var degrees=T("",21,true,Blue);
        var clear=B("Выключить",()=>{ConfigureWeather(null,false);Page(29);},94,font:11);
        clear.Height=25;
        clear.ToolTip="Выключить прогноз и определение города";
        pnl.Children.Add(WeatherHeader(clear));
        var labels=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Children={place,reading}};
        pnl.Children.Add(Box(Pair(labels,degrees),51));
        var geo=B("По геолокации",()=>ConfigureWeather(null,true),149);
        geo.Foreground=Blue;
        var again=B("Обновить",()=>{weatherNext=default;PollWeather(S.WeatherLocation);},105);
        var settings=B("Windows ↗",()=>Launch("ms-settings:privacy-location"),98,"Доступ к геолокации",11);
        pnl.Children.Add(Row(geo,again,settings));
        var results=new StackPanel();
        var input=Entry("","Название города");
        input.MaxLength=80;
        input.GotFocus+=(_,_)=>Pin(true);
        var hint=T("Указать город вручную",12,false,Gray);
        hint.IsHitTestVisible=false;
        var find=new Button{Content="Найти",Width=78,Height=25,FontSize=12,Foreground=Mint};
        find.Click+=(_,_)=>Search();
        var search=Pair(new Grid{Children={hint,input}},find);
        pnl.Children.Add(Box(search,35));
        pnl.Children.Add(results);
        input.TextChanged+=(_,_)=>{
            hint.Visibility=input.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
            results.Children.Clear();
            pageVersion=++searchVersion;
        };
        input.KeyDown+=(_,e)=>{if(e.Key==Key.Enter){e.Handled=true;Search();}};
        async void Search()
        {
            if(closed || App.Checking || !find.IsEnabled)return;
            Pin(true);
            var query=input.Text.Trim();
            results.Children.Clear();
            if(query.Length<2){results.Children.Add(T("Введи хотя бы две буквы",12,false,Amber));return;}
            int generation=pageVersion;
            find.IsEnabled=false;
            try
            {
                var options=await Weather.Search(query,widgetsLifetime.Token);
                if(closed || tab!=29 || generation!=searchVersion)return;
                if(options.Length==0)results.Children.Add(T("Проверь название города",12,false,Amber));
                foreach(var option in options)
                {
                    var item=NoteRow(Pair(T(option.Name,12),Symbol("\uE76C",11,Blue)),
                        ()=>{ConfigureWeather(option,false);Page(29);},option.Name);
                    item.Height=29;item.ToolTip=option.Name;
                    results.Children.Add(item);
                }
            }
            catch(Exception)
            {
                if(!closed && generation==searchVersion)results.Children.Add(T("Не удалось выполнить поиск",12,false,Amber));
            }
            finally {find.IsEnabled=true;}
        }

        pnl.Children.Add(Switch("Менять фон по погоде",S.WeatherScene && S.Snow && SkyLandscape.Decode(S.Atmosphere).weather==0,v=>{
            S.WeatherScene=v;
            if(v){S.Atmosphere=SkyLandscape.Compose(SkyLandscape.Decode(S.Atmosphere).time,0);S.Snow=true;}
            DisplaySnow();
        }));
        var info=T("Для прогноза Open-Meteo получает координаты с точностью 0,1°. При поиске отправляется название города.",11,false,Gray);
        info.Margin=new(6,0,4,0);info.TextWrapping=TextWrapping.Wrap;
        pnl.Children.Add(info);
        var credit=B("Погода от Open-Meteo  ·  города GeoNames ↗",()=>Launch("https://open-meteo.com/"),font:10.5);
        credit.Height=19;credit.Background=Brushes.Transparent;credit.Foreground=Blue;
        pnl.Children.Add(credit);
        refresh=()=>{
            clear.IsEnabled=HasCity || S.WeatherLocation || weatherNow!=null;
            again.IsEnabled=clear.IsEnabled && !weatherBusy;
            geo.IsEnabled=!weatherBusy;
            place.Text=WeatherLabel;place.ToolTip=WeatherLabel;
            degrees.Text=weatherNow is {} v?"  "+v.Icon+" "+v.Temperature:"";
            reading.Text=weatherStatus!=""?weatherStatus:weatherNow!=null
                ?weatherNow.Caption+"  ·  "+weatherUpdated.ToString("HH:mm"):"Геолокация Windows или город";
            reading.ToolTip=reading.Text;
        };
    }
}
