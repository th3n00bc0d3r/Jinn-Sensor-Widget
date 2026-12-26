using LibreHardwareMonitor.Hardware;
using SensorWidget;
using Xunit;

/// <summary>Sensor names as LibreHardwareMonitor 0.9.6 reports them for different makes of hardware.</summary>
public class SensorPickerTests
{
    private static SensorData S(HardwareType type, SensorType kind, string name, double? value, string hardware = "a") =>
        new(type, hardware, hardware, kind, $"/{hardware}/{kind}/{name}", name, value);

    [Theory]
    [InlineData("CPU Package")]
    [InlineData("Core (Tctl/Tdie)")]
    [InlineData("Core (Tdie)")]
    [InlineData("Core (Tctl)")]
    [InlineData("CPU Cores")]
    [InlineData("Some future name")]
    public void Cpu_temperature_is_found_for_every_make(string name) =>
        Assert.Equal(55, SensorPicker.CpuTemp([S(HardwareType.Cpu, SensorType.Temperature, name, 55)]));

    [Fact]
    public void Cpu_distance_to_limit_is_not_a_temperature() =>
        Assert.Null(SensorPicker.CpuTemp([S(HardwareType.Cpu, SensorType.Temperature, "Core #1 Distance to TjMax", 60)]));

    [Fact]
    public void Zero_from_a_missing_driver_is_no_reading()
    {
        SensorData[] all = [S(HardwareType.Cpu, SensorType.Temperature, "CPU Package", 0), S(HardwareType.Cpu, SensorType.Power, "CPU Package", 0)];
        Assert.Null(SensorPicker.CpuTemp(all));
        Assert.Null(SensorPicker.CpuWatts(all));
    }

    [Theory]
    [InlineData("CPU Package")]
    [InlineData("Package")]
    public void Cpu_power_is_found_for_intel_and_amd(string name) =>
        Assert.Equal(88, SensorPicker.CpuWatts([S(HardwareType.Cpu, SensorType.Power, name, 88)]));

    [Fact]
    public void Card_with_most_own_memory_wins_over_the_one_in_the_cpu()
    {
        SensorData[] all =
        [
            S(HardwareType.GpuAmd, SensorType.SmallData, "GPU Memory Total", 512, "inside-cpu"),
            S(HardwareType.GpuAmd, SensorType.SmallData, "GPU Memory Total", 16384, "card"),
        ];
        Assert.Equal("card", SensorPicker.GpuId(all, ""));
        Assert.Equal("inside-cpu", SensorPicker.GpuId(all, "inside-cpu"));
        Assert.Equal("card", SensorPicker.GpuId(all, "removed card"));
    }

    [Fact]
    public void Intel_graphics_without_temperature_still_shows_load_and_power()
    {
        SensorData[] all =
        [
            S(HardwareType.GpuIntel, SensorType.Power, "GPU Power", 6), S(HardwareType.GpuIntel, SensorType.Load, "D3D 3D", 12),
            S(HardwareType.GpuIntel, SensorType.Load, "D3D Video Decode", 90),
        ];
        Assert.Equal((null, 6, 12, "a"), SensorPicker.Gpu(all, SensorPicker.GpuId(all, "")));
    }

    // From public LibreHardwareMonitor reports of a Lenovo Legion laptop and two workstations.
    [Fact]
    public void Impossible_power_is_ignored() =>
        Assert.Null(SensorPicker.CpuWatts([S(HardwareType.Cpu, SensorType.Power, "Package", 16465.6)]));

    [Theory]
    [InlineData("AMD Ryzen Threadripper 9980X 64-Cores", null)]
    [InlineData("AMD Ryzen Threadripper PRO 9975WX 32-Cores", null)]
    [InlineData("AMD Ryzen 9 9950X3D", 96.75)]
    [InlineData("AMD Ryzen Threadripper 3970X 32-Core", 96.75)]
    public void Wrong_threadripper_temperature_is_not_shown(string cpu, double? expected) =>
        Assert.Equal(expected, SensorPicker.CpuTemp([S(HardwareType.Cpu, SensorType.Temperature, "Core (Tctl/Tdie)", 96.75, cpu)]));

    [Fact]
    public void Graphics_inside_a_ryzen_use_the_soc_temperature() =>
        Assert.Equal((51, 19, 3, "a"), SensorPicker.Gpu(
        [
            S(HardwareType.GpuAmd, SensorType.Temperature, "GPU VR SoC", 51), S(HardwareType.GpuAmd, SensorType.Power, "GPU Core", 19),
            S(HardwareType.GpuAmd, SensorType.Load, "GPU Core", 3),
        ], "a"));

    [Fact]
    public void No_card_gives_no_reading()
    {
        Assert.Null(SensorPicker.GpuId([], ""));
        Assert.Equal((null, null, null, null), SensorPicker.Gpu([], null));
    }

    [Fact]
    public void Automatic_fan_prefers_pump_then_cpu_and_skips_stopped_and_graphics_fans()
    {
        SensorData gpu = S(HardwareType.GpuNvidia, SensorType.Fan, "GPU Fan 1", 1500), other = S(HardwareType.SuperIO, SensorType.Fan, "Fan #2", 900),
            cpu = S(HardwareType.SuperIO, SensorType.Fan, "CPU Fan", 1000), pump = S(HardwareType.SuperIO, SensorType.Fan, "Pump Fan", 2500);
        Assert.Equal(pump.Id, SensorPicker.AutomaticFan([gpu, other, cpu, pump]));
        Assert.Equal(cpu.Id, SensorPicker.AutomaticFan([gpu, other, cpu, pump with { Value = 0 }]));
        Assert.Equal(other.Id, SensorPicker.AutomaticFan([gpu, other]));
        Assert.Null(SensorPicker.AutomaticFan([gpu]));
    }
}
