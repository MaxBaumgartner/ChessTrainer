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
    private static readonly Brush LastMoveTint = Frozen(Color.FromArgb(0x70, 0xF6, 0xF6, 0x69));
    private static readonly Brush SelectedTint = Frozen(Color.FromArgb(0x90, 0xF6, 0xF6, 0x69));
    private static readonly Brush HintTint = Frozen(Color.FromArgb(0xA0, 0x5B, 0xB5, 0xF0));
    private static readonly Brush WrongTint = Frozen(Color.FromArgb(0xA0, 0xE0, 0x4C, 0x4C));
    private static readonly Brush GoodTint = Frozen(Color.FromArgb(0xA0, 0x6C, 0xB8, 0x3C));
    private static readonly Brush CheckTint = Frozen(Color.FromArgb(0xB0, 0xE0, 0x3C, 0x3C));
    private static readonly Brush TargetDot = Frozen(Color.FromArgb(0x30, 0, 0, 0));
    private static readonly Typeface CoordFace = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    private Position _position = Position.Start;
    private int _selected = -1;
    private int _dragFrom = -1;
    private Point _dragPoint;
    private bool _dragging;
    // A second click on the selected piece (without dragging) puts it down again.
    private bool _deselectOnUp;
    // Right mouse: arrows (drag) and marked squares (click), cleared by a left click or a new position.
    private readonly List<(int From, int To)> _userArrows = [];
    private readonly HashSet<int> _marks = [];
    private int _rightFrom = -1;
    private Point _rightPoint;
    private static readonly Brush UserArrowBrush = Freeze(new SolidColorBrush(Color.FromArgb(0xB4, 0xFF, 0xD2, 0x1F)));
    private static readonly Brush MarkTint = Freeze(new SolidColorBrush(Color.FromArgb(0xA0, 0xE0, 0x3C, 0x31)));

    private static Brush Freeze(Brush brush)
    {
        brush.Freeze();
        return brush;
    }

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

    /// <summary>A square was clicked while <see cref="PickSquares"/> is on (coordinate and blind training).</summary>
    public event Action<int>? SquareClicked;

    public Position Position => _position;

    /// <summary>Clicks pick squares instead of moving pieces.</summary>
    public bool PickSquares { get; set; }
    /// <summary>Draws no pieces (blind training).</summary>
    public bool HidePieces { get; set { field = value; InvalidateVisual(); } }
    /// <summary>A square marked as right (green).</summary>
    public int? GoodSquare { get; set { field = value; InvalidateVisual(); } }

    public PieceStyle Pieces { get; set { field = value; InvalidateVisual(); } } = PieceStyles.All[0];
    public BoardTheme Theme { get; set { field = value; InvalidateVisual(); } } = BoardThemes.All[0];
    public bool ShowCoordinates { get; set { field = value; InvalidateVisual(); } } = true;
    /// <summary>Dots on the squares the selected piece can go to.</summary>
    public bool ShowLegalMoves { get; set { field = value; InvalidateVisual(); } } = true;

    /// <summary>Black at the bottom.</summary>
    public bool Flipped { get; set { field = value; InvalidateVisual(); } }

    /// <summary>The colour the player may move, or null for no input.</summary>
    public PieceColor? Interactive { get; set { field = value; _selected = -1; InvalidateVisual(); } }

    public Move? LastMove { get; set { field = value; InvalidateVisual(); } }
    public int? HintSquare { get; set { field = value; InvalidateVisual(); } }
    public int? WrongSquare { get; set { field = value; InvalidateVisual(); } }
    /// <summary>An arrow (hint or solution), drawn from square to square.</summary>
    public Move? Arrow { get; set { field = value; InvalidateVisual(); } }

    /// <summary>A round sign on the corner of a square, for a judged move.</summary>
    public (int Square, string Symbol, Color Color)? Badge { get; set { field = value; InvalidateVisual(); } }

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
        _userArrows.Clear();
        _marks.Clear();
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
        var legalTargets = _selected >= 0 && ShowLegalMoves ? _position.LegalMoves().Where(m => m.From == _selected).Select(m => m.To).ToHashSet() : [];
        int checkedKing = _position.IsCheck ? _position.KingSquare(_position.SideToMove) : -1;

        Theme.Draw(dc, s);
        for (int sq = 0; sq < 64; sq++)
        {
            var rect = SquareRect(sq);
            if (LastMove is { } last && (sq == last.From || sq == last.To)) dc.DrawRectangle(LastMoveTint, null, rect);
            if (sq == _selected) dc.DrawRectangle(SelectedTint, null, rect);
            if (sq == HintSquare) dc.DrawRectangle(HintTint, null, rect);
            if (sq == WrongSquare) dc.DrawRectangle(WrongTint, null, rect);
            if (sq == GoodSquare) dc.DrawRectangle(GoodTint, null, rect);
            if (_marks.Contains(sq)) dc.DrawRectangle(MarkTint, null, rect);
            if (sq == checkedKing)
                dc.DrawEllipse(new RadialGradientBrush(Color.FromArgb(0xE0, 0xFF, 0x30, 0x30), Colors.Transparent),
                    null, new Point(rect.X + s / 2, rect.Y + s / 2), s * 0.55, s * 0.55);
        }
        if (ShowCoordinates) DrawCoordinates(dc, s);

        for (int sq = 0; sq < 64; sq++)
        {
            var piece = _position[sq];
            if (piece.IsNone || HidePieces) continue;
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
        if (Badge is { } badge) DrawBadge(dc, badge.Square, badge.Symbol, badge.Color, s);
        foreach (var (from, to) in _userArrows) DrawArrow(dc, new Move(from, to), s, UserArrowBrush);
        if (_rightFrom >= 0 && SquareAt(_rightPoint) is int over && over >= 0 && over != _rightFrom)
            DrawArrow(dc, new Move(_rightFrom, over), s, UserArrowBrush);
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
                FlowDirection.LeftToRight, CoordFace, size, Square.IsDark(fileSquare) ? Theme.CoordOnDark : Theme.CoordOnLight, dpi);
            dc.DrawText(fileText, new Point(fileRect.Right - fileText.Width - s * 0.05, fileRect.Bottom - fileText.Height - s * 0.01));

            int rankSquare = Square.Of(Flipped ? 7 : 0, Flipped ? i : 7 - i);
            var rankRect = SquareRect(rankSquare);
            var rankText = new FormattedText(((char)('1' + Square.Rank(rankSquare))).ToString(), CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, CoordFace, size, Square.IsDark(rankSquare) ? Theme.CoordOnDark : Theme.CoordOnLight, dpi);
            dc.DrawText(rankText, new Point(rankRect.X + s * 0.05, rankRect.Y + s * 0.02));
        }
    }

    private void DrawBadge(DrawingContext dc, int square, string symbol, Color color, double s)
    {
        var rect = SquareRect(square);
        double r = s * 0.2, board = s * 8;
        // Stays inside the board at its edges.
        var center = new Point(Math.Min(rect.Right - r * 0.35, board - r - 1), Math.Max(rect.Top + r * 0.35, r + 1));
        dc.DrawEllipse(new SolidColorBrush(color), new Pen(Brushes.White, Math.Max(1, s * 0.02)), center, r, r);
        var text = new FormattedText(symbol, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, BadgeFace, r * 1.15,
            Brushes.White, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        dc.DrawText(text, new Point(center.X - text.Width / 2, center.Y - text.Height / 2));
    }

    private static readonly Typeface BadgeFace = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);

    private void DrawPiece(DrawingContext dc, Piece piece, Rect rect) => Pieces.Draw(dc, piece, rect);

    private void DrawArrow(DrawingContext dc, Move move, double s, Brush? brush = null)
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
        dc.DrawGeometry(brush ?? new SolidColorBrush(Color.FromArgb(0xC0, 0xF0, 0x9A, 0x22)), null, new PathGeometry([figure]));
    }

    #endregion

    #region Input

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        Focus();
        if (_userArrows.Count > 0 || _marks.Count > 0)
        {
            _userArrows.Clear();
            _marks.Clear();
            InvalidateVisual();
        }
        if (PickSquares)
        {
            int picked = SquareAt(e.GetPosition(this));
            if (picked >= 0) SquareClicked?.Invoke(picked);
            return;
        }
        if (Interactive is not { } side || _anim != null) return;
        int sq = SquareAt(e.GetPosition(this));
        if (sq < 0) return;
        var piece = _position[sq];
        if (_selected >= 0 && sq != _selected && TryOffer(_selected, sq)) return;
        if (!piece.IsNone && piece.Color == side && _position.SideToMove == side)
        {
            _deselectOnUp = sq == _selected;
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
        else if (from >= 0 && _deselectOnUp) _selected = -1;
        _deselectOnUp = false;
        InvalidateVisual();
    }

    protected override void OnMouseRightButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseRightButtonDown(e);
        if (PickSquares || HidePieces) return;
        _rightPoint = e.GetPosition(this);
        _rightFrom = SquareAt(_rightPoint);
        if (_rightFrom >= 0) CaptureMouse();
        e.Handled = true;
    }

    protected override void OnPreviewMouseMove(MouseEventArgs e)
    {
        base.OnPreviewMouseMove(e);
        if (_rightFrom < 0 || e.RightButton != MouseButtonState.Pressed) return;
        int before = SquareAt(_rightPoint);
        _rightPoint = e.GetPosition(this);
        if (SquareAt(_rightPoint) != before) InvalidateVisual();
    }

    protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseRightButtonUp(e);
        int from = _rightFrom;
        _rightFrom = -1;
        if (from < 0) return;
        ReleaseMouseCapture();
        int to = SquareAt(e.GetPosition(this));
        if (to >= 0) ToggleAnnotation(from, to);
        e.Handled = true;
    }

    /// <summary>Same square: marks it red (or unmarks it); two squares: a yellow arrow (or removes it).</summary>
    public void ToggleAnnotation(int from, int to)
    {
        if (to == from)
        {
            if (!_marks.Remove(to)) _marks.Add(to);
        }
        else if (!_userArrows.Remove((from, to))) _userArrows.Add((from, to));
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
