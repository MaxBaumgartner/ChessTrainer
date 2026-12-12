using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using ChessTrainer.Core.Chess;
using ChessTrainer.Core.Training;

namespace ChessTrainer;

/// <summary>An opening in the openings list.</summary>
public sealed record OpeningRow(Opening Opening, string Name, string Group, string Runs, string Done);

/// <summary>
/// Learning openings: the choice (colour → first move → pictures, with a pencil page per opening for its variations
/// and traps), the openings list and practising: the switched-on variations and traps of an opening in turn.
/// </summary>
public partial class MainWindow
{
    private OpeningSession? _opening;
    private bool _onboardFirst;

    /// <summary>The openings the player chose, in the built-in order.</summary>
    private List<Opening> ChosenOpenings =>
        Openings.All.Where(o => _progress.ChosenOpenings?.Contains(o.Id) == true).ToList();

    private void RefreshOpenings()
    {
        var chosen = ChosenOpenings;
        OpeningsCountText.Text = chosen.Count == 0 ? "–" : $"{chosen.Count(o => _progress.OpeningLearned(o))}/{chosen.Count}";
        var selected = (OpeningList.SelectedItem as OpeningRow)?.Opening.Id;
        var rows = chosen.Select(o =>
        {
            var lines = _progress.EnabledLines(o).ToList();
            int learnedLines = lines.Count(l => _progress.LineLearned(o, l));
            bool learned = _progress.OpeningLearned(o);
            int traps = _progress.EnabledTraps(o).Count();
            string runs = $"{learnedLines}/{lines.Count} Varianten" + (traps > 0 ? $" · {traps} Fallen" : "");
            return new OpeningRow(o, o.Name, o.Group, runs, learned ? "✓" : "");
        }).ToList();
        OpeningList.ItemsSource = rows;
        OpeningList.SelectedItem = rows.FirstOrDefault(r => r.Opening.Id == selected)
                                   ?? rows.FirstOrDefault(r => r.Done == "") ?? rows.FirstOrDefault();
        NoOpeningsText.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        OpeningList.Visibility = rows.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        PracticeOpeningButton.IsEnabled = rows.Count > 0;
        MixRecordText.Text = _progress.MixedBestStreak == 0 ? "Noch kein Rekord" : $"Rekord: {_progress.MixedBestStreak} fehlerfrei in Folge";
    }

    #region Choice: colour → first move → pictures → pencil page

    /// <summary>One page of the choice: no colour yet, a colour, a colour and a first move, or one opening's parts.</summary>
    private sealed record WizardStep(PieceColor? Color, string? FirstMove, string? OpeningId = null);

    private readonly List<WizardStep> _wizard = [];
    private int _wizardAt;
    private HashSet<string> _onboardChosen = [];
    private HashSet<string> _onboardDisabled = [];

    private static string FirstMoveName(string move) => move switch
    {
        "e4" => "Königsbauer", "d4" => "Damenbauer", "c4" => "Englisch", "Nf3" => "Réti", _ => ""
    };

    /// <summary>Whether the choice is the one for punishing mistakes (else the one for learning theory).</summary>
    private bool _onboardPunish;

    private void ShowOnboarding(bool first, Opening? edit = null, bool punish = false)
    {
        _onboardFirst = first;
        _onboardPunish = punish;
        _generation++;
        _opening = null;
        _queueOpening = null;
        _onboardChosen = [.. (punish ? _progress.PunishOpenings : _progress.ChosenOpenings) ?? []];
        _onboardDisabled = [.. punish ? _progress.DisabledPunishParts : _progress.DisabledOpeningParts];
        OnboardSkip.Content = first ? "Später auswählen" : "Abbrechen";
        _wizard.Clear();
        _wizard.Add(new WizardStep(null, null));
        if (edit != null)
        {
            // Straight to the pencil page; back leads through the pictures of its first move.
            _wizard.Add(new WizardStep(edit.Side, null));
            _wizard.Add(new WizardStep(edit.Side, edit.FirstMove));
            _wizard.Add(new WizardStep(edit.Side, edit.FirstMove, edit.Id));
        }
        _wizardAt = _wizard.Count - 1;
        RenderWizard();
        OnboardOverlay.Visibility = Visibility.Visible;
    }

    private void GoWizard(WizardStep step)
    {
        _wizard.RemoveRange(_wizardAt + 1, _wizard.Count - _wizardAt - 1);
        _wizard.Add(step);
        _wizardAt = _wizard.Count - 1;
        RenderWizard();
    }

    private void WizardBack()
    {
        if (_wizardAt == 0) return;
        _wizardAt--;
        RenderWizard();
    }

    private void WizardForward()
    {
        if (_wizardAt >= _wizard.Count - 1) return;
        _wizardAt++;
        RenderWizard();
    }

    private void OnOnboardBack(object sender, RoutedEventArgs e) => WizardBack();

    /// <summary>The side buttons of the mouse go back and forward in the opening choice.</summary>
    private void OnSideMouseButton(object sender, MouseButtonEventArgs e)
    {
        if (OnboardOverlay.Visibility != Visibility.Visible) return;
        if (e.ChangedButton == MouseButton.XButton1) WizardBack();
        else if (e.ChangedButton == MouseButton.XButton2) WizardForward();
        else return;
        e.Handled = true;
    }

    private void RenderWizard()
    {
        var step = _wizard[_wizardAt];
        OnboardBack.Visibility = _wizardAt > 0 ? Visibility.Visible : Visibility.Collapsed;
        const string mouse = " Mit den seitlichen Maustasten gehst du zurück und vor.";
        UIElement content;
        if (step.Color is not { } color)
        {
            OnboardTitle.Text = _onboardFirst ? "Willkommen! Welche Farbe willst du üben?"
                : _onboardPunish ? "Fallen & Fehler: welche Farbe?" : "Eröffnungen lernen: welche Farbe?";
            OnboardHint.Text = "Du kannst danach auch die andere Farbe dazunehmen und alles später ändern." + mouse;
            var tiles = new List<Border>();
            foreach (var c in new[] { PieceColor.White, PieceColor.Black })
            {
                int n = Openings.All.Count(o => o.Side == c && _onboardChosen.Contains(o.Id));
                var target = new WizardStep(c, null);
                tiles.Add(WizardTile(Position.Start, c == PieceColor.Black, null, Notation.ColorName(c),
                    $"{Openings.All.Count(o => o.Side == c)} Eröffnungen · {Chosen(n)}", null, () => GoWizard(target)));
            }
            content = TileGrid(tiles, pictures: false);
        }
        else if (step.FirstMove is not { } move)
        {
            OnboardTitle.Text = color == PieceColor.White ? "Weiß: Womit eröffnest du?" : "Schwarz: Wogegen willst du gewappnet sein?";
            OnboardHint.Text = "Wähl den ersten Zug von Weiß." + mouse;
            var tiles = new List<Border>();
            foreach (var group in Openings.All.Where(o => o.Side == color).GroupBy(o => o.FirstMove))
            {
                var firstMove = San.Parse(Position.Start, group.Key);
                int n = group.Count(o => _onboardChosen.Contains(o.Id));
                string name = FirstMoveName(group.Key);
                string title = (color == PieceColor.White ? "1." : "Gegen 1.") + Notation.German(group.Key);
                string sub = (name.Length > 0 ? name + " · " : "") + (group.Count() == 1 ? "1 Eröffnung" : $"{group.Count()} Eröffnungen") +
                             " · " + Chosen(n);
                var target = new WizardStep(color, group.Key);
                tiles.Add(WizardTile(Position.Start.Play(firstMove), color == PieceColor.Black, firstMove, title, sub, null, () => GoWizard(target)));
            }
            content = TileGrid(tiles, pictures: false);
        }
        else if (step.OpeningId is not { } openingId)
        {
            OnboardTitle.Text = $"{Notation.ColorName(color)} · {(color == PieceColor.White ? "1." : "gegen 1.")}{Notation.German(move)}";
            OnboardHint.Text = "Klick auf ein Bild, um die Eröffnung auszuwählen (✓). Mit dem Stift wählst du ihre " +
                                (_onboardPunish ? "Fallen." : "Varianten und Fallen.") + mouse;
            var tiles = new List<Border>();
            foreach (var opening in Openings.All.Where(o => o.Side == color && o.FirstMove == move))
            {
                var id = opening.Id;
                Border? tile = null;
                tile = WizardTile(opening.End, color == PieceColor.Black, opening.Lines[0].Line[^1], opening.Name,
                    PartsText(opening) + "\n" + opening.Description, _onboardChosen.Contains(id), () =>
                    {
                        if (!_onboardChosen.Remove(id)) _onboardChosen.Add(id);
                        SetTileChecked(tile!, _onboardChosen.Contains(id));
                        UpdateOnboardCount();
                    },
                    edit: () => GoWizard(new WizardStep(color, move, id)));
                tiles.Add(tile);
            }
            content = TileGrid(tiles, pictures: true);
        }
        else
        {
            content = OpeningPartsPage(Openings.All.First(o => o.Id == openingId));
        }
        OnboardContent.Content = content;
        OnboardScroll.ScrollToTop();
        UpdateOnboardCount();

        static string Chosen(int n) => n == 0 ? "noch nichts ausgewählt" : $"{n} ausgewählt";
    }

    /// <summary>"3 von 4 Varianten · 2 Fallen" with what is switched on.</summary>
    private string PartsText(Opening opening)
    {
        if (_onboardPunish) return PunishText(opening, PunishableTraps(opening).Count(t => !_onboardDisabled.Contains(Opening.TrapPart(opening, t))));
        int lines = opening.Lines.Count(l => !_onboardDisabled.Contains(Opening.LinePart(opening, l)));
        int traps = opening.Traps.Count(t => !_onboardDisabled.Contains(Opening.TrapPart(opening, t)));
        string lineText = lines == opening.Lines.Count
            ? (lines == 1 ? "1 Variante" : $"{lines} Varianten")
            : $"{lines} von {opening.Lines.Count} Varianten";
        string trapText = opening.Traps.Count == 0 ? "" : traps == opening.Traps.Count
            ? (traps == 1 ? " · 1 Falle" : $" · {traps} Fallen")
            : $" · {traps} von {opening.Traps.Count} Fallen";
        return lineText + trapText;
    }

    /// <summary>The pencil page: switch variations and traps of one opening on and off (all are on by default).</summary>
    private UIElement OpeningPartsPage(Opening opening)
    {
        OnboardTitle.Text = $"{opening.Name}: Was willst du üben?";
        OnboardHint.Text = (_onboardPunish ? "Fehler-Stellungen kommen immer. Klick auf ein Bild schaltet eine Falle aus oder wieder an."
                               : "Alles ist an (✓). Klick auf ein Bild schaltet eine Variante oder Falle aus oder wieder an.") +
                           " Mit den seitlichen Maustasten gehst du zurück und vor.";
        bool flipped = opening.Side == PieceColor.Black;
        var page = new StackPanel();

        var chosen = new Button { Padding = new Thickness(16, 8, 16, 8), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(8, 0, 0, 6) };
        void ShowChosen()
        {
            bool on = _onboardChosen.Contains(opening.Id);
            chosen.Content = on ? "✓ Diese Eröffnung ist ausgewählt" : "Diese Eröffnung auswählen";
            chosen.Style = on ? (Style)FindResource("Primary") : (Style)FindResource("Secondary");
        }
        chosen.Click += (_, _) =>
        {
            if (!_onboardChosen.Remove(opening.Id)) _onboardChosen.Add(opening.Id);
            ShowChosen();
            UpdateOnboardCount();
        };
        ShowChosen();
        page.Children.Add(chosen);

        if (!_onboardPunish) page.Children.Add(Header("Varianten"));
        var lineTiles = opening.Lines.Select(line =>
        {
            string part = Opening.LinePart(opening, line);
            Border? tile = null;
            tile = WizardTile(line.End, flipped, line.Line[^1], line.Name, MoveText(line),
                !_onboardDisabled.Contains(part), () => TogglePart(tile!, part));
            return tile;
        }).ToList();
        if (!_onboardPunish) page.Children.Add(TileGrid(lineTiles, pictures: true));

        page.Children.Add(Header("Fallen"));
        var traps = _onboardPunish ? PunishableTraps(opening).ToList() : opening.Traps;
        if (traps.Count == 0)
            page.Children.Add(new TextBlock
            {
                Text = "Zu dieser Eröffnung gibt es noch keine Fallen.", Foreground = (Brush)FindResource("Muted"),
                Margin = new Thickness(8, 0, 0, 0)
            });
        else
        {
            var trapTiles = traps.Select(trap =>
            {
                string part = Opening.TrapPart(opening, trap);
                var puzzle = trap.ToPuzzle();
                var start = Position.FromFen(puzzle.Fen);
                var blunder = puzzle.ParsedMoves[0];
                string who = puzzle.SolverColor == opening.Side ? "Du stellst sie" : "Du musst aufpassen";
                Border? tile = null;
                tile = WizardTile(start.Play(blunder), flipped, blunder, trap.Name, $"{who} · Wertung {trap.Rating}",
                    !_onboardDisabled.Contains(part), () => TogglePart(tile!, part));
                return tile;
            }).ToList();
            page.Children.Add(TileGrid(trapTiles, pictures: true));
        }
        return page;

        TextBlock Header(string text) => new()
        {
            Text = text, FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(8, 12, 0, 0)
        };

        void TogglePart(Border tile, string part)
        {
            if (!_onboardDisabled.Remove(part)) _onboardDisabled.Add(part);
            SetTileChecked(tile, !_onboardDisabled.Contains(part));
            // Changing what to practise of an opening means wanting to practise it.
            _onboardChosen.Add(opening.Id);
            ShowChosen();
            UpdateOnboardCount();
        }
    }

    /// <summary>"1. e4 e5 2. Sf3 …" of a variation, for its picture.</summary>
    private static string MoveText(OpeningLine line)
    {
        var sans = new List<string>();
        var position = Position.Start;
        foreach (var move in line.Line)
        {
            sans.Add(San.ToSan(position, move));
            position = position.Play(move);
        }
        return Notation.MoveList(Position.Start, sans);
    }

    private static UniformGrid TileGrid(List<Border> tiles, bool pictures)
    {
        int columns = pictures ? 4 : Math.Max(1, tiles.Count);
        var grid = new UniformGrid
        {
            Columns = columns,
            HorizontalAlignment = HorizontalAlignment.Center,
            MaxWidth = pictures ? 1000 : columns * 340
        };
        if (pictures) grid.Width = 1000;
        foreach (var tile in tiles) grid.Children.Add(tile);
        return grid;
    }

    /// <summary>
    /// A picture of a position with a title; a check mark when <paramref name="check"/> is true, and a pencil in the
    /// top right corner when <paramref name="edit"/> is given.
    /// </summary>
    private Border WizardTile(Position position, bool flipped, Move? last, string title, string sub, bool? check, Action click, Action? edit = null)
    {
        var board = new Controls.BoardView
        {
            Width = 320, Height = 320, Pieces = Board.Pieces, Theme = Board.Theme, ShowCoordinates = false,
            Flipped = flipped, IsHitTestVisible = false, Focusable = false
        };
        board.Show(position);
        board.LastMove = last;
        var picture = new Grid();
        picture.Children.Add(new Viewbox { Child = board, Stretch = Stretch.Uniform });
        if (check != null)
        {
            picture.Children.Add(new Border { Background = new SolidColorBrush(Color.FromArgb(0x55, 0, 0, 0)), Tag = "check" });
            picture.Children.Add(new Border
            {
                Tag = "check", Width = 52, Height = 52, CornerRadius = new CornerRadius(26),
                Background = (Brush)FindResource("Accent"), BorderBrush = Brushes.White, BorderThickness = new Thickness(3),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = "", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 24, Foreground = Brushes.White,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
                }
            });
        }
        if (edit != null)
        {
            var pencil = new Border
            {
                Width = 38, Height = 38, CornerRadius = new CornerRadius(8), Margin = new Thickness(6),
                Background = new SolidColorBrush(Color.FromArgb(0xE6, 0x2A, 0x28, 0x25)),
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
                Cursor = Cursors.Hand, ToolTip = "Varianten und Fallen auswählen",
                Child = new TextBlock
                {
                    Text = "", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 17, Foreground = Brushes.White,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
                }
            };
            pencil.MouseEnter += (_, _) => pencil.Background = (Brush)FindResource("Accent");
            pencil.MouseLeave += (_, _) => pencil.Background = new SolidColorBrush(Color.FromArgb(0xE6, 0x2A, 0x28, 0x25));
            pencil.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                edit();
            };
            picture.Children.Add(pencil);
        }
        var stack = new StackPanel();
        stack.Children.Add(picture);
        stack.Children.Add(new TextBlock { Text = title, FontSize = 17, FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 8, 2, 0), TextWrapping = TextWrapping.Wrap });
        stack.Children.Add(new TextBlock { Text = sub, FontSize = 12, Foreground = (Brush)FindResource("Muted"), Margin = new Thickness(2, 2, 2, 0), TextWrapping = TextWrapping.Wrap });
        var tile = new Border
        {
            Child = stack, Background = (Brush)FindResource("CardBg"), CornerRadius = new CornerRadius(10),
            Padding = new Thickness(10), Margin = new Thickness(8), BorderThickness = new Thickness(3),
            BorderBrush = Brushes.Transparent, Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Top
        };
        tile.MouseEnter += (_, _) => { if (tile.Tag is not true) tile.BorderBrush = new SolidColorBrush(Color.FromRgb(0x5A, 0x57, 0x53)); };
        tile.MouseLeave += (_, _) => { if (tile.Tag is not true) tile.BorderBrush = Brushes.Transparent; };
        tile.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            click();
        };
        if (check != null) SetTileChecked(tile, check.Value);
        return tile;
    }

    private void SetTileChecked(Border tile, bool on)
    {
        tile.Tag = on;
        tile.BorderBrush = on ? (Brush)FindResource("Accent") : Brushes.Transparent;
        var picture = (Grid)((StackPanel)tile.Child).Children[0];
        foreach (var child in picture.Children.OfType<Border>().Where(b => b.Tag is "check"))
            child.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateOnboardCount()
    {
        int n = _onboardChosen.Count;
        OnboardCount.Text = n == 0 ? "Noch nichts ausgewählt" : n == 1 ? "1 Eröffnung ausgewählt" : $"{n} Eröffnungen ausgewählt";
    }

    private void OnOnboardDone(object sender, RoutedEventArgs e)
    {
        var chosen = Openings.All.Where(o => _onboardChosen.Contains(o.Id)).Select(o => o.Id).ToList();
        // The first choice is the start for both; after that each has its own.
        if (_onboardPunish || _onboardFirst)
        {
            _progress.PunishOpenings = [.. chosen];
            _progress.DisabledPunishParts = _onboardDisabled.Where(p => p.StartsWith("trap:", StringComparison.Ordinal)).ToHashSet(StringComparer.Ordinal);
        }
        if (!_onboardPunish)
        {
            _progress.ChosenOpenings = chosen;
            _progress.DisabledOpeningParts = new HashSet<string>(_onboardDisabled, StringComparer.Ordinal);
        }
        SaveProgress();
        bool toPunish = _onboardPunish || _onboardFirst;
        LeaveOnboarding();
        if (chosen.Count > 0) (toPunish ? TabPunish : TabOpenings).IsChecked = true;
    }

    private void OnOnboardSkip(object sender, RoutedEventArgs e)
    {
        if (_onboardFirst)
        {
            _progress.ChosenOpenings = [];
            SaveProgress();
        }
        LeaveOnboarding();
    }

    private void LeaveOnboarding()
    {
        OnboardOverlay.Visibility = Visibility.Collapsed;
        OnboardContent.Content = null;
        OnBackToMenu(this, new RoutedEventArgs());
    }

    private void OnChooseOpenings(object sender, RoutedEventArgs e) => ShowOnboarding(first: false);

    private void OnEditOpeningRow(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: Opening opening }) ShowOnboarding(first: false, edit: opening);
    }

    /// <summary>For <c>--screenshot</c>: white, black, a first move, pick:&lt;id&gt;, edit:&lt;id&gt;, off:&lt;part&gt;, back, fwd, done.</summary>
    private void WizardSnapshot(string what)
    {
        var step = _wizard[_wizardAt];
        if (what == "white") GoWizard(new WizardStep(PieceColor.White, null));
        else if (what == "black") GoWizard(new WizardStep(PieceColor.Black, null));
        else if (what == "back") WizardBack();
        else if (what == "fwd") WizardForward();
        else if (what == "done") OnOnboardDone(this, new RoutedEventArgs());
        else if (what.StartsWith("pick:"))
        {
            string id = what[5..];
            if (!_onboardChosen.Remove(id)) _onboardChosen.Add(id);
            RenderWizard();
        }
        else if (what.StartsWith("edit:"))
        {
            var opening = Openings.All.First(o => o.Id == what[5..]);
            GoWizard(new WizardStep(opening.Side, opening.FirstMove, opening.Id));
        }
        else if (what.StartsWith("off:"))
        {
            _onboardDisabled.Add(what[4..]);
            RenderWizard();
        }
        else GoWizard(step with { FirstMove = what });
    }

    #endregion

    #region Practising: the variations and traps of an opening in turn

    /// <summary>One thing to practise: a variation to play through or a trap to solve.</summary>
    private sealed record OpeningItem(OpeningLine? Line, TrapDefinition? Trap);

    private Opening? _queueOpening;
    private List<OpeningItem> _queue = [];
    private int _queueAt;

    private void OnPracticeOpening(object sender, RoutedEventArgs e)
    {
        if (OpeningList.SelectedItem is OpeningRow row) StartOpeningQueue(row.Opening);
    }

    /// <summary>Variations not yet learned come first; after each variation one of the traps, unsolved ones first.</summary>
    private List<OpeningItem> BuildQueue(Opening opening)
    {
        var random = new Random();
        var lines = new Queue<OpeningLine>(_progress.EnabledLines(opening)
            .OrderBy(l => _progress.OpeningRuns.GetValueOrDefault(Opening.LineKey(opening, l))).ThenBy(_ => random.Next()));
        var traps = new Queue<TrapDefinition>(_progress.EnabledTraps(opening)
            .OrderBy(t => _progress.SolvedTraps.Contains(t.Id) ? 1 : 0).ThenBy(_ => random.Next()));
        var items = new List<OpeningItem>();
        while (lines.Count > 0 || traps.Count > 0)
        {
            if (lines.Count > 0) items.Add(new OpeningItem(lines.Dequeue(), null));
            if (traps.Count > 0) items.Add(new OpeningItem(null, traps.Dequeue()));
        }
        return items;
    }

    private void StartOpeningQueue(Opening opening)
    {
        _queueOpening = opening;
        _queue = BuildQueue(opening);
        _queueAt = 0;
        if (_queue.Count == 0)
        {
            OnBackToMenu(this, new RoutedEventArgs());
            MessageBox.Show($"Bei „{opening.Name}“ ist alles ausgeschaltet. Schalte mit dem Stift Varianten oder Fallen ein.", "Schachtrainer");
            return;
        }
        RunQueueItem();
    }

    private void RunQueueItem()
    {
        if (_queueOpening is not { } opening) return;
        var item = _queue[_queueAt];
        if (item.Line != null) StartOpening(opening, item.Line);
        else if (item.Trap != null)
        {
            StartPuzzle(item.Trap.ToPuzzle(), null, "Weiter");
            TrainSubtitle.Text = $"{opening.Name} · Falle · {QueuePosition()}";
        }
    }

    private string QueuePosition() => $"Teil {_queueAt + 1} von {_queue.Count}";

    /// <summary>Next variation or trap; after the last one, the next chosen opening (not yet learned ones first).</summary>
    private void AdvanceOpeningQueue()
    {
        if (_queueOpening is not { } opening) return;
        if (_queueAt + 1 < _queue.Count)
        {
            _queueAt++;
            RunQueueItem();
            return;
        }
        var chosen = ChosenOpenings.Where(o => _progress.EnabledLines(o).Any() || _progress.EnabledTraps(o).Any()).ToList();
        if (chosen.Count == 0)
        {
            OnBackToMenu(this, new RoutedEventArgs());
            return;
        }
        int index = chosen.FindIndex(o => o.Id == opening.Id);
        var order = chosen.Skip(index + 1).Concat(chosen.Take(index + 1)).ToList();
        var next = order.FirstOrDefault(o => !_progress.OpeningLearned(o)) ?? order.First();
        StartOpeningQueue(next);
    }

    private void StartOpening(Opening opening, OpeningLine line) => StartOpeningSession(new OpeningSession(opening, line));

    private async void StartOpeningSession(OpeningSession session)
    {
        _generation++;
        _session = null;
        _opening = session;
        var opening = session.Opening;
        var line = session.Variation;
        ShowPanel(OpeningPanel);
        Board.Flipped = session.Side == PieceColor.Black;
        Board.Arrow = null;
        Board.HintSquare = null;
        Board.WrongSquare = null;
        Board.LastMove = null;
        Board.Show(Position.Start);
        if (_mixed is { } mixed)
        {
            BoardCaption.Text = $"Gegen alle Eröffnungen – du spielst {Notation.ColorName(session.Side)}";
            OpeningTitle.Text = "Gegen alle Eröffnungen";
            OpeningSubtitle.Text = $"Runde {mixed.Round} · {mixed.Streak} fehlerfrei in Folge (Rekord {_progress.MixedBestStreak})" +
                                   $"\nDu spielst {Notation.ColorName(session.Side)}. Welche Eröffnung kommt wohl?";
            OpeningDescriptionText.Text = "";
        }
        else
        {
            BoardCaption.Text = $"{opening.Name} – du spielst {Notation.ColorName(opening.Side)}";
            OpeningTitle.Text = opening.Name;
            OpeningSubtitle.Text = $"Variante: {line.Name}" + (_queueOpening == opening ? $" · {QueuePosition()}" : "") +
                                   $"\nDu spielst {Notation.ColorName(opening.Side)}, der Gegner antwortet nach der Theorie.";
            OpeningDescriptionText.Text = opening.Description;
        }
        UpdateOpeningView();
        await OpponentOpeningMoveAsync(session);
    }

    private async Task OpponentOpeningMoveAsync(OpeningSession session)
    {
        if (session.Finished || session.IsLearnersTurn) return;
        int generation = _generation;
        Board.Interactive = null;
        UpdateOpeningView();
        await Task.Delay(session.Played == 0 ? 300 : 450);
        if (generation != _generation || _opening != session) return;
        var before = session.Position;
        var move = session.PlayOpponent();
        if (move == null) return;
        Board.Show(session.Position, move);
        Board.LastMove = move;
        Sounds.PlayMove(before, move.Value, session.Position);
        UpdateOpeningView();
    }

    private async void OpeningMove(Move move)
    {
        if (_opening is not { } session) return;
        var before = session.Position;
        var verdict = session.TryMove(move);
        switch (verdict)
        {
            case OpeningVerdict.Illegal or OpeningVerdict.NotYourTurn:
                return;
            case OpeningVerdict.Wrong:
                Sounds.Play(Sfx.Wrong);
                Board.Show(session.Position);
                Board.WrongSquare = move.To;
                Board.Arrow = session.ExpectedMove;
                var theory = session.TheoryMoves.Select(m => Notation.German(San.ToSan(before, m))).ToList();
                string right = theory[0] + (theory.Count > 1 ? $" (auch Theorie: {string.Join(", ", theory.Skip(1))})" : "");
                SetOpeningStatus("Nicht der Theoriezug", $"Hier spielt man {right}. Spiel den Zug mit dem Pfeil nach.", "Bad");
                return;
        }
        Board.WrongSquare = null;
        Board.Arrow = null;
        Board.Show(session.Position, move);
        Board.LastMove = move;
        Sounds.PlayMove(before, move, session.Position);
        if (verdict == OpeningVerdict.Finished)
        {
            FinishOpening(session);
            return;
        }
        UpdateOpeningView();
        await OpponentOpeningMoveAsync(session);
    }

    private void FinishOpening(OpeningSession session)
    {
        var opening = session.Opening;
        var line = session.Variation;
        bool wasLearned = _progress.LineLearned(opening, line);
        _progress.RecordOpening(opening, line, session.Clean);
        SaveProgress();
        CheckAchievements();
        Sounds.Play(session.Clean ? Sfx.Solved : Sfx.Correct);
        int runs = _progress.OpeningRuns.GetValueOrDefault(Opening.LineKey(opening, line));
        int left = Openings.LearnedAfter - runs;
        string detail = _progress.LineLearned(opening, line)
            ? wasLearned ? "Diese Variante kannst du schon. Wiederholen hält sie frisch."
            : _progress.OpeningLearned(opening) ? $"Variante gelernt – damit kannst du „{opening.Name}“ ✓" : "Variante gelernt ✓"
            : session.Clean
                ? left == 1 ? "Noch ein fehlerfreier Durchgang bis „gelernt“." : $"Noch {left} fehlerfreie Durchgänge bis „gelernt“."
                : "Mit Fehlern oder Tipps zählt der Durchgang nicht. Versuch es gleich nochmal.";
        if (_mixed is { } mixed)
        {
            mixed.Streak = session.Clean ? mixed.Streak + 1 : 0;
            bool record = mixed.Streak > _progress.MixedBestStreak;
            if (record)
            {
                _progress.MixedBestStreak = mixed.Streak;
                SaveProgress();
            }
            detail = $"Das war: {opening.Name} – {line.Name}." +
                     (session.Clean ? $" {mixed.Streak} fehlerfrei in Folge{(record ? " – neuer Rekord!" : ".")}" : " Die Serie beginnt von vorn.");
            OpeningDescriptionText.Text = opening.Description;
        }
        SetOpeningStatus(session.Clean ? "Fehlerfrei!" : "Durch – mit Fehlern oder Tipps", detail, session.Clean ? "Accent" : null);
        UpdateOpeningView(updateStatus: false);
    }

    private void UpdateOpeningView(bool updateStatus = true)
    {
        if (_opening is not { } session) return;
        OpeningMovesText.Text = Notation.MoveList(Position.Start, session.PlayedSan);
        OpeningProgress.Value = session.Count == 0 ? 0 : (double)session.Played / session.Count;
        bool yourTurn = session.IsLearnersTurn;
        Board.Interactive = yourTurn ? session.Opening.Side : null;
        OpeningHintButton.IsEnabled = yourTurn;
        OpeningNextButton.Content = session.Finished ? "Weiter" : "Überspringen";
        OpeningNextButton.Style = session.Finished ? (Style)FindResource("Primary") : (Style)FindResource("Secondary");
        if (!updateStatus) return;
        if (yourTurn) SetOpeningStatus("Dein Zug", $"Zug {session.Played / 2 + 1} – welcher Zug gehört hierher?", null);
        else if (!session.Finished) SetOpeningStatus("Gegner zieht …", "", null);
    }

    private void SetOpeningStatus(string title, string detail, string? brush)
    {
        OpeningStatusText.Text = title;
        OpeningStatusText.Foreground = brush == null ? (Brush)FindResource("Fg") : (Brush)FindResource(brush);
        OpeningStatusDetail.Text = detail;
    }

    private void OnOpeningHint(object sender, RoutedEventArgs e)
    {
        if (_opening is not { } session || session.Hint() is not { } move) return;
        Board.Arrow = move;
        SetOpeningStatus("Tipp", $"Spiel {Notation.German(San.ToSan(session.Position, move))}.", null);
    }

    private void OnRetryOpening(object sender, RoutedEventArgs e)
    {
        if (_opening != null) StartOpeningSession(new OpeningSession(_opening.Opening, _opening.Variation));
    }

    private void OnNextOpening(object sender, RoutedEventArgs e)
    {
        if (_mixed != null) StartMixedRound();
        else if (_queueOpening != null) AdvanceOpeningQueue();
        else OnBackToMenu(sender, e);
    }

    #endregion

    #region Against all openings

    /// <summary>The "against all openings" mode: which colour (null: random each round), whose variations, the round and streak.</summary>
    private sealed class MixedState(PieceColor? color, bool mine)
    {
        public PieceColor? Color { get; } = color;
        public bool Mine { get; } = mine;
        public int Round { get; set; }
        public int Streak { get; set; }
    }

    private MixedState? _mixed;
    private readonly Random _mixedRandom = new();

    private void OnStartMixed(object sender, RoutedEventArgs e)
    {
        PieceColor? color = MixWhite.IsChecked == true ? PieceColor.White : MixBlack.IsChecked == true ? PieceColor.Black : null;
        bool mine = MixMineBox.IsChecked == true;
        if (mine && !MixedPool(PieceColor.White, true).Any() && !MixedPool(PieceColor.Black, true).Any())
        {
            MessageBox.Show("Du hast noch keine Eröffnungen ausgewählt – nimm „Nur meine“ weg oder wähle welche aus.", "Schachtrainer");
            return;
        }
        _queueOpening = null;
        _mixed = new MixedState(color, mine);
        StartMixedRound();
    }

    /// <summary>All variations of one side; with <paramref name="mine"/> only the switched-on ones of the chosen openings.</summary>
    private IEnumerable<OpeningChoice> MixedPool(PieceColor side, bool mine) =>
        (mine ? ChosenOpenings : Openings.All).Where(o => o.Side == side)
            .SelectMany(o => (mine ? _progress.EnabledLines(o) : o.Lines).Select(l => new OpeningChoice(o, l)));

    private void StartMixedRound()
    {
        if (_mixed is not { } mixed) return;
        var color = mixed.Color ?? (_mixedRandom.Next(2) == 0 ? PieceColor.White : PieceColor.Black);
        var pool = MixedPool(color, mixed.Mine).ToList();
        if (pool.Count == 0)
        {
            color = color.Other(); // "Nur meine" with openings for one colour only
            pool = MixedPool(color, mixed.Mine).ToList();
        }
        mixed.Round++;
        StartOpeningSession(new OpeningSession(pool, color, _mixedRandom));
    }

    #endregion
}
