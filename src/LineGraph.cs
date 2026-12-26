using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace SensorWidget;

public sealed record GraphSeries(string Name, Color Color, Func<Reading, double?> Value);

/// <summary>Time-based line graph. Used small (sparkline) and large (axes, hover readout).</summary>
public sealed class LineGraph : FrameworkElement
{
    private static readonly Brush Ink = Frozen(Color.FromRgb(0xEF, 0xEF, 0xEF));
    private static readonly Brush Muted = Frozen(Color.FromRgb(0x9C, 0x9C, 0x9C));
    private static readonly Pen GridPen = FrozenPen(Color.FromArgb(0x22, 255, 255, 255), 1);
    private static readonly Pen CrossPen = FrozenPen(Color.FromArgb(0x88, 255, 255, 255), 1);
    private static readonly Brush TipFill = Frozen(Color.FromArgb(0xF2, 0x2A, 0x2A, 0x2A));
    private static readonly Typeface Face = new("Segoe UI");

    private double? _hoverX;

    public IReadOnlyList<Reading> Data { get; set; } = [];
    public IReadOnlyList<GraphSeries> Series { get; set; } = [];
    public TimeSpan Span { get; set; } = TimeSpan.FromMinutes(5);
    public double IntervalSeconds { get; set; } = 2;
    public double MinRange { get; set; } = 10;
    public bool ShowAxes { get; set; }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (!ShowAxes) return;
        _hoverX = e.GetPosition(this).X;
        InvalidateVisual();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        _hoverX = null;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double left = ShowAxes ? 30 : 0, bottom = ShowAxes ? 16 : 1, top = ShowAxes ? 6 : 2;
        var plot = new Rect(left, top, Math.Max(1, ActualWidth - left - 2), Math.Max(1, ActualHeight - top - bottom));
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize)); // hit area

        DateTime end = Data.Count > 0 ? Data[^1].Time : DateTime.Now;
        DateTime start = end - Span;
        List<Reading> visible = Data.Where(r => r.Time >= start).ToList();

        double low = double.MaxValue, high = double.MinValue;
        foreach (Reading r in visible)
            foreach (GraphSeries s in Series)
                if (s.Value(r) is double v) { low = Math.Min(low, v); high = Math.Max(high, v); }
        if (low > high) { low = 0; high = MinRange; }

        if (ShowAxes)
        {
            double step = high - low > 50 ? 20 : 10;
            low = Math.Floor((low - 2) / step) * step;
            high = Math.Max(low + 2 * step, Math.Ceiling((high + 2) / step) * step);
            for (double v = low; v <= high + 0.01; v += step)
            {
                double y = Y(v);
                dc.DrawLine(GridPen, new Point(plot.Left, y), new Point(plot.Right, y));
                FormattedText label = Text($"{v:0}°", 10, Muted);
                dc.DrawText(label, new Point(plot.Left - label.Width - 6, y - label.Height / 2));
            }

            dc.DrawText(Text($"{Span.TotalMinutes:0} min ago", 10, Muted), new Point(plot.Left, plot.Bottom + 2));
            FormattedText now = Text("now", 10, Muted);
            dc.DrawText(now, new Point(plot.Right - now.Width, plot.Bottom + 2));
        }
        else
        {
            double pad = Math.Max(0, MinRange - (high - low)) / 2;
            low -= pad;
            high += pad;
        }

        double X(DateTime t) => plot.Left + (t - start).TotalSeconds / Span.TotalSeconds * plot.Width;
        double Y(double v) => plot.Bottom - (v - low) / (high - low) * plot.Height;

        // A pause much longer than the interval (sleep, lost sensor) shows as a gap, not a line.
        double maxGap = Math.Max(5, IntervalSeconds * 2.5);

        dc.PushClip(new RectangleGeometry(new Rect(plot.Left, 0, plot.Width + 2, ActualHeight)));
        foreach (GraphSeries s in Series)
        {
            var line = new StreamGeometry();
            var area = new StreamGeometry();
            Point? last = null;
            using (StreamGeometryContext lc = line.Open())
            using (StreamGeometryContext ac = area.Open())
            {
                var run = new List<Point>();
                DateTime previous = default;
                void EndRun()
                {
                    if (run.Count > 1)
                    {
                        lc.BeginFigure(run[0], false, false);
                        lc.PolyLineTo(run.Skip(1).ToList(), true, true);
                        if (!ShowAxes)
                        {
                            ac.BeginFigure(new Point(run[0].X, plot.Bottom), true, true);
                            ac.PolyLineTo(run, false, false);
                            ac.LineTo(new Point(run[^1].X, plot.Bottom), false, false);
                        }
                    }
                    run.Clear();
                }

                foreach (Reading r in visible)
                {
                    if (s.Value(r) is not double v) { EndRun(); last = null; continue; }
                    if (run.Count > 0 && (r.Time - previous).TotalSeconds > maxGap) EndRun();
                    var p = new Point(X(r.Time), Y(v));
                    run.Add(p);
                    previous = r.Time;
                    last = p;
                }
                EndRun();
            }

            if (!ShowAxes)
                dc.DrawGeometry(new LinearGradientBrush(Color.FromArgb(0x50, s.Color.R, s.Color.G, s.Color.B),
                    Color.FromArgb(0, s.Color.R, s.Color.G, s.Color.B), 90), null, area);
            var pen = new Pen(Frozen(s.Color), 2) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            dc.DrawGeometry(null, pen, line);
            if (last is Point dot) dc.DrawEllipse(Frozen(s.Color), null, dot, 2.5, 2.5);
        }
        dc.Pop();

        if (ShowAxes && _hoverX is double hx && hx >= plot.Left && visible.Count > 0)
        {
            Reading near = visible.MinBy(r => Math.Abs(X(r.Time) - hx))!;
            double x = X(near.Time);
            dc.DrawLine(CrossPen, new Point(x, plot.Top), new Point(x, plot.Bottom));

            var rows = Series.Select(s => (s, text: Text($"{s.Name}  {(s.Value(near) is double v ? $"{v:0.0}°C" : "--")}", 11, Ink))).ToList();
            FormattedText time = Text(near.Time.ToString("HH:mm:ss"), 10, Muted);
            double width = Math.Max(time.Width, rows.Max(r => r.text.Width) + 12) + 16;
            double height = 12 + time.Height + rows.Sum(r => r.text.Height + 1);
            double tx = x + 10 + width > plot.Right ? x - 10 - width : x + 10;
            double ty = plot.Top + 2;
            dc.DrawRoundedRectangle(TipFill, GridPen, new Rect(tx, ty, width, height), 6, 6);
            dc.DrawText(time, new Point(tx + 8, ty + 5));
            ty += 6 + time.Height;
            foreach ((GraphSeries s, FormattedText text) in rows)
            {
                dc.DrawEllipse(Frozen(s.Color), null, new Point(tx + 11, ty + text.Height / 2), 3, 3);
                dc.DrawText(text, new Point(tx + 20, ty));
                ty += text.Height + 1;
            }
        }
    }

    private FormattedText Text(string text, double size, Brush brush) =>
        new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Face, size, brush,
            VisualTreeHelper.GetDpi(this).PixelsPerDip);

    private static Brush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static Pen FrozenPen(Color color, double width)
    {
        var pen = new Pen(Frozen(color), width);
        pen.Freeze();
        return pen;
    }
}
