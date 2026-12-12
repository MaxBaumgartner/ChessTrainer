using ChessTrainer.Core.Chess;

namespace ChessTrainer.Core.Training;

public enum MoveVerdict { Correct, Solved, Wrong, NotYourTurn, Illegal }

/// <summary>How much help was used, which lowers what a solve is worth.</summary>
public enum HelpLevel { None = 0, PieceHint = 1, MoveHint = 2, Solution = 3 }

/// <summary>
/// One attempt at a puzzle: plays the opponent's moves, checks the solver's, gives hints. A wrong move ends the
/// attempt as failed but the solver may keep trying to finish the line (it no longer counts). On the last move any
/// checkmate counts, as on Lichess.
/// </summary>
public sealed class PuzzleSession
{
    private readonly IReadOnlyList<Move> _line;
    private int _next;

    public Puzzle Puzzle { get; }
    public Position Position { get; private set; }
    public PieceColor SolverColor { get; }
    /// <summary>The move that was just played (for highlighting), or null at the very start.</summary>
    public Move? LastMove { get; private set; }
    public bool Failed { get; private set; }
    public bool Finished { get; private set; }
    public HelpLevel Help { get; private set; }
    /// <summary>The moves played so far, in SAN, for the move list.</summary>
    public List<string> PlayedSan { get; } = [];

    public PuzzleSession(Puzzle puzzle)
    {
        Puzzle = puzzle;
        _line = puzzle.ParsedMoves;
        Position = Position.FromFen(puzzle.Fen);
        SolverColor = puzzle.SolverColor;
        if (_line.Count < 2) throw new ArgumentException("A puzzle needs the opponent's move and at least one answer.", nameof(puzzle));
    }

    /// <summary>Plays the opponent's first move: call once after showing the start position.</summary>
    public void Begin()
    {
        if (_next == 0) PlayOpponent();
    }

    public bool IsSolversTurn => !Finished && _next > 0 && _next < _line.Count && Position.SideToMove == SolverColor;

    /// <summary>The expected move, for hints and the solution.</summary>
    public Move? ExpectedMove => _next < _line.Count ? _line[_next] : null;

    /// <summary>How the score counts: 1 clean, less with help, 0 when failed.</summary>
    public double Score => Failed || Help == HelpLevel.Solution ? 0 : Help switch
    {
        HelpLevel.PieceHint => 0.5, HelpLevel.MoveHint => 0.25, _ => 1
    };

    public MoveVerdict TryMove(Move move)
    {
        if (!IsSolversTurn) return MoveVerdict.NotYourTurn;
        if (!Position.IsLegal(move)) return MoveVerdict.Illegal;
        var expected = _line[_next];
        bool lastMove = _next == _line.Count - 1;
        bool matches = move == expected || (lastMove && (Puzzle.Alternatives?.Contains(move.Uci) == true || Position.Play(move).IsCheckmate));
        if (!matches)
        {
            Failed = true;
            return MoveVerdict.Wrong;
        }
        PlayMove(move);
        if (_next >= _line.Count)
        {
            Finished = true;
            return MoveVerdict.Solved;
        }
        return MoveVerdict.Correct;
    }

    /// <summary>After a correct move: the opponent's reply. Returns it, or null when there is none.</summary>
    public Move? PlayOpponent()
    {
        if (Finished || _next >= _line.Count || Position.SideToMove == SolverColor && _next > 0) return null;
        var move = _line[_next];
        PlayMove(move);
        if (_next >= _line.Count) Finished = true;
        return move;
    }

    /// <summary>First hint: the square of the piece to move.</summary>
    public int? HintPiece()
    {
        if (!IsSolversTurn) return null;
        if (Help < HelpLevel.PieceHint) Help = HelpLevel.PieceHint;
        return _line[_next].From;
    }

    /// <summary>Second hint: the whole move.</summary>
    public Move? HintMove()
    {
        if (!IsSolversTurn) return null;
        if (Help < HelpLevel.MoveHint) Help = HelpLevel.MoveHint;
        return _line[_next];
    }

    /// <summary>Plays the solver's expected move for them (solution shown): the attempt no longer counts.</summary>
    public Move? PlaySolutionMove()
    {
        if (!IsSolversTurn) return null;
        Help = HelpLevel.Solution;
        var move = _line[_next];
        PlayMove(move);
        if (_next >= _line.Count) Finished = true;
        return move;
    }

    private void PlayMove(Move move)
    {
        PlayedSan.Add(San.ToSan(Position, move));
        Position = Position.Play(move);
        LastMove = move;
        _next++;
    }
}
