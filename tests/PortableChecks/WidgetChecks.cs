using DynamicIsland.Core;
using System.Net;
using System.Net.NetworkInformation;
using System.Text.Json;

internal static class WidgetChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var url=Weather.ForecastUrl(52.532274,13.412358);
        check(url.Contains("latitude=52.5&longitude=13.4&") && !url.Contains("2274"),"Location precision reduced before weather request");
        check(!Weather.Valid(0,double.NaN) && !Weather.Valid(-95,3) && Weather.Valid(-44,179),"Forecast coordinate validation");
        check(Weather.ReadPlaces("{}").Length==0,"Unknown city has an empty list");
        var places=Weather.ReadPlaces("""{"results":[{"name":"Москва","admin1":"Москва","country":"Россия","latitude":55.7522,"longitude":37.6156},{"name":"No coordinates"}]}""");
        check(places is [{Name:"Москва, Россия",Lat:55.752,Lon:37.616}],"Geocoder skips incomplete results and keeps the selected city");
        var now=Weather.ReadConditions("""{"current":{"temperature_2m":-4.5,"weather_code":75,"is_day":0}}""");
        check(now is {Degrees:-5,Sky:Sky.Snow,Day:false},"Negative temperature and snow");
        check(new Conditions(5,61,false).Sky==Sky.Rain && new Conditions(17,0,false).Icon!=new Conditions(17,0,true).Icon,"Rain, sunlight and night");
        bool bad=false;
        try{Weather.ReadConditions("""{"current":{"temperature_2m":96,"weather_code":1,"is_day":1}}""");}
        catch(JsonException){bad=true;}
        check(bad,"No placeholder temperature on invalid response");
        check(VpnStatus.Tunnel(OperationalStatus.Up,"WireGuard Tunnel","work",true) &&
            VpnStatus.Tunnel(OperationalStatus.Up,"TAP-Windows Adapter V9","",true),"Common active tunnels");
        check(!VpnStatus.Tunnel(OperationalStatus.Down,"OpenVPN","VPN",true) &&
            !VpnStatus.Tunnel(OperationalStatus.Up,"Virtual Ethernet","Hyper-V",true) &&
            !VpnStatus.Tunnel(OperationalStatus.Up,"WireGuard","",false),"Inactive and unrelated virtual adapters ignored");
        check(!VpnStatus.Routable(IPAddress.Parse("169.254.9.9")) && !VpnStatus.Routable(IPAddress.Parse("fe80::a"))
            && VpnStatus.Routable(IPAddress.Parse("10.4.4.1")),"Link-local alone is insufficient to light VPN indicator");
    }
}
