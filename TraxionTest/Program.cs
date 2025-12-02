using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Xml.Linq;

class Program
{
    static async Task Main(string[] args)
    {
        string? apiKey = "b98fa3c329f0c06cf85fd8ec5cf0bab7";
        string logFilePath = Environment.GetEnvironmentVariable("LOG_FILE_PATH") ?? (args.Length > 1 ? args[1] : null);
        if (!string.IsNullOrWhiteSpace(logFilePath))
        {
            Logger.EnableFileLogging(logFilePath);
        }

        Logger.LogInfo("Application starting");

        if (string.IsNullOrWhiteSpace(apiKey))
        {
            Logger.LogError("Missing API key. Set OPENWEATHER_APIKEY or pass it as the first argument.");
            return;
        }

        Logger.LogInfo($"Using key len={apiKey.Length}");

        string city = args.Length > 2 && !string.IsNullOrWhiteSpace(args[2])
              ? args[2]
              : Prompt("City (e.g., Manila,Cebu,Davao): ");

        var http = new HttpClient { BaseAddress = new Uri("https://api.openweathermap.org/") };

        try
        {
            var uri = $"data/2.5/weather?q={Uri.EscapeDataString(city)}&appid={Uri.EscapeDataString(apiKey)}&units=metric";
            Logger.LogDebug($"Request: {http.BaseAddress}{uri}");

            var resp = await http.GetAsync(uri);
            if (!resp.IsSuccessStatusCode)
            {
                Logger.LogWarning($"Error {(int)resp.StatusCode}: {resp.ReasonPhrase}");
                var errBody = await resp.Content.ReadAsStringAsync();
                Logger.LogWarning("Response body: " + errBody);
                return;
            }

            var contentType = resp.Content.Headers.ContentType?.MediaType ?? string.Empty;
            var isXml = contentType.Contains("xml", StringComparison.OrdinalIgnoreCase)
                        || uri.Contains("mode=xml", StringComparison.OrdinalIgnoreCase);

            if (isXml)
            {
                var stream = await resp.Content.ReadAsStreamAsync();
                var xdoc = XDocument.Load(stream);
                var root = xdoc.Root;
                var cityEl = root?.Element("city");
                var name = cityEl?.Attribute("name")?.Value ?? root?.Element("name")?.Value ?? "n/a";
                var country = cityEl?.Element("country")?.Value ?? "n/a";
                var tempStr = root?.Element("temperature")?.Attribute("value")?.Value;
                double.TryParse(tempStr, out var temp);
                var desc = root?.Element("weather")?.Attribute("value")?.Value ?? "n/a";
                var windSpeedStr = root?.Element("wind")?.Element("speed")?.Attribute("value")?.Value;
                double.TryParse(windSpeedStr, out var windSpeed);

                Console.WriteLine($"{name}, {country} - {desc}");
                Console.WriteLine($"Temp: {temp:F1} °C");
                Console.WriteLine($"Wind: {windSpeed} m/s");

                Logger.LogInfo($"Displayed XML weather for {name}, {country}");
            }
            else
            {
                var doc = await JsonSerializer.DeserializeAsync<WeatherResponse>(
                    await resp.Content.ReadAsStreamAsync(),
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                if (doc == null)
                {
                    Logger.LogWarning("No data returned (deserialized object was null).");
                    Console.WriteLine("No data returned.");
                    return;
                }

                Console.WriteLine($"{doc.Name}, {doc.Sys?.Country} - {doc.Weather?[0]?.Description ?? "n/a"}");
                Console.WriteLine($"Temp: {doc.Main?.Temp:F1} °C (feels like {doc.Main?.FeelsLike:F1} °C)");
                Console.WriteLine($"Humidity: {doc.Main?.Humidity}%, Pressure: {doc.Main?.Pressure} hPa");
                Console.WriteLine($"Wind: {doc.Wind?.Speed} m/s, gust: {doc.Wind?.Gust ?? 0} m/s");

                Logger.LogInfo($"Displayed JSON weather for {doc.Name}, {doc.Sys?.Country}");
            }
        }
        catch (Exception ex)
        {
            Logger.LogError("Unhandled exception while fetching weather", ex);
        }
        finally
        {
            Logger.LogInfo("Application ending");
            Logger.Shutdown(); 
        }
    }

    static string Prompt(string label)
    {
        Console.Write(label);
        return Console.ReadLine() ?? string.Empty;
    }
}


internal record WeatherResponse(
    string? Name,
    Weather[]? Weather,
    Main? Main,
    Wind? Wind,
    Sys? Sys
);

internal record Weather(string? Description);

internal record Main(
    double Temp,
    [property: JsonPropertyName("feels_like")] double FeelsLike,
    int? Pressure,
    int? Humidity
);

internal record Wind(double Speed, double? Gust);

internal record Sys(string? Country);
static class Logger
{
    private static readonly object _lock = new();
    private static StreamWriter? _fileWriter;
    private static bool _fileEnabled = false;

    public static void EnableFileLogging(string path)
    {
        try
        {
            var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read);
            _fileWriter = new StreamWriter(stream) { AutoFlush = true };
            _fileEnabled = true;
            LogInfo($"File logging enabled to: {Path.GetFullPath(path)}");
        }
        catch (Exception ex)
        {
            _fileEnabled = false;
            LogWarning($"Failed to enable file logging: {ex.Message}");
        }
    }

    public static void LogInfo(string message) => Log("INFO", message);
    public static void LogWarning(string message) => Log("WARN", message);
    public static void LogError(string message, Exception? ex = null)
    {
        var full = ex == null ? message : $"{message} - Exception: {ex.Message}\n{ex.StackTrace}";
        Log("ERROR", full);
    }
    public static void LogDebug(string message) => Log("DEBUG", message);

    private static void Log(string level, string message)
    {
        var text = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] {message}";
        lock (_lock)
        {
            Console.WriteLine(text);
            if (_fileEnabled && _fileWriter != null)
            {
                try
                {
                    _fileWriter.WriteLine(text);
                }
                catch
                {
                   
                }
            }
        }
    }

    public static void Shutdown()
    {
        lock (_lock)
        {
            try
            {
                _fileWriter?.Flush();
                _fileWriter?.Dispose();
            }
            catch { }
            finally
            {
                _fileWriter = null;
                _fileEnabled = false;
            }
        }
    }
}

//for OOP principles I only use Encapsulation and Abstraction in this code snippet
//Inheritance was not used as there was no need to create a derived class from a base class
//Polymorphism was not used as there were no methods that required different implementations based on the object type
//I was able to integrate the API from the openweathermap.org and should handle the JSON and XML responses correctly based on the content type
//Use of logging class that should log all error and warnings. 
//I made the code readable and simple as I can
