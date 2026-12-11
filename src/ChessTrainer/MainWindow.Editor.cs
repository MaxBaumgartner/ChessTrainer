using System.IO;
using System.Windows;
using ChessTrainer.Core.Chess;
using ChessTrainer.Core.Training;

namespace ChessTrainer;

/// <summary>Making an own trap: play the line on the board, mark the opponent's mistake, save.</summary>
public partial class MainWindow
{
    private bool _editing;
    private readonly List<Move> _editorMoves = [];

    private void OnNewTrap(object sender, RoutedEventArgs e)
    {
        _generation++;
        _session = null;
        _editing = true;
        _editorMoves.Clear();
        TrapNameBox.Text = "";
        TrapOpeningBox.Text = "";
        TrapDescriptionBox.Text = "";
        EditorError.Text = "";
        Board.Flipped = false;
        Board.Arrow = null;
        Board.HintSquare = null;
        Board.WrongSquare = null;
        BoardCaption.Text = "Spiel beide Seiten";
        ShowPanel(EditorPanel);
        RefreshEditor(null);
    }

    private void EditorMove(Move move)
    {
        var before = EditorPosition();
        _editorMoves.Add(move);
        var after = before.Play(move);
        Sounds.PlayMove(before, move, after);
        EditorError.Text = "";
        RefreshEditor(move);
    }

    private void OnEditorUndo(object sender, RoutedEventArgs e)
    {
        if (_editorMoves.Count == 0) return;
        _editorMoves.RemoveAt(_editorMoves.Count - 1);
        RefreshEditor(null);
    }

    private void OnFlip(object sender, RoutedEventArgs e) => Board.Flipped = !Board.Flipped;

    private Position EditorPosition()
    {
        var position = Position.Start;
        foreach (var move in _editorMoves) position = position.Play(move);
        return position;
    }

    private List<string> EditorSans()
    {
        var sans = new List<string>();
        var position = Position.Start;
        foreach (var move in _editorMoves)
        {
            sans.Add(San.ToSan(position, move));
            position = position.Play(move);
        }
        return sans;
    }

    private void RefreshEditor(Move? animate)
    {
        int selected = EditorMoves.SelectedIndex;
        var sans = EditorSans();
        EditorMoves.ItemsSource = sans.Select((san, i) => Notation.Numbered(i, san)).ToList();
        EditorMoves.SelectedIndex = selected < sans.Count ? selected : -1;
        if (sans.Count > 0) EditorMoves.ScrollIntoView(EditorMoves.Items[^1]);
        var position = EditorPosition();
        Board.Show(position, animate);
        Board.LastMove = _editorMoves.Count > 0 ? _editorMoves[^1] : null;
        Board.Interactive = position.IsCheckmate || position.IsStalemate ? null : position.SideToMove;
    }

    private void OnSaveTrap(object sender, RoutedEventArgs e)
    {
        var sans = EditorSans();
        int mistake = EditorMoves.SelectedIndex;
        string? problem =
            sans.Count < 2 ? "Spiel zuerst die Züge der Falle auf dem Brett." :
            mistake < 0 ? "Markiere in der Zugliste den Fehler des Gegners." :
            mistake >= sans.Count - 1 ? "Nach dem Fehler fehlt noch die Strafe – spiel mindestens einen Zug weiter." :
            (sans.Count - mistake) % 2 != 0 ? "Die Zugfolge muss mit einem Zug der Seite enden, die die Falle stellt. Nimm den letzten Zug zurück oder spiel noch einen." :
            TrapNameBox.Text.Trim().Length == 0 ? "Gib der Falle einen Namen." :
            null;
        if (problem != null)
        {
            EditorError.Text = problem;
            return;
        }
        try
        {
            var trap = Traps.FromPlayedLine(TrapNameBox.Text, TrapOpeningBox.Text, TrapDescriptionBox.Text, sans, mistake);
            _ownTraps.Add(trap);
            Traps.SaveOwn(App.OwnTrapsPath, _ownTraps);
            _progress.OwnTrapsCreated++;
            SaveProgress();
            CheckAchievements();
            OnBackToMenu(sender, e);
            TabTraps.IsChecked = true;
            TrapList.SelectedItem = ((IEnumerable<TrapRow>)TrapList.ItemsSource).FirstOrDefault(r => r.Trap == trap);
            TrapList.ScrollIntoView(TrapList.SelectedItem);
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or InvalidOperationException)
        {
            EditorError.Text = "Konnte nicht gespeichert werden: " + ex.Message;
        }
    }
}
