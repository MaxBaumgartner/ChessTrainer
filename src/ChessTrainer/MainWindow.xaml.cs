using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ChessTrainer.Core.Chess;
using ChessTrainer.Core.Training;

namespace ChessTrainer;

/// <summary>A theme in the tactics list.</summary>
public sealed class ThemeRow : INotifyPropertyChanged
{
    public required string Key { get; init; }
    public required string Name { get; init; }
    public string PercentText { get; init; } = "–";
    public Brush PercentBrush { get; init; } = Brushes.Gray;
    public bool IsChecked
    {
        get;
        set { field = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsChecked))); }
    }
    public event PropertyChangedEventHandler? PropertyChanged;
}

/// <summary>A trap in the trap list.</summary>
public sealed record TrapRow(TrapDefinition Trap, string Name, string Opening, string Rating, string Done);

/// <summary>The menu: ratings, theme choice, trap list, statistics. Training and the trap editor are in the other parts.</summary>
public partial class MainWindow : Window
{
    private readonly Progress _progress;
    private readonly List<TrapDefinition> _ownTraps;
    private PuzzleDatabase? _db;
    private List<ThemeRow> _themeRows = [];

    public MainWindow()
    {
        InitializeComponent();
        _progress = Progress.Load(App.ProgressPath);
        _ownTraps = Traps.LoadOwn(App.OwnTrapsPath);
        Sounds.Enabled = _progress.Sound;
        SoundBox.IsChecked = _progress.Sound;
        MinRatingBox.Text = _progress.MinRating.ToString();
        MaxRatingBox.Text = _progress.MaxRating.ToString();
        ApplyLook();
        Board.MoveRequested += OnBoardMove;
        Board.Show(Position.Start);
        Loaded += async (_, _) => await OpenDatabaseAsync();
        Closed += (_, _) =>
        {
            SaveProgress();
            _db?.Dispose();
        };
        RefreshMenu();
    }

    private IEnumerable<TrapDefinition> AllTraps => Traps.BuiltIn.OrderBy(t => t.Rating).Concat(_ownTraps);

    private void SaveProgress()
    {
        try { _progress.Save(App.ProgressPath); }
        catch (IOException ex) { MessageBox.Show("Fortschritt konnte nicht gespeichert werden: " + ex.Message, "Schachtrainer"); }
    }

    #region Puzzle database

    private async Task OpenDatabaseAsync()
    {
        _db?.Dispose();
        _db = null;
        if (File.Exists(App.PuzzlePath))
        {
            NoDatabaseText.Text = "Rätsel werden geladen …";
            NoDatabaseCard.Visibility = Visibility.Visible;
            try { _db = await Task.Run(() => PuzzleDatabase.Open(App.PuzzlePath)); }
            catch (Exception ex) when (ex is IOException or InvalidDataException or EndOfStreamException)
            {
                NoDatabaseText.Text = "Die Rätsel-Datei ist beschädigt: " + ex.Message;
            }
        }
        RefreshThemes();
    }

    private void RefreshThemes()
    {
        bool ready = _db != null;
        StartTacticsButton.IsEnabled = ready;
        ThemeHeader.Visibility = ready ? Visibility.Visible : Visibility.Collapsed;
        DownloadButton.Visibility = ready || _download != null ? Visibility.Collapsed : Visibility.Visible;
        if (!ready)
        {
            NoDatabaseCard.Visibility = Visibility.Visible;
            if (!File.Exists(App.PuzzlePath))
                NoDatabaseText.Text = "Für Taktik-Rätsel fehlt noch die Rätsel-Datenbank von Lichess (einmalig ca. 311 MB, danach offline, auf der Platte dann etwa " +
                                      "115 MB). " +
                                      "Die Eröffnungsfallen gehen schon jetzt.";
            ThemeList.ItemsSource = null;
            return;
        }
        NoDatabaseCard.Visibility = Visibility.Collapsed;
        var selected = _progress.SelectedThemes;
        _themeRows = _db!.ThemeNames
            .Where(ThemeNames.IsTrainable)
            .Select(key =>
            {
                _progress.Themes.TryGetValue(key, out var score);
                return new ThemeRow
                {
                    Key = key,
                    Name = ThemeNames.Display(key),
                    PercentText = score is { Tried: > 0 } ? $"{score.Percent} %" : "–",
                    PercentBrush = PercentBrush(score),
                    IsChecked = selected.Count == 0 || selected.Contains(key)
                };
            })
            .OrderBy(r => r.Name, StringComparer.CurrentCulture)
            .ToList();
        ThemeList.ItemsSource = _themeRows;
        AllThemesBox.IsChecked = _themeRows.All(r => r.IsChecked);
    }

    private Brush PercentBrush(ThemeScore? score) => score is not { Tried: > 0 }
        ? (Brush)FindResource("Muted")
        : score.Percent >= 70 ? (Brush)FindResource("Accent")
        : score.Percent >= 40 ? new SolidColorBrush(Color.FromRgb(0xE6, 0xB4, 0x3C))
        : (Brush)FindResource("Bad");

    #endregion

    /// <summary>Drives the window for <c>--screenshot</c> (development only).</summary>
    internal void RunSnapshotAction(string action)
    {
        if (action == "tab:traps") TabTraps.IsChecked = true;
        else if (action == "tab:stats") TabStats.IsChecked = true;
        else if (action == "editor") OnNewTrap(this, new RoutedEventArgs());
        else if (action.StartsWith("trap:"))
        {
            var trap = AllTraps.First(t => t.Id == action[5..]);
            StartPuzzle(trap.ToPuzzle(), null, "Nächste Falle", practiceOnly: true);
        }
        else if (action == "settings") OnOpenSettings(this, new RoutedEventArgs());
        else if (action.StartsWith("scroll:")) PieceStyleList.ScrollIntoView(PieceStyleList.Items[int.Parse(action[7..])]);
        else if (action.StartsWith("look:"))
        {
            var parts = action.Split(':');
            Board.Pieces = Controls.PieceStyles.Get(parts[1]);
            Board.Theme = Controls.BoardThemes.Get(parts[2]);
        }
        else if (action == "start") OnStartTactics(this, new RoutedEventArgs());
        else if (action == "hint") OnHint(this, new RoutedEventArgs());
        else if (action == "solve") OnSolution(this, new RoutedEventArgs());
    }

    #region Menu

    private void RefreshMenu()
    {
        PuzzleRatingText.Text = _progress.PuzzleRating.ToString();
        TrapRatingText.Text = _progress.TrapRating.ToString();
        int due = _progress.DueMistakes(DateTime.UtcNow).Count();
        RepeatButton.Content = due == 0 ? "Keine Fehler fällig" : $"Fehler wiederholen ({due} fällig)";
        RepeatButton.IsEnabled = due > 0;

        var selectedTrap = (TrapList.SelectedItem as TrapRow)?.Trap.Id;
        var rows = AllTraps.Select(t => new TrapRow(t, t.Name,
            t.Own ? "Eigene" + (t.Opening.Length > 0 ? " · " + t.Opening : "") : t.Opening,
            t.Rating.ToString(),
            _progress.SolvedTraps.Contains(t.Id) ? "✓" : "")).ToList();
        TrapList.ItemsSource = rows;
        TrapList.SelectedItem = rows.FirstOrDefault(r => r.Trap.Id == selectedTrap) ?? rows.FirstOrDefault();
        OnTrapSelected(this, null!);
        RefreshThemes();
        RefreshStats();
    }

    private void OnTabChanged(object sender, RoutedEventArgs e)
    {
        if (TacticsPage == null) return; // during start-up
        TacticsPage.Visibility = TabTactics.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        TrapsPage.Visibility = TabTraps.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        StatsPage.Visibility = TabStats.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ShowPanel(FrameworkElement panel)
    {
        foreach (var p in new FrameworkElement[] { MenuPanel, TrainPanel, EditorPanel, SettingsPanel })
            p.Visibility = p == panel ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnBackToMenu(object sender, RoutedEventArgs e)
    {
        _generation++;
        _session = null;
        _editing = false;
        Board.Interactive = null;
        Board.Arrow = null;
        Board.HintSquare = null;
        Board.WrongSquare = null;
        BoardCaption.Text = "";
        ShowPanel(MenuPanel);
        RefreshMenu();
    }

    private void OnSoundToggled(object sender, RoutedEventArgs e)
    {
        _progress.Sound = Sounds.Enabled = SoundBox.IsChecked == true;
        SaveProgress();
    }

    private void OnAllThemes(object sender, RoutedEventArgs e)
    {
        bool on = AllThemesBox.IsChecked == true;
        foreach (var row in _themeRows) row.IsChecked = on;
    }

    private void OnThemeClicked(object sender, RoutedEventArgs e) =>
        AllThemesBox.IsChecked = _themeRows.All(r => r.IsChecked);

    private void OnRangeAroundMe(object sender, RoutedEventArgs e)
    {
        int r = _progress.PuzzleRating;
        MinRatingBox.Text = Math.Max(400, (r - 200) / 50 * 50).ToString();
        MaxRatingBox.Text = ((r + 200) / 50 * 50).ToString();
    }

    private bool ReadRange(out int min, out int max)
    {
        bool ok = int.TryParse(MinRatingBox.Text.Trim(), out min) & int.TryParse(MaxRatingBox.Text.Trim(), out max);
        if (!ok || min < 0 || max > 3500 || min > max)
        {
            MessageBox.Show("Bitte einen gültigen Wertungsbereich eingeben, z. B. 1000 – 1600.", "Schachtrainer");
            return false;
        }
        return true;
    }

    private void OnTrapSelected(object sender, SelectionChangedEventArgs e) =>
        DeleteTrapButton.IsEnabled = TrapList.SelectedItem is TrapRow { Trap.Own: true };

    private void OnDeleteTrap(object sender, RoutedEventArgs e)
    {
        if (TrapList.SelectedItem is not TrapRow { Trap.Own: true } row) return;
        if (MessageBox.Show($"Eigene Falle „{row.Name}“ löschen?", "Schachtrainer", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;
        _ownTraps.Remove(row.Trap);
        Traps.SaveOwn(App.OwnTrapsPath, _ownTraps);
        RefreshMenu();
    }

    private void RefreshStats()
    {
        StatsPanel.Children.Clear();
        var muted = (Brush)FindResource("Muted");
        int traps = AllTraps.Count();
        int solvedTraps = AllTraps.Count(t => _progress.SolvedTraps.Contains(t.Id));
        AddLine($"Taktik-Wertung: {_progress.PuzzleRating}  ({_progress.PuzzlesPlayed} Rätsel gespielt)", 15, FontWeights.SemiBold);
        AddLine($"Fallen-Wertung: {_progress.TrapRating}  ({solvedTraps} von {traps} Fallen ohne Hilfe gelöst)", 15, FontWeights.SemiBold);
        AddLine($"Fehler zum Wiederholen: {_progress.Mistakes.Count}, davon fällig: {_progress.DueMistakes(DateTime.UtcNow).Count()}", 14, FontWeights.Normal);
        AddLine("Themen", 18, FontWeights.SemiBold).Margin = new Thickness(0, 18, 0, 8);
        var themes = _progress.Themes.Where(t => t.Value.Tried > 0).OrderByDescending(t => t.Value.Tried).ToList();
        if (themes.Count == 0) AddLine("Noch keine Rätsel gelöst.", 14, FontWeights.Normal).Foreground = muted;
        foreach (var (key, score) in themes)
        {
            var row = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(70) });
            var name = new TextBlock { Text = ThemeNames.Display(key), TextTrimming = TextTrimming.CharacterEllipsis };
            var bar = new Border { Background = new SolidColorBrush(Color.FromRgb(0x45, 0x42, 0x3E)), CornerRadius = new CornerRadius(3), Height = 8, VerticalAlignment = VerticalAlignment.Center };
            bar.Child = new Border { Background = PercentBrush(score), CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left, Width = 110 * score.Percent / 100.0 };
            var text = new TextBlock { Text = $"{score.Solved}/{score.Tried}", Foreground = muted, TextAlignment = TextAlignment.Right };
            Grid.SetColumn(bar, 1);
            Grid.SetColumn(text, 2);
            row.Children.Add(name);
            row.Children.Add(bar);
            row.Children.Add(text);
            StatsPanel.Children.Add(row);
        }

        TextBlock AddLine(string text, double size, FontWeight weight)
        {
            var block = new TextBlock { Text = text, FontSize = size, FontWeight = weight, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) };
            StatsPanel.Children.Add(block);
            return block;
        }
    }

    #endregion
}
