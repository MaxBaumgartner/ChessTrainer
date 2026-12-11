using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using ChessTrainer.Core.Chess;
using SharpVectors.Converters;
using SharpVectors.Renderers.Wpf;

namespace ChessTrainer.Controls;

/// <summary>A piece set from Lichess, with who drew it and under which licence (see LIZENZEN.md).</summary>
public sealed record SvgPieceSet(string Folder, string Name, string Author, string License);

/// <summary>
/// The Lichess piece sets in Pieces/&lt;set&gt;/wK.svg … bP.svg, turned into WPF drawings on first use. Every file is
/// put into a 100 × 100 frame first, so sets with different view boxes all fill the square the same way.
/// </summary>
public static partial class SvgPieces
{
    public static IReadOnlyList<SvgPieceSet> Sets { get; } =
    [
        new("cburnett", "CBurnett", "Colin M.L. Burnett", "GPLv2+"),
        new("merida", "Merida", "Armando Hernandez Marroquin", "GPLv2+"),
        new("california", "California", "Jerry S.", "CC BY-NC-SA 4.0"),
        new("cardinal", "Cardinal", "sadsnake1", "CC BY-NC-SA 4.0"),
        new("maestro", "Maestro", "sadsnake1", "CC BY-NC-SA 4.0"),
        new("fresca", "Fresca", "sadsnake1", "CC BY-NC-SA 4.0"),
        new("gioco", "Gioco", "sadsnake1", "CC BY-NC-SA 4.0"),
        new("staunty", "Staunty", "sadsnake1", "CC BY-NC-SA 4.0"),
        new("tatiana", "Tatiana", "sadsnake1", "CC BY-NC-SA 4.0"),
        new("chessnut", "Chessnut", "Alexis Luengas", "Apache 2.0"),
        new("horsey", "Horsey", "cham, michael1241", "CC BY-NC-SA 4.0"),
        new("anarcandy", "Anarcandy", "caderek", "CC BY-NC-SA 4.0"),
        new("fantasy", "Fantasy", "Maurizio Monge", "MIT"),
        new("spatial", "Spatial", "Maurizio Monge", "MIT"),
        new("celtic", "Celtic", "Maurizio Monge", "MIT"),
        new("pixel", "Pixel", "therealqtpi", "AGPLv3+"),
        new("rhosgfx", "RhosGFX", "RhosGFX", "CC0 1.0"),
        new("shapes", "Formen", "flugsio", "CC BY-SA 4.0"),
        new("xkcd", "xkcd", "Randall Munroe", "CC BY-NC-SA 2.5")
    ];

    private static readonly Dictionary<(string, Piece), Drawing?> Cache = [];

    public static PieceStyle Style(SvgPieceSet set) =>
        new("lichess-" + set.Folder, set.Name + " (Lichess)", (dc, piece, rect) => Draw(dc, set.Folder, piece, rect));

    private static void Draw(DrawingContext dc, string folder, Piece piece, Rect rect)
    {
        var drawing = Load(folder, piece);
        if (drawing == null) return;
        double scale = rect.Width / 100;
        dc.PushTransform(new TranslateTransform(rect.X, rect.Y));
        dc.PushTransform(new ScaleTransform(scale, scale));
        dc.DrawDrawing(drawing);
        dc.Pop();
        dc.Pop();
    }

    private static Drawing? Load(string folder, Piece piece)
    {
        if (Cache.TryGetValue((folder, piece), out var cached)) return cached;
        Drawing? drawing = null;
        try
        {
            string name = (piece.Color == PieceColor.White ? "w" : "b") + char.ToUpperInvariant(piece.Letter);
            var info = Application.GetResourceStream(new Uri($"pack://application:,,,/Pieces/{folder}/{name}.svg"));
            if (info != null)
            {
                string svg;
                using (var reader = new StreamReader(info.Stream)) svg = reader.ReadToEnd();
                using var text = new StringReader(Normalize(svg));
                var converter = new FileSvgReader(new WpfDrawingSettings { IncludeRuntime = false, TextAsGeometry = true });
                drawing = Anchor(converter.Read(text));
                drawing?.Freeze();
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or ArgumentException or System.Xml.XmlException) { }
        Cache[(folder, piece)] = drawing;
        return drawing;
    }

    /// <summary>
    /// SharpVectors loses a shift in some Inkscape files (the size stays right): such pieces land outside the
    /// 100 × 100 frame. They are moved back, centred and standing on the usual baseline.
    /// </summary>
    private static Drawing? Anchor(Drawing? drawing)
    {
        if (drawing == null) return null;
        var b = drawing.Bounds;
        if (b.IsEmpty || b.Left >= -5 && b.Top >= -5 && b.Right <= 105 && b.Bottom <= 105) return drawing;
        var group = new DrawingGroup { Transform = new TranslateTransform(50 - (b.Left + b.Width / 2), 90 - b.Bottom) };
        group.Children.Add(drawing);
        return group;
    }

    /// <summary>Gives the root &lt;svg&gt; element a 100 × 100 size, keeping its view box.</summary>
    private static string Normalize(string svg)
    {
        var root = RootTag().Match(svg);
        if (!root.Success) return svg;
        string tag = SizeAttribute().Replace(root.Value, "");
        tag = tag.Insert(4, " width=\"100\" height=\"100\"");
        return svg[..root.Index] + tag + svg[(root.Index + root.Length)..];
    }

    [GeneratedRegex(@"<svg\b[^>]*>", RegexOptions.Singleline)]
    private static partial Regex RootTag();

    [GeneratedRegex(@"\s(width|height)\s*=\s*""[^""]*""")]
    private static partial Regex SizeAttribute();
}
