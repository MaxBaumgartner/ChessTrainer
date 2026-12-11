using System.Globalization;
using System.Windows;
using System.Windows.Media;
using ChessTrainer.Core.Training;

namespace ChessTrainer.Controls;

/// <summary>The rating over the puzzles played: a line with a grid every 100 points.</summary>
public sealed class RatingChart : FrameworkElement
{
    private static readonly Typeface Face = new("Segoe UI");

    public IReadOnlyList<RatingPoint> Points { get; set { field = value; InvalidateVisual(); } } = [];
    public Brush Line { get; set; } = Brushes.YellowGreen;

    public RatingChart()
    {
        Height = 170;
    }

    protected override void OnRender(DrawingContext dc)
    {
        double width = ActualWidth, height = ActualHeight;
        var muted = new SolidColorBrush(Color.FromRgb(0xA9, 0xA6, 0xA1));
        var grid = new Pen(new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)), 1);
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(0x3A, 0x37, 0x33)), null, new Rect(0, 0, width, height), 8, 8);
        if (Points.Count < 2)
        {
            var text = new FormattedText("Spiel ein paar Rätsel – dann erscheint hier deine Kurve.", CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight, Face, 13, muted, dpi) { MaxTextWidth = width - 24, TextAlignment = TextAlignment.Center };
            dc.DrawText(text, new Point(12, height / 2 - text.Height / 2));
            return;
        }

        const double left = 44, right = 12, top = 12, bottom = 24;
        int min = Points.Min(p => p.Rating), max = Points.Max(p => p.Rating);
        int low = (min - 20) / 100 * 100, high = (max + 120) / 100 * 100;
        if (high - low < 200) high = low + 200;
        int step = high - low > 800 ? 200 : 100;
        double X(int i) => left + (width - left - right) * i / (Points.Count - 1);
        double Y(int rating) => top + (height - top - bottom) * (1 - (rating - low) / (double)(high - low));

        for (int r = low; r <= high; r += step)
        {
            double y = Y(r);
            dc.DrawLine(grid, new Point(left, y), new Point(width - right, y));
            var label = new FormattedText(r.ToString(), CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Face, 11, muted, dpi);
            dc.DrawText(label, new Point(left - label.Width - 6, y - label.Height / 2));
        }

        var figure = new PathFigure { StartPoint = new Point(X(0), Y(Points[0].Rating)) };
        for (int i = 1; i < Points.Count; i++) figure.Segments.Add(new LineSegment(new Point(X(i), Y(Points[i].Rating)), true));
        var area = figure.Clone();
        area.Segments.Add(new LineSegment(new Point(X(Points.Count - 1), height - bottom), false));
        area.Segments.Add(new LineSegment(new Point(X(0), height - bottom), false));
        area.IsClosed = true;
        var fill = new LinearGradientBrush(Color.FromArgb(0x60, 0x81, 0xB6, 0x4C), Color.FromArgb(0x00, 0x81, 0xB6, 0x4C), 90);
        dc.DrawGeometry(fill, null, new PathGeometry([area]));
        dc.DrawGeometry(null, new Pen(Line, 2) { LineJoin = PenLineJoin.Round }, new PathGeometry([figure]));
        var last = new Point(X(Points.Count - 1), Y(Points[^1].Rating));
        dc.DrawEllipse(Line, null, last, 4, 4);

        var first = Points[0].Utc.ToLocalTime().ToString("dd.MM.", CultureInfo.CurrentCulture);
        var end = Points[^1].Utc.ToLocalTime().ToString("dd.MM.", CultureInfo.CurrentCulture);
        var from = new FormattedText(first, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Face, 11, muted, dpi);
        var to = new FormattedText($"{end} · {Points.Count} Rätsel", CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Face, 11, muted, dpi);
        dc.DrawText(from, new Point(left, height - bottom + 5));
        dc.DrawText(to, new Point(width - right - to.Width, height - bottom + 5));
    }
}
