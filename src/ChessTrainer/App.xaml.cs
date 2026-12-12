using System.IO;
using System.Windows;

namespace ChessTrainer;

public partial class App : Application
{
    /// <summary>Everything the app stores lives here: progress, own traps, the puzzle file.</summary>
    public static string DataDir { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ChessTrainer");

    public static string ProgressPath => Path.Combine(DataDir, "fortschritt.json");
    public static string OwnTrapsPath => Path.Combine(DataDir, "eigene-fallen.json");
    public static string PuzzlePath => Path.Combine(DataDir, "raetsel.bin");
    /// <summary>A development run that only takes a picture.</summary>
    public static bool IsSnapshot { get; private set; }
    /// <summary>The player's chess.com games and their analyses.</summary>
    public static string GamesDir => Path.Combine(DataDir, "partien");
    /// <summary>Stockfish, downloaded on request (GPLv3, not part of this program).</summary>
    public static string EngineDir => Path.Combine(DataDir, "stockfish");

    protected override void OnStartup(StartupEventArgs e)
    {
        bool snapshot = IsSnapshot = e.Args.Length >= 2 && e.Args[0] == "--screenshot";
        DispatcherUnhandledException += (_, args) =>
        {
            try
            {
                Directory.CreateDirectory(DataDir);
                File.AppendAllText(Path.Combine(DataDir, "fehler.log"), $"{DateTime.Now:s} {args.Exception}\n\n");
            }
            catch (IOException) { }
            if (snapshot)
            {
                // A development run never puts windows on the screen: the log says what was wrong.
                args.Handled = true;
                Environment.Exit(3);
            }
            MessageBox.Show("Ein Fehler ist aufgetreten:\n" + args.Exception.Message, "Schachtrainer", MessageBoxButton.OK, MessageBoxImage.Warning);
            args.Handled = true;
        };
        base.OnStartup(e);
        if (!snapshot && !BecomeOnlyInstance())
        {
            Shutdown();
            return;
        }
        var window = new MainWindow();
        MainWindow = window;
        if (snapshot) Snapshot(window, e.Args[1], e.Args.Skip(2).ToArray());
        else window.Show();
    }

    private static Mutex? _instance;

    /// <summary>
    /// Only one Schachtrainer at a time (two would overwrite each other's progress). A second start wakes the first,
    /// which comes to the front, and then quits.
    /// </summary>
    private bool BecomeOnlyInstance()
    {
        _instance = new Mutex(true, @"Local\ChessTrainer.Instance", out bool first);
        var wake = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\ChessTrainer.Show");
        if (!first)
        {
            wake.Set();
            return false;
        }
        var thread = new Thread(() =>
        {
            while (wake.WaitOne())
                Dispatcher.BeginInvoke(() =>
                {
                    if (MainWindow is not { } w) return;
                    if (w.WindowState == WindowState.Minimized) w.WindowState = WindowState.Maximized;
                    w.Show();
                    w.Activate();
                    w.Topmost = true;
                    w.Topmost = false;
                });
        }) { IsBackground = true };
        thread.Start();
        return true;
    }

    /// <summary>
    /// For development: renders the window off-screen into a PNG and quits. Optional actions after the path:
    /// "tab:traps", "tab:stats", "trap:&lt;id&gt;", "editor", "wait:&lt;ms&gt;".
    /// </summary>
    private static async void Snapshot(MainWindow window, string path, string[] actions)
    {
        window.WindowState = WindowState.Normal; // the real window starts maximized; snapshots stay off-screen
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = -30000;
        window.ShowActivated = false;
        window.ShowInTaskbar = false;
        window.Show();
        await Task.Delay(800);
        foreach (string action in actions)
        {
            window.RunSnapshotAction(action);
            await Task.Delay(action.StartsWith("wait:") ? int.Parse(action[5..]) : 300);
        }
        var content = (FrameworkElement)window.Content;
        var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(window);
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(
            (int)(content.ActualWidth * dpi.DpiScaleX), (int)(content.ActualHeight * dpi.DpiScaleY),
            dpi.PixelsPerInchX, dpi.PixelsPerInchY, System.Windows.Media.PixelFormats.Pbgra32);
        var visual = new System.Windows.Media.DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle((System.Windows.Media.Brush)window.Background, null, new Rect(0, 0, content.ActualWidth, content.ActualHeight));
            dc.DrawRectangle(new System.Windows.Media.VisualBrush(content), null, new Rect(0, 0, content.ActualWidth, content.ActualHeight));
        }
        bitmap.Render(visual);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using (var file = File.Create(path)) encoder.Save(file);
        window.Close();
    }
}
