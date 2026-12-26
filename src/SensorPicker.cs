using System.Text.RegularExpressions;
using LibreHardwareMonitor.Hardware;

namespace SensorWidget;

/// <summary>One sensor value, separate from the hardware library so the choices below can be tested.</summary>
public sealed record SensorData(HardwareType Hardware, string HardwareId, string HardwareName, SensorType Kind, string Id, string Name, double? Value);

/// <summary>
/// Chooses which sensors to show. Names differ between Intel, AMD and NVIDIA parts,
/// so each reading has a list of names, best first.
/// </summary>
public static class SensorPicker
{
    private static readonly string[] CpuTempNames = ["CPU Package", "Core (Tctl/Tdie)", "Core (Tdie)", "Core (Tctl)", "CPU Cores", "Core Average", "Core Max"];
    private static readonly string[] CpuPowerNames = ["CPU Package", "Package"];
    private static readonly string[] GpuTempNames = ["GPU Core", "GPU Hot Spot", "GPU VR SoC"];
    private static readonly string[] GpuPowerNames = ["GPU Package", "GPU Total", "GPU Power", "GPU PPT", "GPU Core", "12VHPWR Connector"];
    private static readonly string[] GpuLoadNames = ["GPU Core", "D3D 3D"];

    // Some laptops report thousands of watts. No single part of a PC uses this much.
    private const double MostWatts = 1500;

    public static double? CpuTemp(IReadOnlyList<SensorData> all)
    {
        // LibreHardwareMonitor 0.9.6 reads these about 45 degrees too high (its issue 2085). No reading is better than a wrong one.
        if (all.Any(s => s.Hardware == HardwareType.Cpu && Regex.IsMatch(s.HardwareName, @"Threadripper.* 99\d\d"))) return null;
        List<SensorData> cpu = all.Where(s => s.Hardware == HardwareType.Cpu && s.Kind == SensorType.Temperature
            && !s.Name.Contains("Distance", StringComparison.Ordinal)).ToList();
        return Named(cpu, CpuTempNames) ?? cpu.Where(s => s.Value > 0).Max(s => s.Value);
    }

    public static double? CpuWatts(IReadOnlyList<SensorData> all) =>
        Named(all.Where(s => s.Hardware == HardwareType.Cpu && s.Kind == SensorType.Power), CpuPowerNames);

    public static double? CpuLoad(IReadOnlyList<SensorData> all) =>
        all.FirstOrDefault(s => s.Hardware == HardwareType.Cpu && s.Kind == SensorType.Load && s.Name == "CPU Total")?.Value;

    public static bool IsGpu(HardwareType type) => type is HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel;

    /// <summary>The chosen graphics card, or else the one with the most memory of its own, so not the one inside the CPU.</summary>
    public static string? GpuId(IReadOnlyList<SensorData> all, string wanted)
    {
        var cards = all.Where(s => IsGpu(s.Hardware)).GroupBy(s => s.HardwareId).ToList();
        if (cards.Any(c => c.Key == wanted)) return wanted;
        return cards
            .OrderByDescending(c => c.Where(s => s.Name is "GPU Memory Total" or "D3D Dedicated Memory Total").Max(s => s.Value) ?? 0)
            .ThenBy(c => c.First().Hardware switch { HardwareType.GpuNvidia => 0, HardwareType.GpuAmd => 1, _ => 2 })
            .FirstOrDefault()?.Key;
    }

    public static (double? Temp, double? Watts, double? Load, string? Name) Gpu(IReadOnlyList<SensorData> all, string? id)
    {
        List<SensorData> card = all.Where(s => s.HardwareId == id && IsGpu(s.Hardware)).ToList();
        if (card.Count == 0) return default;
        List<SensorData> loads = card.Where(s => s.Kind == SensorType.Load).ToList();
        double? load = GpuLoadNames.Select(n => loads.Where(s => s.Name == n).Max(s => s.Value)).FirstOrDefault(v => v != null);
        return (Named(card.Where(s => s.Kind == SensorType.Temperature), GpuTempNames),
                Named(card.Where(s => s.Kind == SensorType.Power), GpuPowerNames), load, card[0].HardwareName);
    }

    /// <summary>The fan shown when none is chosen: a pump, then the CPU fan, then any motherboard fan that turns.</summary>
    public static string? AutomaticFan(IReadOnlyList<SensorData> all)
    {
        List<SensorData> turning = all.Where(s => s.Kind == SensorType.Fan && !IsGpu(s.Hardware) && s.Value > 0).ToList();
        return (turning.FirstOrDefault(s => Has(s, "pump")) ?? turning.FirstOrDefault(s => Has(s, "cpu")) ?? turning.FirstOrDefault())?.Id;
    }

    public static string FanTitle(string? sensorName) =>
        sensorName == null ? "Fan"
        : sensorName.Contains("pump", StringComparison.OrdinalIgnoreCase) ? "Pump"
        : sensorName.Contains("cpu", StringComparison.OrdinalIgnoreCase) ? "CPU fan"
        : "Fan";

    private static bool Has(SensorData s, string text) => s.Name.Contains(text, StringComparison.OrdinalIgnoreCase);

    // Without driver access some sensors report 0 instead of nothing, so 0 does not count.
    private static double? Named(IEnumerable<SensorData> sensors, string[] names)
    {
        List<SensorData> list = sensors.Where(s => s.Value > 0 && !(s.Kind == SensorType.Power && s.Value > MostWatts)).ToList();
        return names.Select(n => list.FirstOrDefault(s => s.Name == n)?.Value).FirstOrDefault(v => v != null);
    }
}
