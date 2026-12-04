using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using ScanTalon.Domain.Scanning;

namespace ScanTalon.App.Services;

public sealed class AppSettings
{
    public string? ScannerAddress { get; set; }
    public string? ScannerName { get; set; }
    public ScanSource Source { get; set; } = ScanSource.Platen;
    public ColorMode ColorMode { get; set; } = ColorMode.Color;
    public int Resolution { get; set; } = 300;
    public ScanIntent Intent { get; set; } = ScanIntent.Document;
    public string PaperSize { get; set; } = "A4";
    public bool Duplex { get; set; }
    public bool RotateBacks180 { get; set; }
    public bool Straighten { get; set; } = true;
    public bool RemoveBlankPages { get; set; }
    public bool SearchablePdf { get; set; } = true;
    public string? OcrLanguage { get; set; }
    public string? SaveFolder { get; set; }
    public WindowPlacement? Window { get; set; }
}

/// <summary>Where the window was last time, in device-independent pixels.</summary>
public sealed record WindowPlacement(double Left, double Top, double Width, double Height, bool Maximized);

/// <summary>Remembers the user's choices in %LOCALAPPDATA%\ScanTalon\settings.json.</summary>
public sealed class SettingsStore
{
    public static string AppDataFolder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ScanTalon");

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };
    private readonly string _path = Path.Combine(AppDataFolder, "settings.json");

    public AppSettings Load()
    {
        try
        {
            return File.Exists(_path)
                ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_path), Json) ?? new AppSettings()
                : new AppSettings();
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            return new AppSettings();
        }
    }

    public void Save(AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(AppDataFolder);
            File.WriteAllText(_path, JsonSerializer.Serialize(settings, Json));
        }
        catch (IOException)
        {
            // Losing remembered settings is not worth interrupting the user for.
        }
    }
}
