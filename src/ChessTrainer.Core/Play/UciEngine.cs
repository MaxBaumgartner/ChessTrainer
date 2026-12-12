using System.Diagnostics;
using System.Globalization;
using System.Threading.Channels;
using ChessTrainer.Core.Chess;

namespace ChessTrainer.Core.Play;

/// <summary>One line of the engine's thinking: score from the side to move, and the moves it expects.</summary>
public sealed record EngineLine(int? Centipawns, int? MateIn, IReadOnlyList<string> Pv)
{
    /// <summary>The score in pawns from the side to move, mates as ±100.</summary>
    public double Pawns => MateIn is { } m ? (m > 0 ? 100 - m * 0.01 : -100 - m * 0.01) : (Centipawns ?? 0) / 100.0;
}

public sealed record EngineResult(string BestMove, IReadOnlyList<EngineLine> Lines)
{
    public EngineLine? Best => Lines.Count > 0 ? Lines[0] : null;
}

/// <summary>
/// Talks to a UCI engine (Stockfish) over its standard input and output. One search at a time; the process
/// lives as long as this object.
/// </summary>
public sealed class UciEngine : IAsyncDisposable
{
    private readonly Process _process;
    private readonly Channel<string> _lines = Channel.CreateUnbounded<string>();
    private readonly SemaphoreSlim _busy = new(1, 1);
    private int _multiPv = 1;

    private UciEngine(Process process)
    {
        _process = process;
        // When the engine dies, waiting readers stop instead of hanging.
        process.EnableRaisingEvents = true;
        process.Exited += (_, _) => _lines.Writer.TryComplete(new IOException("Stockfish wurde beendet."));
        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data != null) _lines.Writer.TryWrite(e.Data);
        };
        process.BeginOutputReadLine();
    }

    public static async Task<UciEngine> StartAsync(string path, CancellationToken cancel = default)
    {
        var info = new ProcessStartInfo(path)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = Path.GetDirectoryName(path)!
        };
        var process = Process.Start(info) ?? throw new InvalidOperationException("Die Engine startet nicht.");
        // Thinking in the background must not slow down what else runs on the PC.
        try { process.PriorityClass = ProcessPriorityClass.BelowNormal; }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        var engine = new UciEngine(process);
        try
        {
            await engine.SendAndWaitAsync("uci", "uciok", cancel);
            engine.Send("setoption name Threads value " + Math.Clamp(Environment.ProcessorCount / 2, 1, 4));
            engine.Send("setoption name Hash value 64");
            await engine.SendAndWaitAsync("isready", "readyok", cancel);
            return engine;
        }
        catch
        {
            await engine.DisposeAsync();
            throw;
        }
    }

    private void Send(string command) => _process.StandardInput.WriteLine(command);

    private async Task SendAndWaitAsync(string command, string answer, CancellationToken cancel)
    {
        Send(command);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        while (await _lines.Reader.ReadAsync(timeout.Token) is { } line)
            if (line.StartsWith(answer, StringComparison.Ordinal)) return;
    }

    /// <summary>
    /// Searches the position. <paramref name="limitElo"/> weakens the engine (Stockfish accepts 1320–3190); null is
    /// full strength. <paramref name="multiPv"/> returns that many best lines.
    /// </summary>
    public async Task<EngineResult> SearchAsync(Position position, int? movetimeMs = null, int? depth = null,
        int multiPv = 1, int? limitElo = null, CancellationToken cancel = default)
    {
        await _busy.WaitAsync(cancel);
        try
        {
            if (multiPv != _multiPv)
            {
                Send($"setoption name MultiPV value {multiPv}");
                _multiPv = multiPv;
            }
            Send($"setoption name UCI_LimitStrength value {(limitElo != null ? "true" : "false")}");
            if (limitElo is { } elo) Send($"setoption name UCI_Elo value {Math.Clamp(elo, 1320, 3190)}");
            await SendAndWaitAsync("isready", "readyok", cancel);
            Send("position fen " + position.ToFen());
            Send(depth is { } d ? $"go depth {d}" : $"go movetime {movetimeMs ?? 500}");

            var lines = new SortedDictionary<int, EngineLine>();
            using var registration = cancel.Register(() => Send("stop"));
            while (true)
            {
                string line = await _lines.Reader.ReadAsync(CancellationToken.None);
                if (line.StartsWith("bestmove", StringComparison.Ordinal))
                {
                    string best = line.Split(' ', StringSplitOptions.RemoveEmptyEntries).ElementAtOrDefault(1) ?? "(none)";
                    cancel.ThrowIfCancellationRequested();
                    return new EngineResult(best, lines.Values.ToList());
                }
                if (line.StartsWith("info", StringComparison.Ordinal) && line.Contains(" pv ") && ParseInfo(line) is { } info)
                    lines[info.Index] = info.Line;
            }
        }
        finally
        {
            _busy.Release();
        }
    }

    private static (int Index, EngineLine Line)? ParseInfo(string line)
    {
        var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        int index = 1;
        int? cp = null, mate = null;
        var pv = new List<string>();
        for (int i = 1; i < parts.Length; i++)
        {
            switch (parts[i])
            {
                case "multipv" when i + 1 < parts.Length:
                    index = int.Parse(parts[++i], CultureInfo.InvariantCulture);
                    break;
                case "score" when i + 2 < parts.Length:
                    if (parts[i + 1] == "cp") cp = int.Parse(parts[i + 2], CultureInfo.InvariantCulture);
                    else if (parts[i + 1] == "mate") mate = int.Parse(parts[i + 2], CultureInfo.InvariantCulture);
                    i += 2;
                    break;
                case "pv":
                    pv.AddRange(parts.Skip(i + 1));
                    i = parts.Length;
                    break;
            }
        }
        if (line.Contains(" lowerbound") || line.Contains(" upperbound")) return null;
        return (index, new EngineLine(cp, mate, pv));
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            if (!_process.HasExited)
            {
                Send("quit");
                using var wait = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                try { await _process.WaitForExitAsync(wait.Token); }
                catch (OperationCanceledException) { _process.Kill(); }
            }
        }
        catch (InvalidOperationException) { }
        catch (IOException) { }
        _process.Dispose();
        _busy.Dispose();
    }
}

/// <summary>The computer's levels: the lower ones pick among the best few moves on purpose, the higher ones use Stockfish's own Elo limit.</summary>
public sealed record EngineLevel(int Number, string Name, int ApproxElo, int? LimitElo, int MultiPv, int Margin, int MovetimeMs)
{
    public static IReadOnlyList<EngineLevel> All { get; } =
    [
        new(1, "Anfänger", 500, null, 6, 400, 50),
        new(2, "Gelegenheitsspieler", 800, null, 5, 220, 80),
        new(3, "Vereinsneuling", 1100, null, 4, 120, 120),
        new(4, "Vereinsspieler", 1400, 1400, 1, 0, 300),
        new(5, "Stark", 1700, 1700, 1, 0, 400),
        new(6, "Experte", 2000, 2000, 1, 0, 500),
        new(7, "Meister", 2300, 2300, 1, 0, 700),
        new(8, "Stockfish (voll)", 3500, null, 1, 0, 1000)
    ];

    /// <summary>
    /// The move the computer plays: for the weak levels a random one among the lines that are at most
    /// <see cref="Margin"/> centipawns worse than the best.
    /// </summary>
    public string Choose(EngineResult result, Random random)
    {
        if (MultiPv <= 1 || result.Lines.Count == 0) return result.BestMove;
        var best = result.Lines[0];
        var options = result.Lines.Where(l => l.Pv.Count > 0 && best.Pawns - l.Pawns <= Margin / 100.0).ToList();
        // Never miss a mate in one, never walk into one on purpose.
        if (best.MateIn == 1) return best.Pv[0];
        options.RemoveAll(l => l.MateIn is < 0);
        return options.Count == 0 ? result.BestMove : options[random.Next(options.Count)].Pv[0];
    }
}
