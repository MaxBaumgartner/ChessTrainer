using System.Text.Json.Serialization;
using ChessTrainer.Core.Chess;

namespace ChessTrainer.Core.Training;

/// <summary>Opening: a Lichess puzzle used as a mistake in one of the player's openings (counts for the trap rating).</summary>
/// <remarks>OwnGame: a blunder from one of the player's own games; it changes no rating, its difficulty is unknown.</remarks>
public enum PuzzleSource { Lichess, Trap, OwnTrap, Opening, OwnGame }

/// <summary>
/// A puzzle as Lichess stores one: <see cref="Fen"/> is the position before the opponent's last move, the first of
/// <see cref="Moves"/> is that move, and the rest alternate between the solver and the opponent. Traps use the same
/// form, with <see cref="Setup"/> holding the opening moves that lead to the start position.
/// </summary>
public sealed record Puzzle(
    string Id,
    string Fen,
    IReadOnlyList<string> Moves,
    int Rating,
    IReadOnlyList<string> Themes,
    PuzzleSource Source = PuzzleSource.Lichess)
{
    /// <summary>For traps: the trap's name, e.g. "Fried Liver"; for opening mistakes: the opening's name.</summary>
    public string? Name { get; init; }
    /// <summary>For traps: what the trap is about, shown after solving.</summary>
    public string? Description { get; init; }
    /// <summary>For traps: the opening, e.g. "Italienisch"; for opening mistakes: the opening's id.</summary>
    public string? Opening { get; init; }

    /// <summary>Other moves that are as good as the last one of <see cref="Moves"/>.</summary>
    public IReadOnlyList<string>? Alternatives { get; init; }

    /// <summary>Counts for the trap rating rather than the tactics rating.</summary>
    [JsonIgnore] public bool IsTrap => Source is PuzzleSource.Trap or PuzzleSource.OwnTrap or PuzzleSource.Opening;

    /// <summary>The solver's colour: the side to move after the opponent's first move.</summary>
    [JsonIgnore] public PieceColor SolverColor => Position.FromFen(Fen).SideToMove.Other();

    [JsonIgnore] public IReadOnlyList<Move> ParsedMoves => Moves.Select(Move.ParseUci).ToList();
}
