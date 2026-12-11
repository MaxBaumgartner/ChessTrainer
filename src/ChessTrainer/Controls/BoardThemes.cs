using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ChessTrainer.Controls;

public enum BoardSurface { Flat, Wood, Marble, Metal, Hatch, Pixel }

/// <summary>
/// Board colours, optionally with a surface made at start-up (wood grain, marble, brushed metal, hatching, pixels).
/// The surfaces are computed from noise, so there are no image files.
/// </summary>
public sealed class BoardTheme(string key, string name, string light, string dark, BoardSurface surface = BoardSurface.Flat, string? coordOnDark = null)
{
    private const int TextureSize = 768;
    private BitmapSource? _lightTexture, _darkTexture;

    public string Key { get; } = key;
    public string Name { get; } = name;
    public Color Light { get; } = (Color)ColorConverter.ConvertFromString(light);
    public Color Dark { get; } = (Color)ColorConverter.ConvertFromString(dark);
    public BoardSurface Surface { get; } = surface;
    public Brush LightBrush => Frozen(Light);
    public Brush DarkBrush => Frozen(Dark);
    /// <summary>Coordinates on a light square use the dark colour and the other way round.</summary>
    public Brush CoordOnLight => Frozen(Surface == BoardSurface.Hatch ? Colors.Black : Dark);
    public Brush CoordOnDark => Frozen(coordOnDark != null ? (Color)ColorConverter.ConvertFromString(coordOnDark) : Light);
    public override string ToString() => Name;

    /// <summary>Draws the 64 squares; square size <paramref name="s"/>, top-left square is light.</summary>
    public void Draw(DrawingContext dc, double s)
    {
        var board = new Rect(0, 0, s * 8, s * 8);
        switch (Surface)
        {
            case BoardSurface.Wood or BoardSurface.Marble or BoardSurface.Metal:
                _lightTexture ??= Texture(Light, 1);
                _darkTexture ??= Texture(Dark, 2);
                dc.DrawImage(_lightTexture, board);
                dc.PushClip(DarkSquares(s));
                dc.DrawImage(_darkTexture, board);
                dc.Pop();
                break;

            case BoardSurface.Hatch:
                dc.DrawRectangle(LightBrush, null, board);
                var pen = new Pen(DarkBrush, Math.Max(0.8, s / 40));
                dc.PushClip(DarkSquares(s));
                for (double d = -s * 8; d < s * 8; d += s / 7)
                    dc.DrawLine(pen, new Point(d, s * 8), new Point(d + s * 8, 0));
                dc.Pop();
                break;

            default:
                dc.DrawRectangle(LightBrush, null, board);
                dc.DrawGeometry(DarkBrush, null, DarkSquares(s));
                if (Surface == BoardSurface.Pixel) Bevels(dc, s);
                break;
        }
    }

    private static Geometry DarkSquares(double s)
    {
        var group = new GeometryGroup();
        for (int row = 0; row < 8; row++)
            for (int col = 0; col < 8; col++)
                if ((row + col) % 2 == 1) group.Children.Add(new RectangleGeometry(new Rect(col * s, row * s, s, s)));
        group.Freeze();
        return group;
    }

    /// <summary>8-bit look: each square gets a light edge top-left and a dark edge bottom-right.</summary>
    private static void Bevels(DrawingContext dc, double s)
    {
        double e = Math.Max(2, Math.Round(s / 14));
        var lightEdge = Frozen(Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF));
        var darkEdge = Frozen(Color.FromArgb(0x40, 0, 0, 0));
        for (int row = 0; row < 8; row++)
            for (int col = 0; col < 8; col++)
            {
                double x = col * s, y = row * s;
                dc.DrawRectangle(lightEdge, null, new Rect(x, y, s, e));
                dc.DrawRectangle(lightEdge, null, new Rect(x, y + e, e, s - e));
                dc.DrawRectangle(darkEdge, null, new Rect(x + e, y + s - e, s - e, e));
                dc.DrawRectangle(darkEdge, null, new Rect(x + s - e, y + e, e, s - 2 * e));
            }
    }

    #region Textures

    private BitmapSource Texture(Color baseColor, int seed)
    {
        const int n = TextureSize;
        var pixels = new byte[n * n * 4];
        double square = n / 8.0;
        for (int y = 0; y < n; y++)
        {
            for (int x = 0; x < n; x++)
            {
                int col = (int)(x / square), row = (int)(y / square);
                double u = x - col * square, v = y - row * square;
                double shade = Surface switch
                {
                    BoardSurface.Wood => Wood(u, v, col, row, seed),
                    BoardSurface.Marble => Marble(x, y, seed),
                    _ => Metal(x, y, seed)
                };
                int i = (y * n + x) * 4;
                pixels[i] = Channel(baseColor.B, shade);
                pixels[i + 1] = Channel(baseColor.G, shade);
                pixels[i + 2] = Channel(baseColor.R, shade);
                pixels[i + 3] = 255;
            }
        }
        var bitmap = BitmapSource.Create(n, n, 96, 96, PixelFormats.Bgra32, null, pixels, n * 4);
        bitmap.Freeze();
        return bitmap;
    }

    private static byte Channel(byte value, double shade) => (byte)Math.Clamp(value * shade, 0, 255);

    /// <summary>Grain lines along each square, every square cut from a different part of the wood.</summary>
    private static double Wood(double u, double v, int col, int row, int seed)
    {
        int squareSeed = seed * 97 + col * 13 + row * 7;
        double offset = Hash(col, row, seed) * 400;
        bool across = (col + row + seed) % 2 == 0;
        double along = across ? u : v, cross = across ? v : u;
        double rings = Math.Sin((cross + offset) * 0.11 + 3.2 * Fbm(along * 0.012, (cross + offset) * 0.03, squareSeed));
        double fibres = Fbm(along * 0.02, (cross + offset) * 0.6, squareSeed + 5);
        return 0.86 + 0.1 * rings * rings * Math.Sign(rings) + 0.16 * (fibres - 0.5) + 0.05 * (Hash(col, row, seed + 3) - 0.5);
    }

    /// <summary>Soft clouds with thin dark veins.</summary>
    private static double Marble(double x, double y, int seed)
    {
        double turbulence = Fbm(x * 0.005, y * 0.005, seed);
        double vein = Math.Abs(Math.Sin((x * 0.008 + y * 0.012) * 2.2 + 7 * turbulence));
        return 0.84 + 0.12 * Math.Pow(vein, 0.35) + 0.06 * (Fbm(x * 0.03, y * 0.03, seed + 9) - 0.5);
    }

    /// <summary>Fine horizontal streaks.</summary>
    private static double Metal(double x, double y, int seed) =>
        0.9 + 0.14 * (Fbm(x * 0.004, y * 0.7, seed) - 0.5) + 0.06 * (Fbm(x * 0.02, y * 0.05, seed + 4) - 0.5) + 0.05 * (1 - y / TextureSize);

    private static double Hash(int x, int y, int seed)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
            h = (h ^ (h >> 13)) * 1274126177;
            return ((h ^ (h >> 16)) & 0xFFFFFF) / (double)0xFFFFFF;
        }
    }

    private static double Noise(double x, double y, int seed)
    {
        int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y);
        double fx = x - xi, fy = y - yi;
        double sx = fx * fx * (3 - 2 * fx), sy = fy * fy * (3 - 2 * fy);
        double a = Hash(xi, yi, seed), b = Hash(xi + 1, yi, seed), c = Hash(xi, yi + 1, seed), d = Hash(xi + 1, yi + 1, seed);
        return a + (b - a) * sx + (c - a) * sy + (a - b - c + d) * sx * sy;
    }

    private static double Fbm(double x, double y, int seed)
    {
        double sum = 0, amplitude = 0.5, total = 0;
        for (int octave = 0; octave < 4; octave++)
        {
            sum += amplitude * Noise(x, y, seed + octave * 31);
            total += amplitude;
            x *= 2;
            y *= 2;
            amplitude *= 0.5;
        }
        return sum / total;
    }

    #endregion

    private static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}

public static class BoardThemes
{
    public static IReadOnlyList<BoardTheme> All { get; } =
    [
        new("gruen", "Grün", "#EBECD0", "#739552"),
        new("braun", "Braun", "#F0D9B5", "#B58863"),
        new("holz", "Holz", "#E9C795", "#A66A38", BoardSurface.Wood),
        new("walnuss", "Walnuss", "#C99B6B", "#5E3A1F", BoardSurface.Wood),
        new("marmor", "Marmor", "#F4F2EE", "#8E8A86", BoardSurface.Marble),
        new("metall", "Metall", "#D5D8DC", "#7D8288", BoardSurface.Metal),
        new("eismeer", "Eismeer", "#DEE3E6", "#8CA2AD"),
        new("ozean", "Ozean", "#D9E8F2", "#4A7FA7"),
        new("himmel", "Himmel", "#F4F9FF", "#9CC8EB"),
        new("lila", "Lila", "#E8E0F0", "#8C6BB1"),
        new("rosa", "Rosa", "#F6E1E5", "#D48E9C"),
        new("nacht", "Nacht", "#5B5E68", "#2E3037"),
        new("zeitung", "Zeitung", "#FFFFFF", "#2A2A2A", BoardSurface.Hatch, "#000000"),
        new("8bit", "8-Bit", "#E8E6C8", "#6E9150", BoardSurface.Pixel)
    ];

    public static BoardTheme Get(string? key) => All.FirstOrDefault(t => t.Key == key) ?? All[0];
}
