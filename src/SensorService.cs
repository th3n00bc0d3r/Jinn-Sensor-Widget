using System.Diagnostics;
using System.Globalization;
using System.IO;
using LibreHardwareMonitor.Hardware;

namespace SensorWidget;

public sealed record Reading(
    DateTime Time,
    double? CpuTemp, double? CpuWatts, double? CpuLoad,
    double? GpuTemp, double? GpuWatts, double? GpuLoad,
    double? PumpRpm, double? PumpPercent,
    double? PsuTemp, double? PsuWatts, double? PsuFanRpm,
    string? FanName = null, string? GpuName = null, MemoryReading? Memory = null);

public sealed record FanInput(string Id, string Name, double? Rpm);

public sealed record GpuInput(string Id, string Name);

/// <summary>Reads all sensors on its own thread, so slow hardware never freezes the widget.</summary>
public sealed class SensorService : IDisposable
{
    private readonly Thread _thread;
    private readonly AutoResetEvent _wake = new(false);
    private volatile bool _stop;
    private volatile WidgetSettings _settings;
    private volatile IReadOnlyList<FanInput> _fans = [];
    private volatile IReadOnlyList<GpuInput> _gpus = [];
    private string? _automaticFan;

    private CorsairPsuReader? _psu;
    private DateTime _nextPsuAttempt;
    private int _psuFailures;
    private StreamWriter? _log;
    private DateTime _logDay;

    /// <summary>Raised on the sensor thread.</summary>
    public event Action<Reading>? Updated;
    /// <summary>Raised on the sensor thread.</summary>
    public event Action<string>? Failed;

    public IReadOnlyList<FanInput> Fans => _fans;
    public IReadOnlyList<GpuInput> Gpus => _gpus;

    public SensorService(WidgetSettings settings)
    {
        _settings = settings;
        _thread = new Thread(Run) { IsBackground = true, Name = "Sensors" };
    }

    public void Start() => _thread.Start();

    /// <summary>Applies changed settings straight away, including a new interval.</summary>
    public void Refresh() => _wake.Set();

    private void Run()
    {
        var computer = NewComputer();
        try
        {
            computer.Open();
            while (!_stop)
            {
                var timer = Stopwatch.StartNew();
                try
                {
                    Reading reading = Sample(computer);
                    Log(reading);
                    Updated?.Invoke(reading);
                }
                catch (Exception ex)
                {
                    Failed?.Invoke(ex.Message);
                }

                TimeSpan rest = TimeSpan.FromSeconds(_settings.IntervalSeconds) - timer.Elapsed;
                _wake.WaitOne(rest > TimeSpan.FromMilliseconds(100) ? rest : TimeSpan.FromMilliseconds(100));
            }
        }
        catch (Exception ex)
        {
            Failed?.Invoke(ex.Message);
        }
        finally
        {
            _psu?.Dispose();
            _log?.Dispose();
            computer.Close();
        }
    }

    private Reading Sample(Computer computer)
    {
        List<SensorData> all = ReadAll(computer);
        _fans = all.Where(s => s.Kind == SensorType.Fan)
            .Select(s => new FanInput(s.Id, SensorPicker.IsGpu(s.Hardware) ? $"{s.HardwareName}: {s.Name}" : s.Name, s.Value)).ToList();
        _gpus = all.Where(s => SensorPicker.IsGpu(s.Hardware)).DistinctBy(s => s.HardwareId)
            .Select(s => new GpuInput(s.HardwareId, s.HardwareName)).ToList();

        // Once picked, the automatic fan stays the same. Otherwise a pump that stops would quietly be swapped for another fan.
        string fanId = _settings.PumpSensorId;
        if (fanId == "") fanId = _automaticFan ??= SensorPicker.AutomaticFan(all) ?? "";
        if (_automaticFan == "") _automaticFan = null;
        SensorData? fan = all.FirstOrDefault(s => s.Id == fanId);
        string controlId = fanId.Replace("/fan/", "/control/");
        SensorData? control = fan == null ? null : all.FirstOrDefault(s => s.Id == controlId && s.Kind == SensorType.Control);

        var gpu = SensorPicker.Gpu(all, SensorPicker.GpuId(all, _settings.GpuId));
        (double? psuTemp, double? psuWatts, double? psuFan) = ReadPsu();

        return new Reading(DateTime.Now,
            SensorPicker.CpuTemp(all), SensorPicker.CpuWatts(all), SensorPicker.CpuLoad(all),
            gpu.Temp, gpu.Watts, gpu.Load,
            fan?.Value, control?.Value, psuTemp, psuWatts, psuFan, fan?.Name, gpu.Name, MemoryService.Read());
    }

    private static List<SensorData> ReadAll(Computer computer)
    {
        var all = new List<SensorData>();
        foreach (IHardware hardware in computer.Hardware) Collect(hardware);
        return all;

        void Collect(IHardware hardware)
        {
            hardware.Update();
            foreach (ISensor s in hardware.Sensors)
                all.Add(new SensorData(hardware.HardwareType, hardware.Identifier.ToString(), hardware.Name, s.SensorType, s.Identifier.ToString(), s.Name, s.Value));
            foreach (IHardware sub in hardware.SubHardware) Collect(sub);
        }
    }

    private static Computer NewComputer() => new()
        { IsCpuEnabled = true, IsGpuEnabled = true, IsMotherboardEnabled = true };

    /// <summary>A text list of every sensor, for reports about a PC that shows the wrong thing.</summary>
    public static string Report()
    {
        var text = new System.Text.StringBuilder();
        text.AppendLine($"Jinn Sensor Widget {typeof(SensorService).Assembly.GetName().Version?.ToString(3)}, {Environment.OSVersion.VersionString}");
        text.AppendLine($"Administrator: {Environment.IsPrivilegedProcess}, sensor driver: {DriverVersion?.ToString() ?? "not installed"}");
        Computer computer = NewComputer();
        computer.Open();
        try
        {
            ReadAll(computer);
            Thread.Sleep(1000); // power and load need two readings
            List<SensorData> all = ReadAll(computer);
            foreach (var part in all.GroupBy(s => (s.Hardware, s.HardwareId, s.HardwareName)))
            {
                text.AppendLine().AppendLine($"{part.Key.Hardware}: {part.Key.HardwareName}  {part.Key.HardwareId}");
                foreach (SensorData s in part.Where(s => s.Kind is SensorType.Temperature or SensorType.Fan or SensorType.Control or SensorType.Power or SensorType.Load))
                    text.AppendLine(string.Create(CultureInfo.InvariantCulture, $"  {s.Kind,-12}{s.Name,-34}{s.Value,10:0.0}   {s.Id}"));
            }
            var gpu = SensorPicker.Gpu(all, SensorPicker.GpuId(all, ""));
            using CorsairPsuReader? psu = CorsairPsuReader.TryOpen(out string psuMessage);
            text.AppendLine().AppendLine("Automatic choices").AppendLine(string.Create(CultureInfo.InvariantCulture,
                $"  CPU {SensorPicker.CpuTemp(all):0.0} C, {SensorPicker.CpuWatts(all):0.0} W, {SensorPicker.CpuLoad(all):0.0}%"));
            text.AppendLine(string.Create(CultureInfo.InvariantCulture, $"  GPU {gpu.Name}: {gpu.Temp:0.0} C, {gpu.Watts:0.0} W, {gpu.Load:0.0}%"));
            text.AppendLine($"  Fan {SensorPicker.AutomaticFan(all) ?? "none"}");
            text.AppendLine(string.Create(CultureInfo.InvariantCulture, $"  Corsair power supply: {psuMessage} {psu?.TotalWatts():0.0} W"));
        }
        finally
        {
            computer.Close();
        }
        return text.ToString();
    }

    /// <summary>CPU and motherboard sensors need the PawnIO driver. Null if it is not installed.</summary>
    public static Version? DriverVersion => LibreHardwareMonitor.PawnIo.PawnIo.Version;

    private (double?, double?, double?) ReadPsu()
    {
        if (_psu == null)
        {
            if (DateTime.UtcNow < _nextPsuAttempt) return default;
            _psu = CorsairPsuReader.TryOpen(out _);
            _nextPsuAttempt = DateTime.UtcNow.AddSeconds(10);
            if (_psu == null) return default;
        }

        try
        {
            double? temp = _psu.VrmTemperature(), watts = _psu.TotalWatts(), fan = _psu.FanRpm();
            _psuFailures = temp == null && watts == null ? _psuFailures + 1 : 0;
            if (_psuFailures < 3) return (temp, watts, fan);
        }
        catch (Exception ex) when (ex is ObjectDisposedException or InvalidOperationException) { }

        // Reconnect, for example after sleep.
        _psu.Dispose();
        _psu = null;
        _psuFailures = 0;
        return default;
    }

    private void Log(Reading r)
    {
        if (!_settings.LogToFile)
        {
            _log?.Dispose();
            _log = null;
            return;
        }

        try
        {
            if (_log == null || _logDay != r.Time.Date)
            {
                _log?.Dispose();
                string folder = Path.Combine(WidgetSettings.Folder, "logs");
                Directory.CreateDirectory(folder);
                string path = Path.Combine(folder, $"sensors-{r.Time:yyyy-MM-dd}.csv");
                bool isNew = !File.Exists(path);
                _log = new StreamWriter(new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite));
                _logDay = r.Time.Date;
                if (isNew)
                    _log.WriteLine("time,cpu_c,cpu_w,cpu_load,gpu_c,gpu_w,gpu_load,pump_rpm,pump_percent,psu_c,psu_w,psu_fan_rpm");
            }

            double?[] values = [r.CpuTemp, r.CpuWatts, r.CpuLoad, r.GpuTemp, r.GpuWatts, r.GpuLoad,
                                r.PumpRpm, r.PumpPercent, r.PsuTemp, r.PsuWatts, r.PsuFanRpm];
            _log.WriteLine(r.Time.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "," +
                           string.Join(",", values.Select(v => v?.ToString("0.0", CultureInfo.InvariantCulture))));
            // Push to disk now, so the last rows survive a sudden shutdown.
            _log.Flush();
            ((FileStream)_log.BaseStream).Flush(flushToDisk: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Failed?.Invoke("Log file: " + ex.Message);
        }
    }

    public void Dispose()
    {
        _stop = true;
        _wake.Set();
        if (_thread.IsAlive) _thread.Join(TimeSpan.FromSeconds(4));
    }
}
