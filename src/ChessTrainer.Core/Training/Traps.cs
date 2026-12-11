using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using ChessTrainer.Core.Chess;

namespace ChessTrainer.Core.Training;

/// <summary>
/// An opening trap as written by hand: the opening moves, the opponent's mistake and the punishing line, all in
/// SAN from the starting position. Turned into a <see cref="Puzzle"/> whose start is the position before the mistake.
/// </summary>
public sealed class TrapDefinition
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("opening")] public string Opening { get; set; } = "";
    [JsonPropertyName("rating")] public int Rating { get; set; } = 1000;
    [JsonPropertyName("setup")] public string Setup { get; set; } = "";
    [JsonPropertyName("blunder")] public string Blunder { get; set; } = "";
    [JsonPropertyName("solution")] public string Solution { get; set; } = "";
    [JsonPropertyName("description")] public string Description { get; set; } = "";
    /// <summary>For own traps: where it was made, so the list can show it.</summary>
    [JsonPropertyName("own")] public bool Own { get; set; }

    public Puzzle ToPuzzle()
    {
        var (_, beforeMistake) = San.PlayLine(Position.Start, San.Tokens(Setup));
        var (moves, _) = San.PlayLine(beforeMistake, San.Tokens(Blunder + " " + Solution));
        var themes = new List<string> { "opening" };
        if (Solution.TrimEnd().EndsWith('#')) themes.Add("mate");
        return new Puzzle(Id, beforeMistake.ToFen(), moves.Select(m => m.Uci).ToList(), Rating, themes,
            Own ? PuzzleSource.OwnTrap : PuzzleSource.Trap)
        {
            Name = Name,
            Description = Description,
            Opening = Opening
        };
    }
}

/// <summary>The built-in traps and the player's own ones.</summary>
public static class Traps
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static IReadOnlyList<TrapDefinition> BuiltIn { get; } = LoadBuiltIn();

    private static List<TrapDefinition> LoadBuiltIn()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("ChessTrainer.Core.Data.traps.json")
            ?? throw new InvalidOperationException("traps.json is missing from the assembly.");
        return JsonSerializer.Deserialize<List<TrapDefinition>>(stream, Json) ?? [];
    }

    public static List<TrapDefinition> LoadOwn(string path)
    {
        try
        {
            if (!File.Exists(path)) return [];
            var list = JsonSerializer.Deserialize<List<TrapDefinition>>(File.ReadAllText(path), Json) ?? [];
            foreach (var trap in list) trap.Own = true;
            return list;
        }
        catch (JsonException)
        {
            File.Copy(path, path + ".broken", overwrite: true);
            return [];
        }
    }

    public static void SaveOwn(string path, IEnumerable<TrapDefinition> traps)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(traps.ToList(), Json));
        File.Move(temp, path, overwrite: true);
    }

    /// <summary>
    /// Builds an own trap from moves played on the board: everything before <paramref name="mistakeIndex"/> is the
    /// opening, the move at that index is the opponent's mistake, the rest is the punishment (it must end with the
    /// trap's side moving). Throws when the line does not fit.
    /// </summary>
    public static TrapDefinition FromPlayedLine(string name, string opening, string description, IReadOnlyList<string> sanMoves, int mistakeIndex)
    {
        if (mistakeIndex < 0 || mistakeIndex >= sanMoves.Count - 1)
            throw new ArgumentException("After the mistake at least one answer is needed.");
        if ((sanMoves.Count - mistakeIndex) % 2 != 0)
            throw new ArgumentException("The line must end with a move of the side that sets the trap.");
        var trap = new TrapDefinition
        {
            Id = "own-" + Guid.NewGuid().ToString("N")[..8],
            Name = string.IsNullOrWhiteSpace(name) ? "Eigene Falle" : name.Trim(),
            Opening = opening.Trim(),
            Description = description.Trim(),
            Rating = 1000,
            Setup = string.Join(' ', sanMoves.Take(mistakeIndex)),
            Blunder = sanMoves[mistakeIndex],
            Solution = string.Join(' ', sanMoves.Skip(mistakeIndex + 1)),
            Own = true
        };
        trap.ToPuzzle(); // checks every move
        return trap;
    }
}
