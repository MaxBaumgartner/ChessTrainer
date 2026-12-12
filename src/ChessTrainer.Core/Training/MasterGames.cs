using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using ChessTrainer.Core.Chess;

namespace ChessTrainer.Core.Training;

/// <summary>A famous game whose moves are to be guessed, from the winner's side.</summary>
public sealed class MasterGame
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("title")] public string Title { get; set; } = "";
    [JsonPropertyName("white")] public string White { get; set; } = "";
    [JsonPropertyName("black")] public string Black { get; set; } = "";
    [JsonPropertyName("event")] public string Event { get; set; } = "";
    [JsonPropertyName("side")] public string SideName { get; set; } = "white";
    /// <summary>The first move to guess; what comes before is shown.</summary>
    [JsonPropertyName("from")] public int From { get; set; } = 1;
    [JsonPropertyName("description")] public string Description { get; set; } = "";
    [JsonPropertyName("moves")] public string Moves { get; set; } = "";

    [JsonIgnore] public PieceColor Side => SideName == "black" ? PieceColor.Black : PieceColor.White;
    [JsonIgnore] public IReadOnlyList<Move> Line => field ??= San.PlayLine(Position.Start, San.Tokens(Moves)).Moves;
    /// <summary>Half-moves shown before the first guess.</summary>
    [JsonIgnore] public int FirstPly => (From - 1) * 2 + (Side == PieceColor.Black ? 1 : 0);
    /// <summary>Moves to guess.</summary>
    [JsonIgnore] public int Guesses => (Line.Count - FirstPly + 1) / 2;
}

public static class MasterGames
{
    public static IReadOnlyList<MasterGame> All { get; } = Load();

    private static List<MasterGame> Load()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("ChessTrainer.Core.Data.masters.json")
            ?? throw new InvalidOperationException("masters.json is missing from the assembly.");
        return JsonSerializer.Deserialize<List<MasterGame>>(stream) ?? [];
    }
}

/// <summary>Guessing a master's moves: 3 points at the first try, 1 at the second, then the move is shown.</summary>
public sealed class GuessSession
{
    public const int Full = 3, Second = 1, Tries = 2;

    public MasterGame Game { get; }
    public Position Position { get; private set; } = Position.Start;
    public Move? LastMove { get; private set; }
    public List<string> PlayedSan { get; } = [];
    public int Ply { get; private set; }
    public int Points { get; private set; }
    public int FirstTry { get; private set; }
    /// <summary>Wrong tries at the current move.</summary>
    public int Wrong { get; private set; }
    public bool Finished => Ply >= Game.Line.Count;
    public bool PlayersTurn => !Finished && Position.SideToMove == Game.Side;
    public Move Expected => Game.Line[Ply];
    public int MaxPoints => Game.Guesses * Full;
    public int Percent => MaxPoints == 0 ? 0 : (int)Math.Round(100.0 * Points / MaxPoints);

    public GuessSession(MasterGame game)
    {
        Game = game;
        while (Ply < game.FirstPly) Advance();
    }

    /// <summary>True for the master's move. It is not played yet: call <see cref="Advance"/>.</summary>
    public bool Guess(Move move)
    {
        if (move != Expected)
        {
            Wrong++;
            return false;
        }
        Points += Wrong == 0 ? Full : Wrong < Tries ? Second : 0;
        if (Wrong == 0) FirstTry++;
        return true;
    }

    /// <summary>Plays the next move of the game.</summary>
    public Move Advance()
    {
        var move = Expected;
        PlayedSan.Add(San.ToSan(Position, move));
        Position = Position.Play(move);
        LastMove = move;
        Ply++;
        Wrong = 0;
        return move;
    }
}

/// <summary>A round of learning the names of the squares: every square counts at the first try, missed ones come again.</summary>
public sealed class NotationRound
{
    public const int Squares = 20;
    private readonly List<(int Square, bool Again)> _queue;

    public int Total { get; }
    public int Right { get; private set; }
    public int Asked { get; private set; }
    public bool Finished => _queue.Count == 0;
    public int Current => _queue[0].Square;

    public NotationRound(Random random, int squares = Squares)
    {
        var all = Enumerable.Range(0, 64).ToArray();
        random.Shuffle(all);
        _queue = all.Take(squares).Select(s => (s, false)).ToList();
        Total = _queue.Count;
    }

    /// <summary>Answers the current square and goes on; a missed one comes back three squares later.</summary>
    public bool Answer(int square)
    {
        var (asked, again) = _queue[0];
        _queue.RemoveAt(0);
        bool right = square == asked;
        if (!again)
        {
            Asked++;
            if (right) Right++;
        }
        if (!right) _queue.Insert(Math.Min(3, _queue.Count), (asked, true));
        return right;
    }
}
