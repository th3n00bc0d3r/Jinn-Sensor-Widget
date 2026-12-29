using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace SensorWidget;

/// <summary>Every change is applied and saved straight away.</summary>
public partial class SettingsWindow : Window
{
    private readonly WidgetSettings _settings;
    private bool _loading = true;

    public event Action? Changed;

    public SettingsWindow(WidgetSettings settings, IReadOnlyList<FanInput> fans, IReadOnlyList<GpuInput> gpus)
    {
        _settings = settings;
        InitializeComponent();
        // Small laptop screens are lower than the full list. The rest scrolls.
        MaxHeight = Math.Min(MaxHeight, SystemParameters.WorkArea.Height - 16);

        Interval.Value = settings.IntervalSeconds;
        IntervalText.Text = $"{settings.IntervalSeconds:0} s";
        CpuLimit.Text = Format(settings.CpuLimit);
        GpuLimit.Text = Format(settings.GpuLimit);
        PsuLimit.Text = Format(settings.PsuLimit);
        PumpMin.Text = Format(settings.PumpMinRpm);
        CardOpacity.Value = settings.Opacity;
        CardScale.Value = settings.Scale;
        ShowCpu.IsChecked = settings.ShowCpu;
        ShowGpu.IsChecked = settings.ShowGpu;
        ShowPump.IsChecked = settings.ShowPump;
        ShowPsu.IsChecked = settings.ShowPsu;
        ShowMemory.IsChecked = settings.ShowMemory;
        ShowVolume.IsChecked = settings.ShowVolume;
        ShowChart.IsChecked = settings.ShowChart;
        AlwaysOnTop.IsChecked = settings.AlwaysOnTop;
        Locked.IsChecked = settings.Locked;
        LogToFile.IsChecked = settings.LogToFile;
        Startup.IsChecked = StartupTask.IsEnabled();
        LogPath.Text = Path.Combine(WidgetSettings.Folder, "logs");

        FanLabel.Text = settings.FanLabel;
        Fill(PumpSensor, fans.Select(f => (f.Id, $"{f.Name} ({f.Rpm ?? 0:N0} RPM)")), settings.PumpSensorId);
        Fill(GpuSensor, gpus.Select(g => (g.Id, g.Name)), settings.GpuId);

        foreach (Slider slider in new[] { Interval, CardOpacity, CardScale }) slider.ValueChanged += (_, _) => Apply();
        foreach (TextBox box in new[] { CpuLimit, GpuLimit, PsuLimit, PumpMin, FanLabel }) box.TextChanged += (_, _) => Apply();
        foreach (CheckBox box in new[] { ShowCpu, ShowGpu, ShowPump, ShowPsu, ShowMemory, ShowVolume, ShowChart, AlwaysOnTop, Locked, LogToFile })
        {
            box.Checked += (_, _) => Apply();
            box.Unchecked += (_, _) => Apply();
        }
        PumpSensor.SelectionChanged += (_, _) => Apply();
        GpuSensor.SelectionChanged += (_, _) => Apply();
        Startup.Checked += (_, _) => SetStartup();
        Startup.Unchecked += (_, _) => SetStartup();
        _loading = false;
    }

    private static void Fill(ComboBox box, IEnumerable<(string Id, string Text)> choices, string chosen)
    {
        box.Items.Add(new ComboBoxItem { Content = "Automatic", Tag = "" });
        foreach ((string id, string text) in choices) box.Items.Add(new ComboBoxItem { Content = text, Tag = id });
        if (box.Items.Cast<ComboBoxItem>().All(i => (string)i.Tag != chosen))
            box.Items.Add(new ComboBoxItem { Content = "Chosen before, not found now", Tag = chosen });
        box.SelectedItem = box.Items.Cast<ComboBoxItem>().First(i => (string)i.Tag == chosen);
    }

    private void Apply()
    {
        if (_loading) return;
        _settings.IntervalSeconds = Math.Clamp(Interval.Value, WidgetSettings.MinInterval, WidgetSettings.MaxInterval);
        IntervalText.Text = $"{_settings.IntervalSeconds:0} s";
        _settings.PumpSensorId = (string)((ComboBoxItem)PumpSensor.SelectedItem).Tag;
        _settings.GpuId = (string)((ComboBoxItem)GpuSensor.SelectedItem).Tag;
        _settings.FanLabel = FanLabel.Text.Trim();
        _settings.CpuLimit = Parse(CpuLimit, _settings.CpuLimit, 30, 110);
        _settings.GpuLimit = Parse(GpuLimit, _settings.GpuLimit, 30, 110);
        _settings.PsuLimit = Parse(PsuLimit, _settings.PsuLimit, 30, 110);
        _settings.PumpMinRpm = Parse(PumpMin, _settings.PumpMinRpm, 0, 10000);
        _settings.Opacity = CardOpacity.Value;
        _settings.Scale = CardScale.Value;
        _settings.ShowCpu = ShowCpu.IsChecked == true;
        _settings.ShowGpu = ShowGpu.IsChecked == true;
        _settings.ShowPump = ShowPump.IsChecked == true;
        _settings.ShowPsu = ShowPsu.IsChecked == true;
        _settings.ShowMemory = ShowMemory.IsChecked == true;
        _settings.ShowVolume = ShowVolume.IsChecked == true;
        _settings.ShowChart = ShowChart.IsChecked == true;
        _settings.AlwaysOnTop = AlwaysOnTop.IsChecked == true;
        _settings.Locked = Locked.IsChecked == true;
        _settings.LogToFile = LogToFile.IsChecked == true;
        Changed?.Invoke();
    }

    private void SetStartup()
    {
        if (_loading) return;
        bool wanted = Startup.IsChecked == true;
        if (wanted ? StartupTask.Enable() : StartupTask.Disable()) return;
        _loading = true;
        Startup.IsChecked = !wanted;
        _loading = false;
        MessageBox.Show(this, "Windows did not accept the startup change.", Title);
    }

    // Half-typed or out-of-range numbers keep the last good value.
    private static double Parse(TextBox box, double current, double min, double max) =>
        double.TryParse(box.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && v >= min && v <= max ? v : current;

    private static string Format(double value) => value.ToString("0.#", CultureInfo.InvariantCulture);
}
