using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace ChessTrainer.Controls;

/// <summary>The bar beside the board: how good White's chances are.</summary>
public sealed class EvalBar : FrameworkElement
{
    private static readonly Typeface Face = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    private static readonly Brush White = new SolidColorBrush(Color.FromRgb(0xF2, 0xF0, 0xEC));
    private static readonly Brush Black = new SolidColorBrush(Color.FromRgb(0x45, 0x42, 0x3E));

    /// <summary>White's winning chance, 0–100.</summary>
    public double WhiteWin { get; set { field = value; InvalidateVisual(); } } = 50;
    public string Text { get; set { field = value; InvalidateVisual(); } } = "";
    /// <summary>Black at the bottom.</summary>
    public bool Flipped { get; set { field = value; InvalidateVisual(); } }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight, white = h * Math.Clamp(WhiteWin, 2, 98) / 100;
        dc.PushClip(new RectangleGeometry(new Rect(0, 0, w, h), 4, 4));
        dc.DrawRectangle(Black, null, new Rect(0, 0, w, h));
        dc.DrawRectangle(White, null, new Rect(0, Flipped ? 0 : h - white, w, white));
        bool whiteAhead = WhiteWin >= 50;
        var text = new FormattedText(Text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Face, 10.5,
            whiteAhead ? Black : White, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        // The number stands at the end of the side that is ahead.
        bool bottom = whiteAhead != Flipped;
        dc.DrawText(text, new Point((w - text.Width) / 2, bottom ? h - text.Height - 4 : 4));
        dc.Pop();
    }
}

/// <summary>The course of a game as White's winning chance; a click jumps to that move.</summary>
public sealed class EvalGraph : FrameworkElement
{
    public IReadOnlyList<double> WhiteWins { get; set { field = value; InvalidateVisual(); } } = [];
    /// <summary>Coloured dots on moves (position index, colour).</summary>
    public IReadOnlyList<(int Index, Brush Brush)> Dots { get; set { field = value; InvalidateVisual(); } } = [];
    public int Current { get; set { field = value; InvalidateVisual(); } }

    public event Action<int>? Picked;

    public EvalGraph()
    {
        Height = 84;
        Cursor = Cursors.Hand;
    }

    private double X(int i) => WhiteWins.Count < 2 ? 0 : ActualWidth * i / (WhiteWins.Count - 1);
    private double Y(double win) => ActualHeight * (1 - win / 100);

    protected override void OnRender(DrawingContext dc)
    {
        dc.PushClip(new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight), 6, 6));
        dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x45, 0x42, 0x3E)), null, new Rect(0, 0, ActualWidth, ActualHeight));
        if (WhiteWins.Count >= 2)
        {
            var area = new PathFigure { StartPoint = new Point(0, ActualHeight), IsClosed = true };
            for (int i = 0; i < WhiteWins.Count; i++) area.Segments.Add(new LineSegment(new Point(X(i), Y(WhiteWins[i])), false));
            area.Segments.Add(new LineSegment(new Point(ActualWidth, ActualHeight), false));
            dc.DrawGeometry(new SolidColorBrush(Color.FromRgb(0xE4, 0xE1, 0xDB)), null, new PathGeometry([area]));
            dc.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(0x90, 0x80, 0x80, 0x80)), 1), new Point(0, ActualHeight / 2), new Point(ActualWidth, ActualHeight / 2));
            foreach (var (index, brush) in Dots) dc.DrawEllipse(brush, null, new Point(X(index), Math.Clamp(Y(WhiteWins[index]), 5, ActualHeight - 5)), 4, 4);
            dc.DrawLine(new Pen(new SolidColorBrush(Color.FromRgb(0x81, 0xB6, 0x4C)), 2), new Point(X(Current), 0), new Point(X(Current), ActualHeight));
        }
        dc.Pop();
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (WhiteWins.Count < 2 || ActualWidth <= 0) return;
        Picked?.Invoke(Math.Clamp((int)Math.Round(e.GetPosition(this).X / ActualWidth * (WhiteWins.Count - 1)), 0, WhiteWins.Count - 1));
    }
}
