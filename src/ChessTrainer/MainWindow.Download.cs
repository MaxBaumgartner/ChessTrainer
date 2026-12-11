using System.IO;
using System.Net.Http;
using System.Windows;
using ChessTrainer.Core.Training;

namespace ChessTrainer;

/// <summary>Fetches the Lichess puzzles once: download, unpack and sort in one pass, no CSV on disk.</summary>
public partial class MainWindow
{
    private CancellationTokenSource? _download;

    private async void OnDownloadPuzzles(object sender, RoutedEventArgs e)
    {
        if (_download != null) return;
        _download = new CancellationTokenSource();
        var cancel = _download.Token;
        Closed += (_, _) => _download?.Cancel();
        DownloadButton.IsEnabled = false;
        DownloadProgress.Visibility = Visibility.Visible;
        NoDatabaseText.Text = "Verbinde mit Lichess …";
        try
        {
            using var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("ChessTrainer/1.0");
            using var response = await http.GetAsync(PuzzleDatabase.LichessUrl, HttpCompletionOption.ResponseHeadersRead, cancel);
            response.EnsureSuccessStatusCode();
            long total = response.Content.Headers.ContentLength ?? 311_000_000;
            await using var body = await response.Content.ReadAsStreamAsync(cancel);
            long lastShown = 0;
            var counting = new CountingStream(body, read =>
            {
                if (read - lastShown < 2_000_000 && read < total) return;
                lastShown = read;
                Dispatcher.BeginInvoke(() =>
                {
                    DownloadProgress.Value = (double)read / total;
                    NoDatabaseText.Text = $"Lade und sortiere Rätsel … {read / 1_000_000} von {total / 1_000_000} MB";
                });
            });
            int kept = await Task.Run(() => PuzzleDatabase.ImportCompressed(counting, App.PuzzlePath, cancel: cancel), cancel);
            NoDatabaseText.Text = $"{kept:N0} Rätsel gespeichert.";
            await OpenDatabaseAsync();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException)
        {
            NoDatabaseText.Text = "Herunterladen hat nicht geklappt: " + ex.Message;
            DownloadButton.IsEnabled = true;
        }
        finally
        {
            DownloadProgress.Visibility = Visibility.Collapsed;
            _download = null;
        }
    }
}
