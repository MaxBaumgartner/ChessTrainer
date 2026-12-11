using System.IO.Compression;
using System.Runtime.Intrinsics.X86;

namespace ChessTrainer.Core.Play;

/// <summary>
/// Fetches the official Stockfish build for Windows from its GitHub releases (GPLv3) into a folder of its own.
/// Stockfish is not part of this repository; it is downloaded once on the player's request.
/// </summary>
public static class StockfishInstaller
{
    private const string LatestDownload = "https://github.com/official-stockfish/Stockfish/releases/latest/download/";

    public static string ExePath(string folder) => Path.Combine(folder, "stockfish.exe");

    /// <summary>
    /// Build names to try, best first. Since Stockfish 19 there is one "universal" build per platform; the older
    /// per-processor builds stay as a fallback.
    /// </summary>
    public static string[] PreferredBuilds()
    {
        if (System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture == System.Runtime.InteropServices.Architecture.Arm64)
            return ["windows-arm64-universal", "windows-x86-64-universal"];
        var builds = new List<string> { "windows-x86-64-universal" };
        if (Avx2.IsSupported) builds.Add("windows-x86-64-avx2");
        if (Sse41.IsSupported && Popcnt.IsSupported) builds.Add("windows-x86-64-sse41-popcnt");
        builds.Add("windows-x86-64");
        return [.. builds];
    }

    /// <summary>Downloads and unpacks the latest Stockfish; reports the fraction done.</summary>
    public static async Task InstallAsync(string folder, IProgress<double>? progress = null, CancellationToken cancel = default)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(15) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("ChessTrainer/1.0");
        HttpResponseMessage? response = null;
        foreach (string build in PreferredBuilds())
        {
            response = await http.GetAsync($"{LatestDownload}stockfish-{build}.zip", HttpCompletionOption.ResponseHeadersRead, cancel);
            if (response.IsSuccessStatusCode) break;
            response.Dispose();
            response = null;
        }
        if (response == null) throw new InvalidOperationException("Kein passender Stockfish-Download gefunden.");

        Directory.CreateDirectory(folder);
        string zipPath = Path.Combine(folder, "download.zip");
        using (response)
        {
            long total = response.Content.Headers.ContentLength ?? 0;
            await using var body = await response.Content.ReadAsStreamAsync(cancel);
            await using var file = File.Create(zipPath);
            var buffer = new byte[1 << 16];
            long done = 0;
            int read;
            while ((read = await body.ReadAsync(buffer, cancel)) > 0)
            {
                await file.WriteAsync(buffer.AsMemory(0, read), cancel);
                done += read;
                if (total > 0) progress?.Report((double)done / total);
            }
        }

        using (var zip = ZipFile.OpenRead(zipPath))
        {
            var exe = zip.Entries.FirstOrDefault(e => e.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidDataException("Im Stockfish-Archiv ist keine .exe.");
            exe.ExtractToFile(ExePath(folder) + ".tmp", overwrite: true);
            File.Move(ExePath(folder) + ".tmp", ExePath(folder), overwrite: true);
            var license = zip.Entries.FirstOrDefault(e => e.Name.Equals("Copying.txt", StringComparison.OrdinalIgnoreCase));
            license?.ExtractToFile(Path.Combine(folder, "Copying.txt"), overwrite: true);
        }
        File.Delete(zipPath);
    }
}
