using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ChessTrainer.Core.Chess;

namespace ChessTrainer.Controls;

/// <summary>
/// The chess board: draws squares, pieces, the last move, hints and arrows, and lets the player move by clicking
/// or dragging. Moves are only offered, never played here: <see cref="MoveRequested"/> decides.
/// </summary>
public sealed class BoardView : FrameworkElement
{
    private static readonly Brush Light = Frozen(Color.FromRgb(0xEB, 0xEC, 0xD0));
    private static readonly Brush Dark = Frozen(Color.FromRgb(0x73, 0x95, 0x52));
    private static readonly Brush LastMoveTint = Frozen(Color.FromArgb(0x70, 0xF6, 0xF6, 0x69));
    private static readonly Brush SelectedTint = Frozen(Color.FromArgb(0x90, 0xF6, 0xF6, 0x69));
    private static readonly Brush HintTint = Frozen(Color.FromArgb(0xA0, 0x5B, 0xB5, 0xF0));
    private static readonly Brush WrongTint = Frozen(Color.FromArgb(0xA0, 0xE0, 0x4C, 0x4C));
    private static readonly Brush CheckTint = Frozen(Color.FromArgb(0xB0, 0xE0, 0x3C, 0x3C));
    private static readonly Brush TargetDot = Frozen(Color.FromArgb(0x30, 0, 0, 0));
    private static readonly Brush WhiteFill = Frozen(Color.FromRgb(0xFA, 0xFA, 0xFA));
    private static readonly Brush BlackFill = Frozen(Color.FromRgb(0x26, 0x24, 0x21));
    private static readonly Pen WhiteOutline = FrozenPen(Color.FromRgb(0x26, 0x24, 0x21), 1.4);
    private static readonly Pen BlackOutline = FrozenPen(Color.FromRgb(0x8A, 0x88, 0x84), 0.9);
    private static readonly Typeface PieceFace = new(new FontFamily("Segoe UI Symbol"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    private static readonly Typeface CoordFace = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    private Position _position = Position.Start;
    private int _selected = -1;
    private int _dragFrom = -1;
    private Point _dragPoint;
    private bool _dragging;
    private readonly Dictionary<(PieceType, double), Geometry> _glyphs = [];

    // A move slides for a moment: the piece is drawn between its squares, the rest already where it ends.
    private Move? _anim;
    private Piece _animPiece;
    private DateTime _animStart;
    private static readonly TimeSpan AnimLength = TimeSpan.FromMilliseconds(170);

    public BoardView()
    {
        Focusable = true;
        ClipToBounds = true;
    }

    /// <summary>The player chose a move (with the promotion piece already picked).</summary>
    public event Action<Move>? MoveRequested;

    public Position Position => _position;

    /// <summary>Black at the bottom.</summary>
    public bool Flipped { get; set { field = value; InvalidateVisual(); } }

    /// <summary>The colour the player may move, or null for no input.</summary>
    public PieceColor? Interactive { get; set { field = value; _selected = -1; InvalidateVisual(); } }

    public Move? LastMove { get; set { field = value; InvalidateVisual(); } }
    public int? HintSquare { get; set { field = value; InvalidateVisual(); } }
    public int? WrongSquare { get; set { field = value; InvalidateVisual(); } }
    /// <summary>An arrow (hint or solution), drawn from square to square.</summary>
    public Move? Arrow { get; set { field = value; InvalidateVisual(); } }

    /// <summary>Shows a position; with a move, the moving piece slides there.</summary>
    public void Show(Position position, Move? animate = null)
    {
        _anim = null;
        if (animate is { } move && !_position[move.From].IsNone)
        {
            _anim = move;
            _animPiece = position[move.To];
            _animStart = DateTime.UtcNow;
            CompositionTarget.Rendering -= OnFrame;
            CompositionTarget.Rendering += OnFrame;
        }
        _position = position;
        _selected = -1;
        _dragging = false;
        _dragFrom = -1;
        InvalidateVisual();
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        if (_anim == null || DateTime.UtcNow - _animStart >= AnimLength)
        {
            _anim = null;
            CompositionTarget.Rendering -= OnFrame;
        }
        InvalidateVisual();
    }

    #region Geometry

    private double SquareSize => Math.Min(ActualWidth, ActualHeight) / 8;

    private Rect SquareRect(int square)
    {
        double s = SquareSize;
        int file = Square.File(square), rank = Square.Rank(square);
        int col = Flipped ? 7 - file : file, row = Flipped ? rank : 7 - rank;
        return new Rect(col * s, row * s, s, s);
    }

    private int SquareAt(Point p)
    {
        double s = SquareSize;
        if (s <= 0 || p.X < 0 || p.Y < 0 || p.X >= s * 8 || p.Y >= s * 8) return -1;
        int col = (int)(p.X / s), row = (int)(p.Y / s);
        int file = Flipped ? 7 - col : col, rank = Flipped ? row : 7 - row;
        return Square.Of(file, rank);
    }

    protected override Size MeasureOverride(Size available)
    {
        double side = Math.Min(double.IsInfinity(available.Width) ? 480 : available.Width,
                               double.IsInfinity(available.Height) ? 480 : available.Height);
        return new Size(side, side);
    }

    #endregion

    #region Drawing

    protected override void OnRender(DrawingContext dc)
    {
        double s = SquareSize;
        if (s <= 0) return;
        var legalTargets = _selected >= 0 ? _position.LegalMoves().Where(m => m.From == _selected).Select(m => m.To).ToHashSet() : [];
        int checkedKing = _position.IsCheck ? _position.KingSquare(_position.SideToMove) : -1;

        for (int sq = 0; sq < 64; sq++)
        {
            var rect = SquareRect(sq);
            dc.DrawRectangle(Square.IsDark(sq) ? Dark : Light, null, rect);
            if (LastMove is { } last && (sq == last.From || sq == last.To)) dc.DrawRectangle(LastMoveTint, null, rect);
            if (sq == _selected) dc.DrawRectangle(SelectedTint, null, rect);
            if (sq == HintSquare) dc.DrawRectangle(HintTint, null, rect);
            if (sq == WrongSquare) dc.DrawRectangle(WrongTint, null, rect);
            if (sq == checkedKing)
                dc.DrawEllipse(new RadialGradientBrush(Color.FromArgb(0xE0, 0xFF, 0x30, 0x30), Colors.Transparent),
                    null, new Point(rect.X + s / 2, rect.Y + s / 2), s * 0.55, s * 0.55);
        }
        DrawCoordinates(dc, s);

        for (int sq = 0; sq < 64; sq++)
        {
            var piece = _position[sq];
            if (piece.IsNone) continue;
            if (_dragging && sq == _dragFrom) continue;
            if (_anim is { } a && sq == a.To) continue;
            DrawPiece(dc, piece, SquareRect(sq));
        }

        foreach (int target in legalTargets)
        {
            var rect = SquareRect(target);
            var center = new Point(rect.X + s / 2, rect.Y + s / 2);
            if (_position[target].IsNone) dc.DrawEllipse(TargetDot, null, center, s * 0.16, s * 0.16);
            else dc.DrawEllipse(null, new Pen(TargetDot, s * 0.08), center, s * 0.44, s * 0.44);
        }

        if (_anim is { } anim)
        {
            double t = Math.Clamp((DateTime.UtcNow - _animStart).TotalMilliseconds / AnimLength.TotalMilliseconds, 0, 1);
            t = 1 - Math.Pow(1 - t, 3);
            var from = SquareRect(anim.From);
            var to = SquareRect(anim.To);
            DrawPiece(dc, _animPiece, new Rect(from.X + (to.X - from.X) * t, from.Y + (to.Y - from.Y) * t, s, s));
        }
        if (Arrow is { } arrow) DrawArrow(dc, arrow, s);
        if (_dragging && _dragFrom >= 0)
            DrawPiece(dc, _position[_dragFrom], new Rect(_dragPoint.X - s / 2, _dragPoint.Y - s / 2, s, s));
    }

    private void DrawCoordinates(DrawingContext dc, double s)
    {
        double size = Math.Max(9, s * 0.16);
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        for (int i = 0; i < 8; i++)
        {
            int fileSquare = Square.Of(Flipped ? 7 - i : i, Flipped ? 7 : 0);
            var fileRect = SquareRect(fileSquare);
            var fileText = new FormattedText(((char)('a' + Square.File(fileSquare))).ToString(), CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, CoordFace, size, Square.IsDark(fileSquare) ? Light : Dark, dpi);
            dc.DrawText(fileText, new Point(fileRect.Right - fileText.Width - s * 0.05, fileRect.Bottom - fileText.Height - s * 0.01));

            int rankSquare = Square.Of(Flipped ? 7 : 0, Flipped ? i : 7 - i);
            var rankRect = SquareRect(rankSquare);
            var rankText = new FormattedText(((char)('1' + Square.Rank(rankSquare))).ToString(), CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, CoordFace, size, Square.IsDark(rankSquare) ? Light : Dark, dpi);
            dc.DrawText(rankText, new Point(rankRect.X + s * 0.05, rankRect.Y + s * 0.02));
        }
    }

    private void DrawPiece(DrawingContext dc, Piece piece, Rect rect)
    {
        var glyph = Glyph(piece.Type, rect.Width);
        dc.PushTransform(new TranslateTransform(rect.X, rect.Y));
        bool white = piece.Color == PieceColor.White;
        dc.DrawGeometry(white ? WhiteFill : BlackFill, white ? WhiteOutline : BlackOutline, glyph);
        dc.Pop();
    }

    /// <summary>The filled chess glyph for a piece type, centred in a square of the given size.</summary>
    private Geometry Glyph(PieceType type, double size)
    {
        size = Math.Round(size, 1);
        if (_glyphs.TryGetValue((type, size), out var cached)) return cached;
        string ch = type switch
        {
            PieceType.King => "♚", PieceType.Queen => "♛", PieceType.Rook => "♜",
            PieceType.Bishop => "♝", PieceType.Knight => "♞", _ => "♟"
        };
        var text = new FormattedText(ch, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, PieceFace, size * 0.82,
            Brushes.Black, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        var geometry = text.BuildGeometry(new Point(0, 0));
        var bounds = geometry.Bounds;
        var group = new GeometryGroup { FillRule = FillRule.Nonzero };
        group.Children.Add(geometry);
        group.Transform = new TranslateTransform(size / 2 - (bounds.X + bounds.Width / 2), size * 0.52 - (bounds.Y + bounds.Height / 2));
        group.Freeze();
        _glyphs[(type, size)] = group;
        return group;
    }

    private void DrawArrow(DrawingContext dc, Move move, double s)
    {
        var from = SquareRect(move.From);
        var to = SquareRect(move.To);
        var a = new Point(from.X + s / 2, from.Y + s / 2);
        var b = new Point(to.X + s / 2, to.Y + s / 2);
        var dir = b - a;
        if (dir.Length < 1) return;
        dir.Normalize();
        var normal = new Vector(-dir.Y, dir.X);
        double width = s * 0.18, head = s * 0.42;
        var tip = b - dir * s * 0.18;
        var baseOfHead = tip - dir * head;
        var start = a + dir * s * 0.25;
        var figure = new PathFigure { StartPoint = start + normal * width / 2, IsClosed = true };
        figure.Segments.Add(new LineSegment(baseOfHead + normal * width / 2, true));
        figure.Segments.Add(new LineSegment(baseOfHead + normal * head * 0.55, true));
        figure.Segments.Add(new LineSegment(tip, true));
        figure.Segments.Add(new LineSegment(baseOfHead - normal * head * 0.55, true));
        figure.Segments.Add(new LineSegment(baseOfHead - normal * width / 2, true));
        figure.Segments.Add(new LineSegment(start - normal * width / 2, true));
        dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(0xC0, 0xF0, 0x9A, 0x22)), null, new PathGeometry([figure]));
    }

    #endregion

    #region Input

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        Focus();
        if (Interactive is not { } side || _anim != null) return;
        int sq = SquareAt(e.GetPosition(this));
        if (sq < 0) return;
        var piece = _position[sq];
        if (_selected >= 0 && sq != _selected && TryOffer(_selected, sq)) return;
        if (!piece.IsNone && piece.Color == side && _position.SideToMove == side)
        {
            _selected = sq;
            _dragFrom = sq;
            _dragPoint = e.GetPosition(this);
            CaptureMouse();
        }
        else _selected = -1;
        InvalidateVisual();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragFrom < 0 || e.LeftButton != MouseButtonState.Pressed) return;
        var p = e.GetPosition(this);
        if (!_dragging && (p - _dragPoint).Length < 4) return;
        _dragging = true;
        _dragPoint = p;
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        ReleaseMouseCapture();
        int from = _dragFrom;
        bool dragged = _dragging;
        _dragFrom = -1;
        _dragging = false;
        if (from >= 0 && dragged)
        {
            int to = SquareAt(e.GetPosition(this));
            if (to >= 0 && to != from && TryOffer(from, to)) return;
        }
        InvalidateVisual();
    }

    /// <summary>Offers a move from one square to another when it is legal; asks for the piece on promotion.</summary>
    private bool TryOffer(int from, int to)
    {
        var candidates = _position.LegalMoves().Where(m => m.From == from && m.To == to).ToList();
        if (candidates.Count == 0) return false;
        _selected = -1;
        if (candidates.Count == 1)
        {
            MoveRequested?.Invoke(candidates[0]);
            return true;
        }
        var menu = new ContextMenu { PlacementTarget = this, Placement = System.Windows.Controls.Primitives.PlacementMode.Relative };
        var rect = SquareRect(to);
        menu.HorizontalOffset = rect.X;
        menu.VerticalOffset = rect.Y;
        foreach (var (type, name) in new[] { (PieceType.Queen, "Dame"), (PieceType.Rook, "Turm"), (PieceType.Bishop, "Läufer"), (PieceType.Knight, "Springer") })
        {
            var item = new MenuItem { Header = name };
            item.Click += (_, _) => MoveRequested?.Invoke(new Move(from, to, type));
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
        InvalidateVisual();
        return true;
    }

    #endregion

    private static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static Pen FrozenPen(Color color, double width)
    {
        var pen = new Pen(Frozen(color), width) { LineJoin = PenLineJoin.Round };
        pen.Freeze();
        return pen;
    }
}
