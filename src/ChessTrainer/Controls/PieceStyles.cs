using System.Globalization;
using System.Windows;
using System.Windows.Media;
using ChessTrainer.Core.Chess;

namespace ChessTrainer.Controls;

/// <summary>A look for the pieces. All are drawn in code (fonts that come with Windows or own pixel art), no image files.</summary>
public sealed class PieceStyle(string key, string name, Action<DrawingContext, Piece, Rect> draw)
{
    public string Key { get; } = key;
    public string Name { get; } = name;
    public void Draw(DrawingContext dc, Piece piece, Rect rect) => draw(dc, piece, rect);
    public override string ToString() => Name;
}

public static class PieceStyles
{
    public static IReadOnlyList<PieceStyle> All { get; } =
    [
        new("standard", "Standard", (dc, p, r) => Glyph(dc, p, r,
            Solid(p.Color == PieceColor.White ? "#FAFAFA" : "#262421"),
            p.Color == PieceColor.White ? ("#262421", 1.4) : ("#8A8884", 0.9))),
        new("zeitung", "Zeitung", Newspaper),
        new("holz", "Holz", (dc, p, r) => Glyph(dc, p, r,
            p.Color == PieceColor.White ? Gradient("#FBE7C0", "#D9AE70") : Gradient("#8A5530", "#3E200C"),
            ("#2E1A0A", 1.1))),
        new("metall", "Metall", (dc, p, r) => Glyph(dc, p, r,
            p.Color == PieceColor.White ? Gradient("#FFFFFF", "#A9AEB5", "#E9EBEE") : Gradient("#7A7F86", "#202327", "#4D5157"),
            p.Color == PieceColor.White ? ("#3A3D42", 1.2) : ("#0E0F11", 1.0))),
        new("glas", "Glas", (dc, p, r) => Glyph(dc, p, r,
            p.Color == PieceColor.White ? Gradient("#E6FFFFFF", "#80CFE6FF") : Gradient("#D0394A5C", "#B0080C12"),
            p.Color == PieceColor.White ? ("#C0FFFFFF", 1.4) : ("#A0B8D4F0", 1.2))),
        new("neon", "Neon", Neon),
        new("8bit", "8-Bit", Pixel),
        new("buchstaben", "Buchstaben", Letters),
        new("blind", "Blind (unsichtbar)", (_, _, _) => { }),
        .. SvgPieces.Sets.Select(SvgPieces.Style)
    ];

    public static PieceStyle Get(string? key) => All.FirstOrDefault(s => s.Key == key) ?? All[0];

    #region Glyph styles

    private static readonly Typeface SymbolFace = new(new FontFamily("Segoe UI Symbol"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    private static readonly Dictionary<(PieceType, bool, double), Geometry> Glyphs = [];

    /// <summary>
    /// The chess glyph of a piece type, centred in a square of the given size. The hollow (outline) glyph uses the
    /// solid glyph's placement so both line up when drawn on top of each other.
    /// </summary>
    private static Geometry GlyphGeometry(PieceType type, bool hollow, double size)
    {
        size = Math.Round(size, 1);
        if (Glyphs.TryGetValue((type, hollow, size), out var cached)) return cached;
        int index = type switch
        {
            PieceType.King => 0, PieceType.Queen => 1, PieceType.Rook => 2, PieceType.Bishop => 3, PieceType.Knight => 4, _ => 5
        };
        Geometry Build(char ch) => new FormattedText(ch.ToString(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            SymbolFace, size * 0.82, Brushes.Black, 1.0).BuildGeometry(new Point(0, 0));
        var solid = Build((char)(0x265A + index));
        var bounds = solid.Bounds;
        var geometry = hollow ? Build((char)(0x2654 + index)) : solid;
        var group = new GeometryGroup { FillRule = FillRule.Nonzero };
        group.Children.Add(geometry);
        group.Transform = new TranslateTransform(size / 2 - (bounds.X + bounds.Width / 2), size * 0.52 - (bounds.Y + bounds.Height / 2));
        group.Freeze();
        Glyphs[(type, hollow, size)] = group;
        return group;
    }

    private static void Glyph(DrawingContext dc, Piece piece, Rect rect, Brush fill, (string Color, double Width) outline)
    {
        var pen = new Pen(Solid(outline.Color), outline.Width * Math.Max(0.6, rect.Width / 90)) { LineJoin = PenLineJoin.Round };
        dc.PushTransform(new TranslateTransform(rect.X, rect.Y));
        dc.DrawGeometry(fill, pen, GlyphGeometry(piece.Type, false, rect.Width));
        dc.Pop();
    }

    /// <summary>Like a chess diagram in a newspaper: white pieces are outlines, black pieces solid.</summary>
    private static void Newspaper(DrawingContext dc, Piece piece, Rect rect)
    {
        dc.PushTransform(new TranslateTransform(rect.X, rect.Y));
        if (piece.Color == PieceColor.White)
        {
            dc.DrawGeometry(Brushes.White, null, GlyphGeometry(piece.Type, false, rect.Width));
            dc.DrawGeometry(Brushes.Black, null, GlyphGeometry(piece.Type, true, rect.Width));
        }
        else dc.DrawGeometry(Brushes.Black, new Pen(Brushes.White, Math.Max(0.6, rect.Width / 110)), GlyphGeometry(piece.Type, false, rect.Width));
        dc.Pop();
    }

    /// <summary>Glowing outlines: a wide faint stroke under a thin bright one.</summary>
    private static void Neon(DrawingContext dc, Piece piece, Rect rect)
    {
        var color = (Color)ColorConverter.ConvertFromString(piece.Color == PieceColor.White ? "#5EF0FF" : "#FF5EC8");
        var geometry = GlyphGeometry(piece.Type, false, rect.Width);
        double w = Math.Max(0.8, rect.Width / 60);
        dc.PushTransform(new TranslateTransform(rect.X, rect.Y));
        dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(0x70, 0x10, 0x10, 0x18)), new Pen(new SolidColorBrush(Color.FromArgb(0x50, color.R, color.G, color.B)), w * 4) { LineJoin = PenLineJoin.Round }, geometry);
        dc.DrawGeometry(null, new Pen(new SolidColorBrush(color), w) { LineJoin = PenLineJoin.Round }, geometry);
        dc.Pop();
    }

    #endregion

    #region Letters

    private static readonly Typeface LetterFace = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);

    /// <summary>A disc with the German letter: K, D, T, L, S, B.</summary>
    private static void Letters(DrawingContext dc, Piece piece, Rect rect)
    {
        bool white = piece.Color == PieceColor.White;
        var center = new Point(rect.X + rect.Width / 2, rect.Y + rect.Height / 2);
        double radius = rect.Width * 0.38;
        dc.DrawEllipse(Solid(white ? "#F4F1E8" : "#2B2A28"), new Pen(Solid(white ? "#2B2A28" : "#000000"), Math.Max(1, rect.Width / 40)), center, radius, radius);
        string letter = piece.Type switch
        {
            PieceType.King => "K", PieceType.Queen => "D", PieceType.Rook => "T",
            PieceType.Bishop => "L", PieceType.Knight => "S", _ => "B"
        };
        var text = new FormattedText(letter, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, LetterFace, rect.Width * 0.42,
            Solid(white ? "#2B2A28" : "#F4F1E8"), 1.0);
        dc.DrawText(text, new Point(center.X - text.Width / 2, center.Y - text.Height / 2));
    }

    #endregion

    #region 8-Bit

    // Own pixel art, 12 × 12: '#' outline, 'o' body.
    private static readonly Dictionary<PieceType, string[]> Sprites = new()
    {
        [PieceType.Pawn] =
        [
            "............", "............", "....####....", "...#oooo#...", "...#oooo#...", "....#oo#....",
            "....#oo#....", "...#oooo#...", "..#oooooo#..", "..#oooooo#..", "..########..", "............"
        ],
        [PieceType.Rook] =
        [
            "............", "..##.##.##..", "..#o#oo#o#..", "..#oooooo#..", "...#oooo#...", "...#oooo#...",
            "...#oooo#...", "...#oooo#...", "..#oooooo#..", "..#oooooo#..", "..########..", "............"
        ],
        [PieceType.Knight] =
        [
            "............", ".....#.#....", "....#o#o#...", "...#ooooo#..", "..#oo#oooo#.", ".#ooooooooo#",
            ".###..#oooo#", "......#ooo#.", ".....#oooo#.", "...#oooooo#.", "...########.", "............"
        ],
        [PieceType.Bishop] =
        [
            "............", ".....##.....", "....#oo#....", "...#oo#o#...", "...#o#oo#...", "...#oooo#...",
            "....#oo#....", "....####....", "...#oooo#...", "..#oooooo#..", "..########..", "............"
        ],
        [PieceType.Queen] =
        [
            "............", ".#...##...#.", ".##.#oo#.##.", ".#o#oooo#o#.", ".#oooooooo#.", "..#oooooo#..",
            "...#oooo#...", "...######...", "...#oooo#...", "..#oooooo#..", "..########..", "............"
        ],
        [PieceType.King] =
        [
            ".....##.....", "....####....", ".....##.....", "..###oo###..", ".#oo#oo#oo#.", ".#oooooooo#.",
            "..#oooooo#..", "...######...", "...#oooo#...", "..#oooooo#..", "..########..", "............"
        ]
    };

    private static readonly Dictionary<(PieceType, char), Geometry> PixelShapes = [];

    private static Geometry PixelShape(PieceType type, char part)
    {
        if (PixelShapes.TryGetValue((type, part), out var cached)) return cached;
        var group = new GeometryGroup { FillRule = FillRule.Nonzero };
        var rows = Sprites[type];
        for (int y = 0; y < rows.Length; y++)
            for (int x = 0; x < rows[y].Length; x++)
                if (rows[y][x] == part) group.Children.Add(new RectangleGeometry(new Rect(x, y, 1.02, 1.02)));
        group.Freeze();
        PixelShapes[(type, part)] = group;
        return group;
    }

    private static void Pixel(DrawingContext dc, Piece piece, Rect rect)
    {
        bool white = piece.Color == PieceColor.White;
        double scale = rect.Width * 0.92 / 12;
        dc.PushTransform(new TranslateTransform(rect.X + rect.Width * 0.04, rect.Y + rect.Height * 0.06));
        dc.PushTransform(new ScaleTransform(scale, scale));
        dc.DrawGeometry(Solid(white ? "#F4F1E8" : "#58544E"), null, PixelShape(piece.Type, 'o'));
        dc.DrawGeometry(Solid(white ? "#1A1A1A" : "#050505"), null, PixelShape(piece.Type, '#'));
        dc.Pop();
        dc.Pop();
    }

    #endregion

    private static readonly Dictionary<string, Brush> SolidCache = [];

    private static Brush Solid(string color)
    {
        if (SolidCache.TryGetValue(color, out var brush)) return brush;
        brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        brush.Freeze();
        return SolidCache[color] = brush;
    }

    private static readonly Dictionary<string, Brush> GradientCache = [];

    private static Brush Gradient(params string[] colors)
    {
        string key = string.Join(",", colors);
        if (GradientCache.TryGetValue(key, out var brush)) return brush;
        var stops = new GradientStopCollection();
        for (int i = 0; i < colors.Length; i++)
            stops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(colors[i]), colors.Length == 1 ? 0 : (double)i / (colors.Length - 1)));
        var gradient = new LinearGradientBrush(stops, new Point(0.2, 0), new Point(0.8, 1));
        gradient.Freeze();
        return GradientCache[key] = gradient;
    }
}
