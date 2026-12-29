using System.IO;
using System.Text.Json;

namespace SensorWidget;

public sealed class WidgetSettings
{
    public const double MinInterval = 1, MaxInterval = 60;

    public double IntervalSeconds { get; set; } = 2;
    /// <summary>Empty means automatic.</summary>
    public string PumpSensorId { get; set; } = "";
    /// <summary>Name on the fan tile. Empty means automatic.</summary>
    public string FanLabel { get; set; } = "";
    /// <summary>Empty means automatic.</summary>
    public string GpuId { get; set; } = "";

    // Amber at the limit, red 10 degrees above it.
    public double CpuLimit { get; set; } = 85;
    public double GpuLimit { get; set; } = 80;
    public double PsuLimit { get; set; } = 60;
    /// <summary>Warn when the fan or pump is slower than this. 0 means no warning, because many fans stop on purpose.</summary>
    public double PumpMinRpm { get; set; }

    public double Opacity { get; set; } = 0.9;
    public double Scale { get; set; } = 1;
    public bool ShowCpu { get; set; } = true;
    public bool ShowGpu { get; set; } = true;
    public bool ShowPump { get; set; } = true;
    public bool ShowPsu { get; set; } = true;
    public bool ShowMemory { get; set; } = true;
    public bool ShowVolume { get; set; } = true;
    public bool ShowChart { get; set; } = true;
    public int ChartMinutes { get; set; } = 5;

    public bool AlwaysOnTop { get; set; }
    public bool Locked { get; set; }
    public bool LogToFile { get; set; }
    public double? Left { get; set; }
    public double? Top { get; set; }

    public static string Folder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Jinn Widgets", "Sensor Widget");

    // Where the first version, before the Jinn Widgets name, kept its settings.
    private static string OldFilePath { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SensorWidget", "settings.json");

    private static string FilePath => Path.Combine(Folder, "settings.json");

    public static WidgetSettings Load()
    {
        WidgetSettings settings;
        try
        {
            bool old = !File.Exists(FilePath) && File.Exists(OldFilePath);
            settings = JsonSerializer.Deserialize<WidgetSettings>(File.ReadAllText(old ? OldFilePath : FilePath)) ?? new();
            if (old && settings.PumpSensorId != "") settings.FanLabel = "Pump";
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            settings = new();
        }

        settings.IntervalSeconds = Math.Clamp(settings.IntervalSeconds, MinInterval, MaxInterval);
        settings.Opacity = Math.Clamp(settings.Opacity, 0.4, 1);
        settings.Scale = Math.Clamp(settings.Scale, 0.8, 1.6);
        if (settings.ChartMinutes is not (1 or 5 or 30)) settings.ChartMinutes = 5;
        return settings;
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            string temp = FilePath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(temp, FilePath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Settings still apply for this session.
        }
    }
}
