using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using ChessTrainer.Core.Chess;

namespace ChessTrainer.Core.Games;

/// <summary>A finished game as it is kept on disk: players, result and the moves in SAN.</summary>
public sealed record PlayedGame(
    string Id, string Url, string White, string Black, int WhiteRating, int BlackRating,
    string WhiteResult, string BlackResult, DateTime EndUtc, string TimeClass, string Opening, string Moves)
{
    public bool IsWhite(string user) => string.Equals(White, user, StringComparison.OrdinalIgnoreCase);

    /// <summary>1 won, 0.5 drawn, 0 lost, from the user's side.</summary>
    public double ScoreFor(string user)
    {
        string mine = IsWhite(user) ? WhiteResult : BlackResult, other = IsWhite(user) ? BlackResult : WhiteResult;
        return mine == "win" ? 1 : other == "win" ? 0 : 0.5;
    }
}

/// <summary>The games of one player: which months are in, and the games, newest first.</summary>
public sealed class GameLibrary
{
    public string User { get; set; } = "";
    /// <summary>Months with games on chess.com ("2026/12"), oldest first.</summary>
    public List<string> Months { get; set; } = [];
    public HashSet<string> LoadedMonths { get; set; } = new(StringComparer.Ordinal);
    public List<PlayedGame> Games { get; set; } = [];

    [JsonIgnore] public bool HasOlder => Months.Any(m => !LoadedMonths.Contains(m));

    public void Add(string month, IEnumerable<PlayedGame> games)
    {
        var known = Games.Select(g => g.Id).ToHashSet(StringComparer.Ordinal);
        Games.AddRange(games.Where(g => known.Add(g.Id)));
        Games = Games.OrderByDescending(g => g.EndUtc).ToList();
        LoadedMonths.Add(month);
    }
}

/// <summary>Reads a player's finished games from chess.com's public, read-only API: no login, only the user name.</summary>
public sealed partial class ChessComClient(HttpClient http)
{
    [GeneratedRegex("^[A-Za-z0-9_-]{2,30}$")] private static partial Regex UserName();
    [GeneratedRegex("^[0-9]{4}/[0-9]{2}$")] private static partial Regex Month();
    [GeneratedRegex(@"\{[^}]*\}|\([^)]*\)|\$\d+")] private static partial Regex Extras();

    public static bool IsValidUser(string user) => UserName().IsMatch(user);

    /// <summary>Fetches the list of months and the newest ones: the first time that many, later whatever is new.</summary>
    public async Task UpdateAsync(GameLibrary library, int months, CancellationToken cancel = default)
    {
        using var json = await GetAsync($"player/{library.User.ToLowerInvariant()}/games/archives", cancel);
        library.Months = json.RootElement.GetProperty("archives").EnumerateArray()
            .Select(a => string.Join('/', a.GetString()!.Split('/')[^2..])).Where(m => Month().IsMatch(m)).ToList();
        // The newest month in the library may have got more games since: fetch from there on again.
        string? newest = library.LoadedMonths.Max(StringComparer.Ordinal);
        var wanted = newest == null
            ? library.Months.TakeLast(months)
            : library.Months.Where(m => string.CompareOrdinal(m, newest) >= 0);
        foreach (string month in wanted.Reverse().ToList()) await LoadMonthAsync(library, month, cancel);
    }

    /// <summary>Fetches the next older months.</summary>
    public async Task LoadOlderAsync(GameLibrary library, int months, CancellationToken cancel = default)
    {
        foreach (string month in library.Months.Where(m => !library.LoadedMonths.Contains(m)).Reverse().Take(months).ToList())
            await LoadMonthAsync(library, month, cancel);
    }

    private async Task LoadMonthAsync(GameLibrary library, string month, CancellationToken cancel)
    {
        using var json = await GetAsync($"player/{library.User.ToLowerInvariant()}/games/{month}", cancel);
        library.Add(month, ParseMonth(json.RootElement));
    }

    private async Task<JsonDocument> GetAsync(string path, CancellationToken cancel)
    {
        using var response = await http.GetAsync("https://api.chess.com/pub/" + path, cancel);
        if (response.StatusCode == HttpStatusCode.NotFound)
            throw new InvalidOperationException("Diesen Benutzer gibt es auf chess.com nicht.");
        if (response.StatusCode == HttpStatusCode.TooManyRequests)
            throw new InvalidOperationException("Chess.com ist gerade überlastet. Versuch es in einer Minute nochmal.");
        response.EnsureSuccessStatusCode();
        await using var body = await response.Content.ReadAsStreamAsync(cancel);
        return await JsonDocument.ParseAsync(body, cancellationToken: cancel);
    }

    /// <summary>The standard-chess games of a month's answer (variants and odd start positions are left out).</summary>
    public static List<PlayedGame> ParseMonth(JsonElement root)
    {
        var games = new List<PlayedGame>();
        foreach (var g in root.GetProperty("games").EnumerateArray())
        {
            string pgn = Text(g, "pgn"), setup = Text(g, "initial_setup"), url = Text(g, "url");
            if (Text(g, "rules") != "chess" || setup.Length > 0 && setup != Position.StartFen) continue;
            if (!Guid.TryParse(Text(g, "uuid"), out var id)) continue; // also names the analysis file
            string moves = CleanMoves(pgn);
            if (moves.Length == 0) continue;
            var white = g.GetProperty("white");
            var black = g.GetProperty("black");
            long end = g.TryGetProperty("end_time", out var time) ? time.GetInt64() : 0;
            games.Add(new PlayedGame(id.ToString(), url.StartsWith("https://www.chess.com/", StringComparison.Ordinal) ? url : "",
                Text(white, "username"), Text(black, "username"), Number(white, "rating"), Number(black, "rating"),
                Text(white, "result"), Text(black, "result"), DateTimeOffset.FromUnixTimeSeconds(end).UtcDateTime,
                Text(g, "time_class"), OpeningName(Header(pgn, "ECOUrl")), moves));
        }
        return games;

        static string Text(JsonElement e, string name) =>
            e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
        static int Number(JsonElement e, string name) =>
            e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int n) ? n : 0;
    }

    /// <summary>The bare SAN moves of a PGN: no headers, clocks, comments or result.</summary>
    public static string CleanMoves(string pgn)
    {
        var lines = pgn.Split('\n').Where(l => !l.TrimStart().StartsWith('['));
        return string.Join(' ', San.Tokens(Extras().Replace(string.Join(' ', lines), " ")));
    }

    private static string Header(string pgn, string name)
    {
        string start = $"[{name} \"";
        int from = pgn.IndexOf(start, StringComparison.Ordinal);
        if (from < 0) return "";
        from += start.Length;
        int to = pgn.IndexOf('"', from);
        return to < 0 ? "" : pgn[from..to];
    }

    /// <summary>".../openings/Owens-Defense...3.Bd3-Nf6" → "Owens Defense".</summary>
    private static string OpeningName(string url)
    {
        int at = url.LastIndexOf("/openings/", StringComparison.Ordinal);
        if (at < 0) return "";
        string name = url[(at + 10)..].Split("...")[0];
        return string.Join(' ', name.Split('-').TakeWhile(w => w.Length > 0 && !char.IsDigit(w[0])));
    }
}

/// <summary>Where games and analyses lie on disk: "&lt;user&gt;.json" and "analyse/&lt;game&gt;.json" in one folder.</summary>
public sealed class GameStore(string folder)
{
    private string LibraryPath(string user) => Path.Combine(folder, user.ToLowerInvariant() + ".json");
    private string AnalysisPath(string id) => Path.Combine(folder, "analyse", id + ".json");

    public GameLibrary LoadLibrary(string user)
    {
        if (!ChessComClient.IsValidUser(user)) throw new ArgumentException("Invalid user name.", nameof(user));
        return Read<GameLibrary>(LibraryPath(user)) ?? new GameLibrary { User = user };
    }

    public void SaveLibrary(GameLibrary library) => Write(LibraryPath(library.User), library);

    public GameAnalysis? LoadAnalysis(string id) =>
        Read<GameAnalysis>(AnalysisPath(id)) is { Version: GameAnalysis.CurrentVersion } analysis ? analysis : null;

    public void SaveAnalysis(string id, GameAnalysis analysis) => Write(AnalysisPath(id), analysis);

    private static T? Read<T>(string path) where T : class
    {
        // Only copies: a broken file is fetched or worked out again.
        try { return File.Exists(path) ? JsonSerializer.Deserialize<T>(File.ReadAllText(path)) : null; }
        catch (Exception ex) when (ex is JsonException or IOException) { return null; }
    }

    private static void Write<T>(string path, T value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(value));
        File.Move(temp, path, overwrite: true);
    }
}
