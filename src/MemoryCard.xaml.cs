using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace SensorWidget;

/// <summary>RAM as one horizontal bar with its numbers, and a button that clears it.</summary>
public partial class MemoryCard : System.Windows.Controls.UserControl
{
    private static readonly Brush Ink = new SolidColorBrush(Color.FromRgb(0xEF, 0xEF, 0xEF));
    private static readonly Brush Amber = new SolidColorBrush(Color.FromRgb(0xFF, 0xC2, 0x3D));
    private static readonly Brush Red = new SolidColorBrush(Color.FromRgb(0xFF, 0x6B, 0x6B));

    private string? _message;
    private DateTime _messageEnd;

    public MemoryCard()
    {
        InitializeComponent();
        ClearButton.Click += async (_, _) => await Clear();
    }

    public void Show(MemoryReading m)
    {
        InUseWidth.Width = new GridLength(m.InUse, GridUnitType.Star);
        CachedWidth.Width = new GridLength(m.Cached, GridUnitType.Star);
        FreeWidth.Width = new GridLength(m.Free, GridUnitType.Star);
        InUseText.Text = Gb(m.InUse);
        CachedText.Text = Gb(m.Cached);
        FreeText.Text = Gb(m.Free);
        Percent.Text = m.Percent.ToString("N0", CultureInfo.InvariantCulture);
        Total.Text = "% of " + Gb(m.Total);
        Commit.Text = $"Committed {Number(m.Committed)} / {Gb(m.CommitLimit)}";

        Brush level = m.Percent >= 95 ? Red : m.Percent >= 85 ? Amber : Ink;
        Percent.Foreground = level;
        if (_message != null && DateTime.UtcNow < _messageEnd)
        {
            Status.Text = _message;
            Status.Foreground = Ink;
        }
        else
        {
            _message = null;
            Status.Text = m.Percent >= 95 ? "▲ Almost full" : m.Percent >= 85 ? "▲ High" : "";
            Status.Foreground = level;
        }
    }

    private async Task Clear()
    {
        ClearButton.IsEnabled = false;
        ClearButton.Content = "Clearing...";
        MemoryReading? after = null;
        try
        {
            (MemoryReading? before, after) = await Task.Run(() =>
            {
                MemoryReading? first = MemoryService.Read();
                MemoryService.Clear();
                return (first, MemoryService.Read());
            });
            double less = (before?.InUse ?? 0) - (after?.InUse ?? 0);
            _message = less > 50 * 1024 * 1024 ? $"{Gb(less)} less in use" : "Cleared";
        }
        catch (Win32Exception ex)
        {
            _message = "Could not clear";
            ClearButton.ToolTip = ex.Message;
        }
        _messageEnd = DateTime.UtcNow.AddSeconds(8);
        ClearButton.Content = "Clear RAM";
        ClearButton.IsEnabled = true;
        after ??= MemoryService.Read();
        if (after != null) Show(after);
    }

    private static string Number(double bytes) => (bytes / (1L << 30)).ToString("N1", CultureInfo.InvariantCulture);
    private static string Gb(double bytes) => Number(bytes) + " GB";
}
