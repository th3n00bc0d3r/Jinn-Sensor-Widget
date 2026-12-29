using System.Globalization;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace SensorWidget;

/// <summary>The Windows volume as a horizontal bar, and a speaker button that mutes and unmutes.</summary>
public partial class VolumeCard : System.Windows.Controls.UserControl
{
    private const double ThumbWidth = 14;
    private static readonly Brush Ink = new SolidColorBrush(Color.FromRgb(0xEF, 0xEF, 0xEF));
    private static readonly Brush Dim = new SolidColorBrush(Color.FromRgb(0x7A, 0x7A, 0x7A));

    // Follows the volume keys, the taskbar and a change of playback device.
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(400) };
    private bool _showing, _muted;

    /// <summary>Raised when a playback device appears or goes away.</summary>
    public event Action<bool>? AvailableChanged;
    private bool _available;

    public VolumeCard()
    {
        InitializeComponent();
        _timer.Tick += (_, _) => Refresh();
        Speaker.Click += (_, _) =>
        {
            VolumeService.SetMuted(!_muted);
            Refresh();
        };
        Level.ValueChanged += (_, e) =>
        {
            if (_showing) return;
            VolumeService.SetPercent(e.NewValue);
            // As in Windows: moving the bar also turns the sound back on.
            if (_muted) VolumeService.SetMuted(false);
            Show(new VolumeReading(Math.Round(e.NewValue), false));
        };

        // The whole bar can be clicked and dragged. Handled, so that the widget itself does not move.
        Level.PreviewMouseLeftButtonDown += (_, e) =>
        {
            Level.Focus();
            Level.CaptureMouse();
            MoveTo(e);
            e.Handled = true;
        };
        Level.PreviewMouseMove += (_, e) => { if (Level.IsMouseCaptured) MoveTo(e); };
        Level.PreviewMouseLeftButtonUp += (_, _) => Level.ReleaseMouseCapture();
        MouseWheel += (_, e) =>
        {
            Level.Value += Math.Sign(e.Delta) * Level.SmallChange;
            e.Handled = true;
        };
    }

    public void Start()
    {
        Refresh();
        _timer.Start();
    }

    public void Stop() => _timer.Stop();

    public void Show(VolumeReading v)
    {
        _muted = v.Muted;
        _showing = true;
        Level.Value = v.Percent;
        _showing = false;
        Level.Foreground = v.Muted ? Dim : Ink;
        Percent.Foreground = v.Muted ? Dim : Ink;
        Percent.Text = v.Muted ? "Muted" : v.Percent.ToString("N0", CultureInfo.InvariantCulture) + "%";
        Speaker.Content = v.Muted ? "\uE74F" : v.Percent == 0 ? "\uE992" : v.Percent < 34 ? "\uE993" : v.Percent < 67 ? "\uE994" : "\uE995";
        string action = v.Muted ? "Unmute" : "Mute";
        Speaker.ToolTip = action;
        AutomationProperties.SetName(Speaker, action);
    }

    private void Refresh()
    {
        if (Level.IsMouseCaptured) return;
        VolumeReading? reading = VolumeService.Read();
        if (reading != null) Show(reading);
        if (_available == (reading != null)) return;
        _available = reading != null;
        AvailableChanged?.Invoke(_available);
    }

    private void MoveTo(System.Windows.Input.MouseEventArgs e)
    {
        double room = Level.ActualWidth - ThumbWidth;
        if (room > 0) Level.Value = Math.Round(Math.Clamp((e.GetPosition(Level).X - ThumbWidth / 2) / room, 0, 1) * 100);
    }
}
