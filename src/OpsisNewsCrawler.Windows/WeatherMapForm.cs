using Microsoft.Web.WebView2.Core;
using OpsisNewsCrawler.Core;
using System.Globalization;
using System.Net;

namespace OpsisNewsCrawler.Windows;

/// <summary>Weather content over the common map window; external navigation remains denied.</summary>
internal sealed class WeatherMapForm : MapDetailForm
{
    public WeatherMapForm(GreekCity city, WeatherReading? reading, bool stored, Rectangle anchorBar)
        : base(BuildHtml(city, Loc.IsGreek ? city.NameEl : city.NameEn, reading, stored),
            Loc.T("app.name") + " — " + (Loc.IsGreek ? city.NameEl : city.NameEn),
            (Loc.IsGreek ? city.NameEl : city.NameEn) + "  ·  " + Loc.T("pk.weather.and.map"),
            anchorBar, 560, 380,
            ex => ex is WebView2RuntimeNotFoundException ? Loc.T("pk.microsoft.edge.webview2.runtime") :
                Loc.T("pk.the.map.could.not") + ex.GetType().Name + ": " + ex.Message)
    { }

    /// <summary>The page: a Leaflet map centred on the city with a box of the current weather. Every text is HTML-encoded.</summary>
    internal static string BuildHtml(GreekCity city, string name, WeatherReading? r, bool stored)
    {
        var greek = Loc.IsGreek;
        var culture = CultureInfo.GetCultureInfo("el-GR");
        string H(string s) => WebUtility.HtmlEncode(s);
        var rows = new List<string>();
        if (r is null)
        {
            rows.Add(H(Loc.T("pk.no.weather.data.yet")));
        }
        else
        {
            var kind = WeatherInfo.KindOf(r.Code);
            rows.Add("<b>" + H(WeatherInfo.KindName(kind, greek)) + "</b>  " + r.TemperatureC.ToString("0.0", culture) + " °C");
            if (r.FeelsLikeC is { } feels) rows.Add(H(Loc.T("weather.feels")) + ": " + feels.ToString("0.0", culture) + " °C");
            rows.Add(H(Loc.T("weather.wind"))+": "+r.WindKmh.ToString("0",culture)+" km/h"+
                (r.WindFromDegrees>=0?" "+H(Loc.T(new[]{"wind.n","wind.ne","wind.e","wind.se","wind.s","wind.sw","wind.w","wind.nw"}[WeatherInfo.CompassIndex(r.WindFromDegrees)])):""));
            if (r.GustsKmh is { } gusts) rows.Add(H(Loc.T("weather.gusts")) + ": " + gusts.ToString("0", culture) + " km/h");
            if(r.HumidityPercent>=0)rows.Add(H(Loc.T("weather.humidity"))+": "+r.HumidityPercent+"%");
            if (r.PrecipitationMm is { } rain) rows.Add(H(Loc.T("weather.rain")) + ": " + rain.ToString("0.0", culture) + " mm");
            if (r.CloudPercent is { } cloud) rows.Add(H(Loc.T("weather.cloud")) + ": " + cloud + "%");
            if (r.PressureHpa is { } pressure) rows.Add(H(Loc.T("weather.pressure")) + ": " + pressure.ToString("0", culture) + " hPa");
            if (!string.IsNullOrWhiteSpace(r.Source))
                rows.Add(H(Loc.T("diag.source")) + ": " + H(r.Source));
            rows.Add("<span class='muted'>" + H(Loc.T("pk.data.time")) + ": " + r.At.ToLocalTime().ToString("dd/MM/yyyy HH:mm", culture) + (stored ? " · " + H(Loc.T("pk.stored.data")) : "") + "</span>");
        }
        var lat = city.Lat.ToString("0.####", CultureInfo.InvariantCulture);
        var lon = city.Lon.ToString("0.####", CultureInfo.InvariantCulture);
        var dark = Theme.IsDark;
        var offline = Loc.T("pk.the.map.needs.an");
        return @"<!DOCTYPE html><html lang='" + H(Loc.Language) + "' dir='" + (Loc.IsRtl?"rtl":"ltr") + @"'><head><meta charset='utf-8'><meta name='viewport' content='width=device-width, initial-scale=1'><meta name='referrer' content='origin-when-cross-origin'>
<link rel='stylesheet' href='https://unpkg.com/leaflet@1.9.4/dist/leaflet.css' integrity='sha256-p4NxAoJBhIIN+hmNHrzRCf9tD/miZyoHS5obTRR9BMY=' crossorigin=''>
<script src='https://unpkg.com/leaflet@1.9.4/dist/leaflet.js' integrity='sha256-20nQCchB9co0qIjJZRGuk2/Z9VM+kNiyxNV1lvTlZBo=' crossorigin=''></script>
<style>
html,body{margin:0;height:100%;font-family:'Segoe UI',sans-serif;background:#1e1e1e}
body{display:grid;grid-template-columns:minmax(160px,35%) minmax(0,1fr);overflow:hidden}
#map{position:relative;min-width:0;min-height:0;color:#ddd;display:flex;align-items:center;justify-content:center;text-align:center;direction:ltr}
.map-status{position:absolute;z-index:900;inset:auto 8px 26px 8px;background:#202024;color:#fff;padding:6px;border-radius:4px;font-size:12px;pointer-events:none}
.map-status[hidden]{display:none}
.box{box-sizing:border-box;min-width:0;min-height:0;padding:14px;overflow:auto;font-size:13px;line-height:1.45;overflow-wrap:anywhere;
background:" + (dark ? "#202024" : "#ffffff") + ";color:" + (dark ? "#f5f5f5" : "#222222") + @";border-inline-end:1px solid " + (dark ? "#50505b" : "#d6d6de") + @"}
.box h3{margin:0 0 10px 0;font-size:17px;line-height:1.25}
.readings{list-style:none;padding:0;margin:0;display:grid;gap:6px}
.readings li{padding:5px 0;border-bottom:1px solid currentColor;border-bottom-color:rgba(127,127,127,.23)}
.readings li:first-child{font-size:15px}.muted{font-size:11px}
@media(max-width:440px){body{grid-template-columns:minmax(0,1fr);grid-template-rows:minmax(100px,42%) minmax(0,1fr)}.box{border-inline-end:0;border-bottom:1px solid gray}.readings{grid-template-columns:repeat(auto-fit,minmax(120px,1fr))}}
@media(forced-colors:active){.box{background:Canvas;color:CanvasText;border-color:CanvasText}.readings li{border-color:CanvasText}}
</style></head><body>
<aside class='box' aria-labelledby='weather-title'><h3 id='weather-title'>" + H(name) + "</h3><ul class='readings'><li>" + string.Join("</li><li>", rows) + @"</li></ul></aside>
<div id='map'>" + H(offline) + @"</div>
<script>
if (typeof L !== 'undefined') {
  document.getElementById('map').textContent = '';
  var map = L.map('map').setView([" + lat + ", " + lon + @"], 11);
  var status=document.createElement('div');status.className='map-status';status.hidden=true;status.setAttribute('role','status');
  status.textContent=" + System.Text.Json.JsonSerializer.Serialize(offline) + @";
  document.getElementById('map').appendChild(status);
  var tiles=L.tileLayer('https://tile.openstreetmap.org/{z}/{x}/{y}.png', {maxZoom:18, attribution:'&copy; OpenStreetMap contributors'});
  var errors=0,loaded=0;
  tiles.on('loading',function(){errors=0;loaded=0;});
  tiles.on('tileerror',function(){errors++;status.hidden=false;});
  tiles.on('tileload',function(){loaded++;});
  tiles.on('load',function(){status.hidden=errors===0;});
  tiles.addTo(map);
  L.marker([" + lat + ", " + lon + @"]).addTo(map);
}
</script></body></html>";
    }

}
