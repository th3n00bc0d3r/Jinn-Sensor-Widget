using System.Windows.Media;

namespace SensorWidget;

public enum Level { Normal, Warning, Critical }

public partial class Tile : System.Windows.Controls.UserControl
{
    private static readonly Brush Ink = new SolidColorBrush(Color.FromRgb(0xEF, 0xEF, 0xEF));
    private static readonly Brush Amber = new SolidColorBrush(Color.FromRgb(0xFF, 0xC2, 0x3D));
    private static readonly Brush Red = new SolidColorBrush(Color.FromRgb(0xFF, 0x6B, 0x6B));

    public Tile() => InitializeComponent();

    public void Setup(string title, string unit, GraphSeries series, double minRange)
    {
        Title.Text = title;
        Dot.Fill = new SolidColorBrush(series.Color);
        Measure(unit, series, minRange);
    }

    /// <summary>Changes what the big number and the graph stand for.</summary>
    public void Measure(string unit, GraphSeries series, double minRange)
    {
        Unit.Text = unit;
        Graph.Series = [series];
        Graph.MinRange = minRange;
    }

    public void Rename(string title) => Title.Text = title;

    public void Show(string value, string detail, Level level, string status)
    {
        Value.Text = value;
        Detail.Text = detail;
        SetStatus(level, status);
    }

    public void SetStatus(Level level, string status)
    {
        Brush brush = level switch { Level.Critical => Red, Level.Warning => Amber, _ => Ink };
        Value.Foreground = brush;
        Status.Foreground = brush;
        Status.Text = level == Level.Normal ? "" : "▲ " + status;
    }
}
