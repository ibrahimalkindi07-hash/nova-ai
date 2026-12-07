using System;
using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Nova.Core.Agent;
using Nova.Utilities;

namespace Nova.Orchestrator.Agent.Tools
{
    /// <summary>
    /// Real weather lookup. Uses the Open-Meteo API — completely
    /// free, no API key required, generous rate limit. The agent
    /// can call this with just a place name and get a real,
    /// up-to-date weather reading.
    ///
    /// Open-Meteo expects a latitude/longitude, so this tool also
    /// calls Open-Meteo's free geocoding endpoint to resolve
    /// "Berlin" → (52.52, 13.41) before fetching the forecast.
    /// </summary>
    public sealed class WeatherTool : AgentToolBase
    {
        private const string GeocodeUrl = "https://geocoding-api.open-meteo.com/v1/search?name={0}&count=1";
        private const string ForecastUrl = "https://api.open-meteo.com/v1/forecast?latitude={0}&longitude={1}&current=temperature_2m,apparent_temperature,relative_humidity_2m,wind_speed_10m,weather_code&timezone=auto";

        private readonly HttpClient _http = new HttpClient();
        public WeatherTool()
            : base("weather_get", "Get the current weather for a place name (e.g. 'Berlin', 'Karachi'). Parameter: location (string). Uses the free Open-Meteo API — no API key required.", ToolCategory.SystemInfo, timeoutMs: 15_000)
        { }

        protected override async Task<ToolResult> ExecuteCoreAsync(ToolParameters p, CancellationToken ct)
        {
            var place = p.GetString("location");
            if (string.IsNullOrWhiteSpace(place)) return ToolResult.Failure("Missing required parameter 'location'.");

            try
            {
                var geo = await ResolveCoordinatesAsync(place, ct);
                if (geo == null) return ToolResult.Failure($"I couldn't find a place called '{place}'.");

                var (lat, lon, resolved) = geo.Value;
                var url = string.Format(CultureInfo.InvariantCulture, ForecastUrl, lat, lon);
                var json = await _http.GetStringAsync(url, ct);
                using var doc = JsonDocument.Parse(json);
                var current = doc.RootElement.GetProperty("current");

                var tempC = current.GetProperty("temperature_2m").GetDouble();
                var feelsC = current.GetProperty("apparent_temperature").GetDouble();
                var humidity = current.GetProperty("relative_humidity_2m").GetDouble();
                var wind = current.GetProperty("wind_speed_10m").GetDouble();
                var code = current.GetProperty("weather_code").GetInt32();

                var conditions = DescribeWeatherCode(code);
                var summary = $"{conditions} in {resolved}, {tempC:0.#}°C (feels like {feelsC:0.#}°C), humidity {humidity:0.#}%, wind {wind:0.#} km/h.";

                return ToolResult.Ok(summary, $"code={code} lat={lat} lon={lon}");
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "weather_get tool");
                return ToolResult.Failure($"Weather lookup failed: {ex.Message}");
            }
        }

        private async Task<(double Lat, double Lon, string ResolvedName)?> ResolveCoordinatesAsync(string place, CancellationToken ct)
        {
            var url = string.Format(GeocodeUrl, Uri.EscapeDataString(place));
            var json = await _http.GetStringAsync(url, ct);
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("results", out var results) || results.GetArrayLength() == 0)
            {
                return null;
            }
            var first = results[0];
            return (first.GetProperty("latitude").GetDouble(),
                    first.GetProperty("longitude").GetDouble(),
                    first.GetProperty("name").GetString() ?? place);
        }

        private static string DescribeWeatherCode(int code) => code switch
        {
            0 => "Clear sky",
            1 => "Mainly clear",
            2 => "Partly cloudy",
            3 => "Overcast",
            45 or 48 => "Fog",
            51 or 53 or 55 => "Drizzle",
            56 or 57 => "Freezing drizzle",
            61 or 63 or 65 => "Rain",
            66 or 67 => "Freezing rain",
            71 or 73 or 75 => "Snow",
            77 => "Snow grains",
            80 or 81 or 82 => "Rain showers",
            85 or 86 => "Snow showers",
            95 => "Thunderstorm",
            96 or 99 => "Thunderstorm with hail",
            _ => $"Weather code {code}"
        };
    }
}
