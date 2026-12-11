using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ChessTrainer.Controls;
using ChessTrainer.Core.Chess;

namespace ChessTrainer;

/// <summary>A choice in the settings lists, with a small picture.</summary>
public sealed record LookRow(object Item, string Name, ImageSource Preview);

/// <summary>Board and piece look, coordinates, move dots, sound.</summary>
public partial class MainWindow
{
    private bool _loadingSettings;

    private void ApplyLook()
    {
        Board.Pieces = PieceStyles.Get(_progress.PieceStyle);
        Board.Theme = BoardThemes.Get(_progress.BoardTheme);
        Board.ShowCoordinates = _progress.ShowCoordinates;
        Board.ShowLegalMoves = _progress.ShowLegalMoves;
        var set = SvgPieces.Sets.FirstOrDefault(x => "lichess-" + x.Folder == Board.Pieces.Key);
        LookCredit.Text = set == null ? "" : $"Figuren „{set.Name}“ von {set.Author} · Lizenz {set.License} · aus Lichess";
        LookCredit.Visibility = set == null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnOpenSettings(object sender, RoutedEventArgs e)
    {
        _loadingSettings = true;
        var theme = BoardThemes.Get(_progress.BoardTheme);
        var pieceRows = PieceStyles.All.Select(p => new LookRow(p, p.Name, Preview(theme, p))).ToList();
        var boardRows = BoardThemes.All.Select(t => new LookRow(t, t.Name, Preview(t, null))).ToList();
        PieceStyleList.ItemsSource = pieceRows;
        BoardThemeList.ItemsSource = boardRows;
        PieceStyleList.SelectedItem = pieceRows.First(r => r.Item == Board.Pieces);
        BoardThemeList.SelectedItem = boardRows.First(r => r.Item == Board.Theme);
        CoordinatesBox.IsChecked = _progress.ShowCoordinates;
        LegalMovesBox.IsChecked = _progress.ShowLegalMoves;
        SoundBox.IsChecked = _progress.Sound;
        _loadingSettings = false;
        PieceStyleList.ScrollIntoView(PieceStyleList.SelectedItem);
        BoardThemeList.ScrollIntoView(BoardThemeList.SelectedItem);
        BoardCaption.Text = "Vorschau";
        ShowPanel(SettingsPanel);
    }

    private void OnSettingChanged(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        if (PieceStyleList.SelectedItem is LookRow { Item: PieceStyle pieces }) _progress.PieceStyle = pieces.Key;
        if (BoardThemeList.SelectedItem is LookRow { Item: BoardTheme theme }) _progress.BoardTheme = theme.Key;
        _progress.ShowCoordinates = CoordinatesBox.IsChecked == true;
        _progress.ShowLegalMoves = LegalMovesBox.IsChecked == true;
        ApplyLook();
        SaveProgress();
    }

    private void OnSettingChanged(object sender, SelectionChangedEventArgs e) => OnSettingChanged(sender, (RoutedEventArgs)e);

    /// <summary>Three squares of a board, with a white and a black knight for piece styles.</summary>
    private BitmapSource Preview(BoardTheme theme, PieceStyle? pieces)
    {
        const double s = 32;
        double scale = VisualTreeHelper.GetDpi(this).DpiScaleX * 1.5;
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.PushClip(new RectangleGeometry(new Rect(0, 0, s * 3, s)));
            theme.Draw(dc, s);
            if (pieces != null)
            {
                pieces.Draw(dc, new Piece(PieceType.Knight, PieceColor.White), new Rect(0, 0, s, s));
                pieces.Draw(dc, new Piece(PieceType.Queen, PieceColor.Black), new Rect(s, 0, s, s));
                pieces.Draw(dc, new Piece(PieceType.King, PieceColor.White), new Rect(2 * s, 0, s, s));
            }
            dc.Pop();
        }
        var bitmap = new RenderTargetBitmap((int)(s * 3 * scale), (int)(s * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }
}
