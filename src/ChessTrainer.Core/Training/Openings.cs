using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using ChessTrainer.Core.Chess;

namespace ChessTrainer.Core.Training;

/// <summary>One variation of an opening, in SAN from the starting position; it ends with the learner's move.</summary>
public sealed class OpeningLine
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("moves")] public string Moves { get; set; } = "";

    [JsonIgnore] public IReadOnlyList<Move> Line => field ??= San.PlayLine(Position.Start, San.Tokens(Moves)).Moves;
    [JsonIgnore] public Position End => field ??= San.PlayLine(Position.Start, San.Tokens(Moves)).End;
}

/// <summary>
/// An opening to learn: several variations (usual theory, they do not have to win anything) and the traps that start
/// with its <see cref="Trunk"/>. The learner plays <see cref="Side"/>, the app plays the other side.
/// </summary>
public sealed class Opening
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("side")] public string SideName { get; set; } = "white";
    /// <summary>The moves every trap of this opening starts with.</summary>
    [JsonPropertyName("trunk")] public string Trunk { get; set; } = "";
    [JsonPropertyName("description")] public string Description { get; set; } = "";
    [JsonPropertyName("lines")] public List<OpeningLine> Lines { get; set; } = [];

    [JsonIgnore] public PieceColor Side => SideName == "black" ? PieceColor.Black : PieceColor.White;

    /// <summary>White's first move of the main line, e.g. "e4".</summary>
    [JsonIgnore] public string FirstMove => San.Tokens(Lines[0].Moves).First();

    /// <summary>"Weiß · 1.e4" or "Schwarz gegen 1.d4".</summary>
    [JsonIgnore] public string Group => (Side == PieceColor.White ? "Weiß · 1." : "Schwarz gegen 1.") + FirstMove;

    /// <summary>The position shown for the opening: the end of its first variation.</summary>
    [JsonIgnore] public Position End => Lines[0].End;

    /// <summary>The built-in traps that start with the trunk.</summary>
    [JsonIgnore] public IReadOnlyList<TrapDefinition> Traps => field ??= Training.Traps.BuiltIn.Where(Contains).OrderBy(t => t.Rating).ToList();

    /// <summary>Whether a trap starts with this opening's trunk.</summary>
    public bool Contains(TrapDefinition trap)
    {
        var trunk = San.Tokens(Trunk).ToList();
        var trapMoves = San.Tokens(trap.Setup + " " + trap.Blunder + " " + trap.Solution).Take(trunk.Count).ToList();
        return trunk.Count > 0 && trapMoves.SequenceEqual(trunk);
    }

    public static string LineKey(Opening opening, OpeningLine line) => opening.Id + "/" + line.Id;
    public static string LinePart(Opening opening, OpeningLine line) => "line:" + LineKey(opening, line);
    public static string TrapPart(Opening opening, TrapDefinition trap) => "trap:" + opening.Id + "/" + trap.Id;
}

public static class Openings
{
    /// <summary>Clean runs after which a variation counts as learned.</summary>
    public const int LearnedAfter = 2;

    public static IReadOnlyList<Opening> All { get; } = Load();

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
    public OpeningLine Variation { get; }
    public Position Position { get; private set; } = Position.Start;
    public Move? LastMove { get; private set; }
    public List<string> PlayedSan { get; } = [];
    public int Mistakes { get; private set; }
    public int Hints { get; private set; }
    public bool Finished => _next >= _line.Count;
    public bool Clean => Mistakes == 0 && Hints == 0;
    public int Count => _line.Count;
    public int Played => _next;

    public OpeningSession(Opening opening, OpeningLine variation)
    {
        Opening = opening;
        Variation = variation;
        _line = variation.Line;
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
