using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using ChessTrainer.Core.Chess;

namespace ChessTrainer.Core.Training;

/// <summary>
/// An opening to learn: one main line in SAN from the starting position. The learner plays <see cref="Side"/>, the
/// app plays the other side. The line does not have to win anything; it is the usual theory.
/// </summary>
public sealed class Opening
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    /// <summary>"Weiß", "Schwarz gegen 1.e4" or "Schwarz gegen 1.d4".</summary>
    [JsonPropertyName("group")] public string Group { get; set; } = "";
    [JsonPropertyName("side")] public string SideName { get; set; } = "white";
    [JsonPropertyName("moves")] public string Moves { get; set; } = "";
    [JsonPropertyName("description")] public string Description { get; set; } = "";

    [JsonIgnore] public PieceColor Side => SideName == "black" ? PieceColor.Black : PieceColor.White;

    [JsonIgnore] public IReadOnlyList<Move> Line => San.PlayLine(Position.Start, San.Tokens(Moves)).Moves;

    [JsonIgnore] public Position End => San.PlayLine(Position.Start, San.Tokens(Moves)).End;

    /// <summary>The first two moves (e.g. "e4 e5"): traps that start the same way belong to this opening.</summary>
    [JsonIgnore] public IReadOnlyList<string> Start => San.Tokens(Moves).Take(2).ToList();

    /// <summary>Whether a trap starts with the same two moves as this opening.</summary>
    public bool Contains(TrapDefinition trap)
    {
        var trapMoves = San.Tokens(trap.Setup + " " + trap.Blunder).Take(2).ToList();
        return trapMoves.SequenceEqual(Start);
    }
}

public static class Openings
{
    /// <summary>Clean runs after which an opening counts as learned.</summary>
    public const int LearnedAfter = 3;

    public static IReadOnlyList<Opening> All { get; } = Load();

    public static IReadOnlyList<string> Groups { get; } = ["Weiß", "Schwarz gegen 1.e4", "Schwarz gegen 1.d4"];

    private static List<Opening> Load()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("ChessTrainer.Core.Data.openings.json")
            ?? throw new InvalidOperationException("openings.json is missing from the assembly.");
        return JsonSerializer.Deserialize<List<Opening>>(stream) ?? [];
    }
}

public enum OpeningVerdict { Correct, Finished, Wrong, NotYourTurn, Illegal }

/// <summary>
/// One run through an opening: the app plays the other side's moves, the learner must find theirs. A wrong move is not
/// played; the learner is shown the right one and tries again, but the run is no longer clean.
/// </summary>
public sealed class OpeningSession
{
    private readonly IReadOnlyList<Move> _line;
    private int _next;

    public Opening Opening { get; }
    public Position Position { get; private set; } = Position.Start;
    public Move? LastMove { get; private set; }
    public List<string> PlayedSan { get; } = [];
    public int Mistakes { get; private set; }
    public int Hints { get; private set; }
    public bool Finished => _next >= _line.Count;
    public bool Clean => Mistakes == 0 && Hints == 0;
    public int Count => _line.Count;
    public int Played => _next;

    public OpeningSession(Opening opening)
    {
        Opening = opening;
        _line = opening.Line;
    }

    public bool IsLearnersTurn => !Finished && Position.SideToMove == Opening.Side;

    public Move? ExpectedMove => Finished ? null : _line[_next];

    /// <summary>Plays the other side's move if it is their turn; returns it, or null.</summary>
    public Move? PlayOpponent()
    {
        if (Finished || IsLearnersTurn) return null;
        var move = _line[_next];
        Play(move);
        return move;
    }

    public OpeningVerdict TryMove(Move move)
    {
        if (!IsLearnersTurn) return OpeningVerdict.NotYourTurn;
        if (!Position.IsLegal(move)) return OpeningVerdict.Illegal;
        if (move != _line[_next])
        {
            Mistakes++;
            return OpeningVerdict.Wrong;
        }
        Play(move);
        return Finished ? OpeningVerdict.Finished : OpeningVerdict.Correct;
    }

    /// <summary>The learner's next move, as a hint (the run is no longer clean).</summary>
    public Move? Hint()
    {
        if (!IsLearnersTurn) return null;
        Hints++;
        return _line[_next];
    }

    private void Play(Move move)
    {
        PlayedSan.Add(San.ToSan(Position, move));
        Position = Position.Play(move);
        LastMove = move;
        _next++;
    }
}
