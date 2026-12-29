using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using WinForms = System.Windows.Forms;

namespace SensorWidget;

public partial class MainWindow : Window
{
    // First three are a colour-blind-checked set for the shared temperature chart.
    private static readonly GraphSeries CpuTemp = new("CPU", Color.FromRgb(0x33, 0x8C, 0xED), r => r.CpuTemp);
    private static readonly GraphSeries GpuTemp = new("GPU", Color.FromRgb(0xE7, 0x66, 0x24), r => r.GpuTemp);
    private static readonly GraphSeries PsuTemp = new("Power supply", Color.FromRgb(0x00, 0xA8, 0x88), r => r.PsuTemp);
    private static readonly GraphSeries PumpRpm = new("Pump", Color.FromRgb(0x98, 0x87, 0xEF), r => r.PumpRpm);
    private static readonly GraphSeries CpuLoad = CpuTemp with { Value = r => r.CpuLoad };
    private static readonly GraphSeries GpuLoad = GpuTemp with { Value = r => r.GpuLoad };
    private static readonly GraphSeries PsuWatts = PsuTemp with { Value = r => r.PsuWatts };

    private readonly bool _demo;
    private readonly WidgetSettings _settings;
    private readonly SensorService _sensors;
    private readonly List<Reading> _history = [];
    private readonly WinForms.NotifyIcon _tray;
    private readonly System.Drawing.Icon _icon;
    private SettingsWindow? _settingsWindow;
    private bool _hasGpu, _hasFan, _hasPsu, _hasCpuTemp, _hasGpuTemp, _hasMemory, _hasVolume;

    public MainWindow(bool demo = false)
    {
        _demo = demo;
        _settings = demo ? new WidgetSettings { Opacity = 1 } : WidgetSettings.Load();
        InitializeComponent();

        Cpu.Setup("CPU", "°C", CpuTemp, 10);
        Gpu.Setup("GPU", "°C", GpuTemp, 10);
        Pump.Setup("Fan", "RPM", PumpRpm, 400);
        Psu.Setup("Power supply", "W", PsuWatts, 80);

        Gear.Click += (_, _) => OpenSettings();
        Min1.Click += (_, _) => SetSpan(1);
        Min5.Click += (_, _) => SetSpan(5);
        Min30.Click += (_, _) => SetSpan(30);
        MouseLeftButtonDown += (_, _) =>
        {
            if (_settings.Locked || Mouse.LeftButton != MouseButtonState.Pressed) return;
            DragMove();
            (_settings.Left, _settings.Top) = (Left, Top);
            _settings.Save();
        };

        _icon = MakeIcon();
        _tray = new WinForms.NotifyIcon { Icon = _icon, Text = "Jinn Sensor Widget", Visible = !demo, ContextMenuStrip = new WinForms.ContextMenuStrip() };
        _tray.ContextMenuStrip.Items.Add("Show or hide", null, (_, _) => ToggleVisible());
        _tray.ContextMenuStrip.Items.Add("Settings", null, (_, _) => OpenSettings());
        _tray.ContextMenuStrip.Items.Add("Exit", null, (_, _) => Close());
        _tray.DoubleClick += (_, _) => ToggleVisible();
        MouseRightButtonUp += (_, _) => _tray.ContextMenuStrip.Show(WinForms.Cursor.Position);

        _sensors = new SensorService(_settings);
        _sensors.Updated += r => Dispatcher.BeginInvoke(() => OnReading(r));
        _sensors.Failed += m => Dispatcher.BeginInvoke(() => Info.Text = "Sensor error: " + (m.Length > 40 ? m[..40] : m));

        Volume.AvailableChanged += available => { _hasVolume = available; ShowTiles(); };

        ApplySettings();
        Loaded += (_, _) =>
        {
            PlaceOnScreen();
            if (demo) return;
            _sensors.Start();
            Volume.Start();
        };
        Closed += (_, _) =>
        {
            _settingsWindow?.Close();
            Volume.Stop();
            _tray.Visible = false;
            _tray.Dispose();
            _icon.Dispose();
            _sensors.Dispose();
            if (!demo) _settings.Save();
        };
    }

    public void OpenSettings()
    {
        if (_settingsWindow != null)
        {
            _settingsWindow.Activate();
            return;
        }

        _settingsWindow = new SettingsWindow(_settings, _sensors.Fans, _sensors.Gpus);
        _settingsWindow.Changed += () => { ApplySettings(); _settings.Save(); _sensors.Refresh(); };
        _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    private void ToggleVisible()
    {
        if (IsVisible) Hide(); else Show();
    }

    private void SetSpan(int minutes)
    {
        _settings.ChartMinutes = minutes;
        _settings.Save();
        ApplySettings();
    }

    private void ApplySettings()
    {
        Card.Background = new SolidColorBrush(Color.FromArgb((byte)(255 * _settings.Opacity), 0x19, 0x19, 0x19));
        Card.LayoutTransform = new ScaleTransform(_settings.Scale, _settings.Scale);
        ShowTiles();
        Topmost = _settings.AlwaysOnTop;
        if (!_settings.AlwaysOnTop) SendToDesktop();

        Info.Text = $"every {_settings.IntervalSeconds.ToString("0.#", CultureInfo.InvariantCulture)} s";
        (Min1.Tag, Min5.Tag, Min30.Tag) = (On(1), On(5), On(30));
        foreach (LineGraph graph in new[] { Chart, Cpu.Graph, Gpu.Graph, Pump.Graph, Psu.Graph })
        {
            graph.Data = _history;
            graph.Span = TimeSpan.FromMinutes(_settings.ChartMinutes);
            graph.IntervalSeconds = _settings.IntervalSeconds;
            graph.InvalidateVisual();
        }
        if (_history.Count > 0) ShowReading(_history[^1]);

        string? On(int minutes) => _settings.ChartMinutes == minutes ? "on" : null;
    }

    private void OnReading(Reading reading)
    {
        _history.Add(reading);
        _hasGpu |= reading.GpuName != null;
        _hasCpuTemp |= reading.CpuTemp != null;
        _hasGpuTemp |= reading.GpuTemp != null;
        _hasMemory |= reading.Memory != null;
        _hasFan |= reading.FanName != null;
        _hasPsu |= reading.PsuWatts != null || reading.PsuTemp != null;
        ShowTiles();
        DateTime oldest = reading.Time.AddMinutes(-31);
        int expired = _history.FindIndex(r => r.Time >= oldest);
        if (expired > 0) _history.RemoveRange(0, expired);

        Info.Text = $"every {_settings.IntervalSeconds.ToString("0.#", CultureInfo.InvariantCulture)} s";
        ShowReading(reading);
        foreach (LineGraph graph in new[] { Chart, Cpu.Graph, Gpu.Graph, Pump.Graph, Psu.Graph }) graph.InvalidateVisual();
    }

    private void ShowReading(Reading r)
    {
        bool noDriver = r.CpuTemp == null && !_demo && SensorService.DriverVersion == null;
        ShowHeatOrLoad(Cpu, _hasCpuTemp, r.CpuTemp, r.CpuWatts, r.CpuLoad, _settings.CpuLimit, CpuTemp, CpuLoad);
        if (noDriver) Cpu.SetStatus(Level.Warning, "No driver");
        Cpu.ToolTip = noDriver ? "CPU and fan sensors need the PawnIO driver. Run the Jinn Sensor Widget installer again to add it."
            : _hasCpuTemp ? null : "The temperature of this CPU cannot be read, so its load is shown.";

        ShowHeatOrLoad(Gpu, _hasGpuTemp, r.GpuTemp, r.GpuWatts, r.GpuLoad, _settings.GpuLimit, GpuTemp, GpuLoad);
        Gpu.ToolTip = r.GpuName;

        // Many fans stop on purpose, so a stopped fan is only a problem when a lowest speed was set.
        bool slow = r.PumpRpm < _settings.PumpMinRpm;
        Pump.Rename(_settings.FanLabel != "" ? _settings.FanLabel : SensorPicker.FanTitle(r.FanName));
        Pump.Show(N(r.PumpRpm), Part(r.PumpPercent, "% speed setting") ?? " ",
            slow ? Level.Critical : r.PumpRpm == null ? Level.Warning : Level.Normal,
            r.PumpRpm == null ? "No signal" : r.PumpRpm > 0 ? "Slow" : "Stopped");

        if (r.Memory != null) Memory.Show(r.Memory);

        (Level level, string status) = Heat(r.PsuTemp, _settings.PsuLimit);
        Psu.Show(N(r.PsuWatts), Join(Part(r.PsuTemp, "°C"), r.PsuFanRpm == null ? null : $"fan {N(r.PsuFanRpm)} RPM"), level, status);

        // Graphics inside a CPU and very new CPUs often have no temperature. Then the load is the big number.
        static void ShowHeatOrLoad(Tile tile, bool hasTemp, double? temp, double? watts, double? load, double limit, GraphSeries heat, GraphSeries use)
        {
            tile.Measure(hasTemp ? "°C" : "% load", hasTemp ? heat : use, hasTemp ? 10 : 20);
            (Level level, string status) = hasTemp ? Heat(temp, limit) : (Level.Normal, "");
            tile.Show(N(hasTemp ? temp : load), Join(Part(watts, " W"), hasTemp ? Part(load, "% load") : null), level, status);
        }

        static string N(double? v) => v?.ToString("N0", CultureInfo.InvariantCulture) ?? "--";
        static string? Part(double? v, string unit) => v == null ? null : N(v) + unit;
        static string Join(params string?[] parts) => string.Join("  ·  ", parts.Where(p => p != null)) is { Length: > 0 } text ? text : " ";
        static (Level, string) Heat(double? v, double limit) =>
            v == null ? (Level.Warning, "No signal")
            : v >= limit + 10 ? (Level.Critical, "Too hot")
            : v >= limit ? (Level.Warning, "Hot")
            : (Level.Normal, "");
    }

    /// <summary>Shows the tiles that are switched on and that this PC has a sensor for. A part seen once stays, so a lost sensor is noticed.</summary>
    private void ShowTiles()
    {
        Cpu.Visibility = Shown(_settings.ShowCpu);
        Gpu.Visibility = Shown(_settings.ShowGpu && _hasGpu);
        Pump.Visibility = Shown(_settings.ShowPump && _hasFan);
        Psu.Visibility = Shown(_settings.ShowPsu && _hasPsu);
        Memory.Visibility = Shown(_settings.ShowMemory && _hasMemory);
        Volume.Visibility = Shown(_settings.ShowVolume && _hasVolume);
        GraphSeries[] lines = [.. _hasCpuTemp ? new[] { CpuTemp } : [], .. _hasGpuTemp ? new[] { GpuTemp } : [], .. _hasPsu ? new[] { PsuTemp } : []];
        ChartCard.Visibility = Shown(_settings.ShowChart && lines.Length > 0);
        Tiles.Columns = Tiles.Children.Cast<UIElement>().Count(t => t.Visibility == Visibility.Visible) == 1 ? 1 : 2;

        if (Chart.Series.SequenceEqual(lines)) return;
        Chart.Series = lines;
        Legend.Children.Clear();
        foreach (GraphSeries s in lines)
        {
            Legend.Children.Add(new Ellipse { Width = 8, Height = 8, Fill = new SolidColorBrush(s.Color), VerticalAlignment = VerticalAlignment.Center });
            Legend.Children.Add(new TextBlock { Text = s.Name, FontSize = 11, Margin = new Thickness(6, 0, 16, 0), Foreground = new SolidColorBrush(Color.FromRgb(0x9C, 0x9C, 0x9C)) });
        }

        static Visibility Shown(bool on) => on ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Fills the widget with made-up readings and saves a picture of it. No real sensor is read.</summary>
    public void SaveDemo(string file, bool laptop)
    {
        const double Gb = 1L << 30;
        var memory = laptop
            ? new MemoryReading(16 * Gb, 8.9 * Gb, 5.2 * Gb, 1.9 * Gb, 13.4 * Gb, 24 * Gb)
            : new MemoryReading(64 * Gb, 27.6 * Gb, 22.1 * Gb, 14.3 * Gb, 41.8 * Gb, 73 * Gb);
        _hasVolume = true;
        Volume.Show(new VolumeReading(laptop ? 35 : 62, laptop));
        DateTime now = DateTime.Now;
        for (int i = 150; i >= 0; i--)
        {
            double wave = Math.Sin(i / 14.0), small = Math.Sin(i / 3.0);
            OnReading(laptop
                ? new Reading(now.AddSeconds(-2 * i), 61 + 9 * wave + small, 24 + 8 * wave, 31 + 12 * wave, null, 5, 18 + 6 * wave, null, null, null, null, null, null, "Demo graphics", memory)
                : new Reading(now.AddSeconds(-2 * i), 52 + 8 * wave + small, 96 + 30 * wave, 24 + 10 * wave, 58 + 5 * Math.Sin(i / 30.0), 214 + 25 * wave, 71 + 8 * wave,
                    2380 + 40 * small, 80, 41 + Math.Sin(i / 50.0), 402 + 45 * wave, 720, "Pump Fan", "Demo card", memory));
        }
        UpdateLayout();
        Picture.Save(Card, file);
    }

    private void PlaceOnScreen()
    {
        Rect area = SystemParameters.WorkArea;
        var all = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
            SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        if (_settings.Left is double x && _settings.Top is double y && all.Contains(new Point(x + 60, y + 30)))
            (Left, Top) = (x, y);
        else
            (Left, Top) = (area.Right - ActualWidth - 20, area.Top + 20);
    }

    private static System.Drawing.Icon MakeIcon()
    {
        using var bitmap = new System.Drawing.Bitmap(32, 32);
        using (var g = System.Drawing.Graphics.FromImage(bitmap))
        using (var pen = new System.Drawing.Pen(System.Drawing.Color.FromArgb(0x33, 0x8C, 0xED), 4))
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.DrawLines(pen, new System.Drawing.Point[] { new(2, 22), new(10, 14), new(17, 20), new(29, 6) });
        }
        IntPtr handle = bitmap.GetHicon();
        try { return (System.Drawing.Icon)System.Drawing.Icon.FromHandle(handle).Clone(); }
        finally { DestroyIcon(handle); }
    }

    // --- Window placement: hidden from Alt+Tab, and kept behind other windows unless "always on top". ---

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        IntPtr handle = new WindowInteropHelper(this).Handle;
        SetWindowLongPtr(handle, GwlExStyle, GetWindowLongPtr(handle, GwlExStyle) | WsExToolWindow);
        HwndSource.FromHwnd(handle)!.AddHook(WndProc);
        if (!_settings.AlwaysOnTop) SendToDesktop();
    }

    private void SendToDesktop()
    {
        IntPtr handle = new WindowInteropHelper(this).Handle;
        if (handle != IntPtr.Zero) SetWindowPos(handle, HwndBottom, 0, 0, 0, 0, SwpNoSize | SwpNoMove | SwpNoActivate);
    }

    private IntPtr WndProc(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == WmWindowPosChanging && !_settings.AlwaysOnTop)
        {
            var position = Marshal.PtrToStructure<WindowPos>(lParam);
            position.InsertAfter = HwndBottom;
            position.Flags &= ~SwpNoZOrder;
            Marshal.StructureToPtr(position, lParam, false);
        }
        return IntPtr.Zero;
    }

    private const int GwlExStyle = -20, WmWindowPosChanging = 0x0046;
    private const uint SwpNoSize = 1, SwpNoMove = 2, SwpNoZOrder = 4, SwpNoActivate = 0x10;
    private static readonly IntPtr WsExToolWindow = 0x80, HwndBottom = 1;

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowPos
    {
        public IntPtr Hwnd, InsertAfter;
        public int X, Y, Cx, Cy;
        public uint Flags;
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr icon);
}
