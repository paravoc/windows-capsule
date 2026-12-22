using System.Net.Http;
using System.Text.Json;

namespace DynamicIsland.Core;

internal enum Sky { Clear, Cloud, Mist, Rain, Snow, Thunder }
internal sealed record PlaceResult(string Name, double Lat, double Lon);
internal sealed record Conditions(int Degrees, int Code, bool Day)
{
    internal Sky Sky => Code switch
    {
        0 or 1 => Sky.Clear, 2 or 3 => Sky.Cloud, 45 or 48 => Sky.Mist,
        71 or 73 or 75 or 77 or 85 or 86 => Sky.Snow, 95 or 96 or 99 => Sky.Thunder,
        _ => Sky.Rain
    };
    internal string Icon => Sky switch
    {
        Sky.Clear => Day ? "☀" : "☾", Sky.Cloud => "☁",
        Sky.Mist => "≋", Sky.Snow => "❄", Sky.Thunder => "ϟ", _ => "☂"
    };
    internal string Caption => Sky switch
    {
        Sky.Clear => Code==0 ? "Ясно" : "Малооблачно", Sky.Cloud => Code==2?"Облачно":"Пасмурно",
        Sky.Mist => "Туман", Sky.Snow => "Снег", Sky.Thunder => "Гроза",
        _ => Code<60 ? "Морось" : "Дождь"
    };
    internal string Temperature => (Degrees>0?"+":"")+Degrees+"°";
}

internal static class Weather
{
    static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect=false })
        { MaxResponseContentBufferSize = 256*1024 };
    internal static bool Valid(double lat, double lon) => lat is >=-90 and <=90 && lon is >=-180 and <=180;
    internal static string ForecastUrl(double lat,double lon)
    {
        if (!Valid(lat,lon)) throw new ArgumentOutOfRangeException();
        // Limit precision at the network boundary, including manual selections.
        return FormattableString.Invariant($"https://api.open-meteo.com/v1/forecast?latitude={lat:F1}&longitude={lon:F1}&current=temperature_2m,weather_code,is_day");
    }
    internal static async Task<Conditions> Current(double lat, double lon, CancellationToken token) =>
        ReadConditions(await Client.GetStringAsync(ForecastUrl(lat,lon),token));
    internal static async Task<PlaceResult[]> Search(string query,CancellationToken token)
    {
        string url="https://geocoding-api.open-meteo.com/v1/search?name="+Uri.EscapeDataString(query.Trim())+"&count=4&language=ru&format=json";
        return ReadPlaces(await Client.GetStringAsync(url,token));
    }
    internal static PlaceResult[] ReadPlaces(string json)
    {
        using var doc=JsonDocument.Parse(json);
        if(!doc.RootElement.TryGetProperty("results",out var results))return [];
        var places=new List<PlaceResult>();
        foreach(var p in results.EnumerateArray().Take(4))
        {
            if(!p.TryGetProperty("name",out var name) || string.IsNullOrWhiteSpace(name.GetString()) ||
                !p.TryGetProperty("latitude",out var x) || !p.TryGetProperty("longitude",out var y) ||
                !Valid(x.GetDouble(),y.GetDouble()))continue;
            var parts=new List<string>{name.GetString()!};
            foreach(var key in new[]{"admin1","country"})
                if(p.TryGetProperty(key,out var field) && field.GetString() is { Length: >0 } value && !parts.Contains(value))parts.Add(value);
            places.Add(new(string.Join(", ",parts), Math.Round(x.GetDouble(),3),Math.Round(y.GetDouble(),3)));
        }
        return places.ToArray();
    }
    internal static Conditions ReadConditions(string json)
    {
        using var doc=JsonDocument.Parse(json);
        var now=doc.RootElement.GetProperty("current");
        var c=now.GetProperty("temperature_2m").GetDouble();
        int code=now.GetProperty("weather_code").GetInt32();
        if(c is not (>=-100 and <=70) || code is not (0 or 1 or 2 or 3 or 45 or 48 or 51 or 53 or 55 or 56 or 57
           or 61 or 63 or 65 or 66 or 67 or 71 or 73 or 75 or 77 or 80 or 81 or 82 or 85 or 86 or 95 or 96 or 99))
            throw new JsonException();
        return new((int)Math.Round(c,MidpointRounding.AwayFromZero),code,now.GetProperty("is_day").GetInt32()==1);
    }
}
