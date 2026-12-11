using System.Text;

namespace ChessTrainer.Core.Chess;

[Flags]
public enum CastlingRights : byte
{
    None = 0, WhiteKingside = 1, WhiteQueenside = 2, BlackKingside = 4, BlackQueenside = 8,
    All = WhiteKingside | WhiteQueenside | BlackKingside | BlackQueenside
}

/// <summary>
/// A chess position: pieces, side to move, castling rights, en-passant square and move counters. Immutable:
/// <see cref="Play"/> returns the position after a move.
/// </summary>
public sealed class Position
{
    public const string StartFen = "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1";

    private readonly Piece[] _board;

    public PieceColor SideToMove { get; }
    public CastlingRights Castling { get; }
    /// <summary>The square a pawn could capture en passant onto, or -1.</summary>
    public int EnPassant { get; }
    public int HalfmoveClock { get; }
    public int FullmoveNumber { get; }

    private Position(Piece[] board, PieceColor side, CastlingRights castling, int enPassant, int halfmove, int fullmove)
    {
        _board = board;
        SideToMove = side;
        Castling = castling;
        EnPassant = enPassant;
        HalfmoveClock = halfmove;
        FullmoveNumber = fullmove;
    }

    public static Position Start { get; } = FromFen(StartFen);

    public Piece this[int square] => _board[square];

    #region FEN

    public static Position FromFen(string fen)
    {
        var parts = fen.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 4) throw new FormatException("A FEN needs at least four fields.");
        var board = new Piece[64];
        Array.Fill(board, Piece.None);
        var ranks = parts[0].Split('/');
        if (ranks.Length != 8) throw new FormatException("A FEN board needs eight ranks.");
        for (int i = 0; i < 8; i++)
        {
            int rank = 7 - i, file = 0;
            foreach (char c in ranks[i])
            {
                if (char.IsDigit(c)) file += c - '0';
                else
                {
                    if (file > 7) throw new FormatException("A FEN rank is too long.");
                    board[Square.Of(file++, rank)] = Piece.FromLetter(c);
                }
            }
            if (file != 8) throw new FormatException("A FEN rank does not have eight squares.");
        }
        var side = parts[1] switch
        {
            "w" => PieceColor.White, "b" => PieceColor.Black,
            _ => throw new FormatException("The side to move must be w or b.")
        };
        var castling = CastlingRights.None;
        if (parts[2] != "-")
            foreach (char c in parts[2])
                castling |= c switch
                {
                    'K' => CastlingRights.WhiteKingside, 'Q' => CastlingRights.WhiteQueenside,
                    'k' => CastlingRights.BlackKingside, 'q' => CastlingRights.BlackQueenside,
                    _ => throw new FormatException($"'{c}' is not a castling right.")
                };
        int ep = parts[3] == "-" ? -1 : Square.Parse(parts[3]);
        int halfmove = parts.Length > 4 ? int.Parse(parts[4]) : 0;
        int fullmove = parts.Length > 5 ? int.Parse(parts[5]) : 1;
        return new Position(board, side, castling, ep, halfmove, fullmove);
    }

    public string ToFen()
    {
        var sb = new StringBuilder();
        for (int rank = 7; rank >= 0; rank--)
        {
            int empty = 0;
            for (int file = 0; file < 8; file++)
            {
                var piece = _board[Square.Of(file, rank)];
                if (piece.IsNone) { empty++; continue; }
                if (empty > 0) { sb.Append(empty); empty = 0; }
                sb.Append(piece.Letter);
            }
            if (empty > 0) sb.Append(empty);
            if (rank > 0) sb.Append('/');
        }
        sb.Append(SideToMove == PieceColor.White ? " w " : " b ");
        if (Castling == CastlingRights.None) sb.Append('-');
        else
        {
            if (Castling.HasFlag(CastlingRights.WhiteKingside)) sb.Append('K');
            if (Castling.HasFlag(CastlingRights.WhiteQueenside)) sb.Append('Q');
            if (Castling.HasFlag(CastlingRights.BlackKingside)) sb.Append('k');
            if (Castling.HasFlag(CastlingRights.BlackQueenside)) sb.Append('q');
        }
        sb.Append(' ').Append(EnPassant < 0 ? "-" : Square.Name(EnPassant));
        sb.Append(' ').Append(HalfmoveClock).Append(' ').Append(FullmoveNumber);
        return sb.ToString();
    }

    public override string ToString() => ToFen();

    #endregion

    #region Attacks

    private static readonly (int df, int dr)[] KnightSteps = [(1, 2), (2, 1), (2, -1), (1, -2), (-1, -2), (-2, -1), (-2, 1), (-1, 2)];
    private static readonly (int df, int dr)[] KingSteps = [(1, 0), (1, 1), (0, 1), (-1, 1), (-1, 0), (-1, -1), (0, -1), (1, -1)];
    private static readonly (int df, int dr)[] RookDirs = [(1, 0), (-1, 0), (0, 1), (0, -1)];
    private static readonly (int df, int dr)[] BishopDirs = [(1, 1), (1, -1), (-1, 1), (-1, -1)];

    /// <summary>Whether any piece of <paramref name="by"/> attacks <paramref name="square"/>.</summary>
    public bool IsAttacked(int square, PieceColor by)
    {
        int f = Square.File(square), r = Square.Rank(square);
        // Pawns attack diagonally forward, so look one rank behind from the attacker's view.
        int pawnRank = by == PieceColor.White ? r - 1 : r + 1;
        foreach (int df in (ReadOnlySpan<int>)[-1, 1])
            if (Square.OnBoard(f + df, pawnRank) && _board[Square.Of(f + df, pawnRank)] == new Piece(PieceType.Pawn, by))
                return true;
        foreach (var (df, dr) in KnightSteps)
            if (Square.OnBoard(f + df, r + dr) && _board[Square.Of(f + df, r + dr)] == new Piece(PieceType.Knight, by))
                return true;
        foreach (var (df, dr) in KingSteps)
            if (Square.OnBoard(f + df, r + dr) && _board[Square.Of(f + df, r + dr)] == new Piece(PieceType.King, by))
                return true;
        if (SlidingAttack(f, r, RookDirs, by, PieceType.Rook)) return true;
        return SlidingAttack(f, r, BishopDirs, by, PieceType.Bishop);
    }

    private bool SlidingAttack(int f, int r, (int df, int dr)[] dirs, PieceColor by, PieceType slider)
    {
        foreach (var (df, dr) in dirs)
        {
            int ff = f + df, rr = r + dr;
            while (Square.OnBoard(ff, rr))
            {
                var piece = _board[Square.Of(ff, rr)];
                if (!piece.IsNone)
                {
                    if (piece.Color == by && (piece.Type == slider || piece.Type == PieceType.Queen)) return true;
                    break;
                }
                ff += df;
                rr += dr;
            }
        }
        return false;
    }

    public int KingSquare(PieceColor color)
    {
        for (int sq = 0; sq < 64; sq++)
            if (_board[sq] == new Piece(PieceType.King, color)) return sq;
        return -1;
    }

    public bool IsCheck
    {
        get
        {
            int king = KingSquare(SideToMove);
            return king >= 0 && IsAttacked(king, SideToMove.Other());
        }
    }

    #endregion

    #region Move generation

    private static readonly PieceType[] Promotions = [PieceType.Queen, PieceType.Rook, PieceType.Bishop, PieceType.Knight];

    /// <summary>Every legal move in this position.</summary>
    public IReadOnlyList<Move> LegalMoves()
    {
        var moves = new List<Move>(48);
        foreach (var move in PseudoLegalMoves())
        {
            var next = Apply(move);
            int king = next.KingSquare(SideToMove);
            if (king >= 0 && !next.IsAttacked(king, SideToMove.Other())) moves.Add(move);
        }
        return moves;
    }

    public bool IsLegal(Move move) => LegalMoves().Contains(move);

    public bool IsCheckmate => IsCheck && LegalMoves().Count == 0;
    public bool IsStalemate => !IsCheck && LegalMoves().Count == 0;

    private IEnumerable<Move> PseudoLegalMoves()
    {
        var us = SideToMove;
        for (int from = 0; from < 64; from++)
        {
            var piece = _board[from];
            if (piece.IsNone || piece.Color != us) continue;
            int f = Square.File(from), r = Square.Rank(from);
            switch (piece.Type)
            {
                case PieceType.Pawn:
                    foreach (var m in PawnMoves(from, f, r, us)) yield return m;
                    break;
                case PieceType.Knight:
                    foreach (var (df, dr) in KnightSteps)
                        if (Square.OnBoard(f + df, r + dr) && CanLandOn(Square.Of(f + df, r + dr), us))
                            yield return new Move(from, Square.Of(f + df, r + dr));
                    break;
                case PieceType.King:
                    foreach (var (df, dr) in KingSteps)
                        if (Square.OnBoard(f + df, r + dr) && CanLandOn(Square.Of(f + df, r + dr), us))
                            yield return new Move(from, Square.Of(f + df, r + dr));
                    foreach (var m in CastlingMoves(us)) yield return m;
                    break;
                default:
                    var dirs = piece.Type switch
                    {
                        PieceType.Rook => RookDirs, PieceType.Bishop => BishopDirs, _ => [.. RookDirs, .. BishopDirs]
                    };
                    foreach (var (df, dr) in dirs)
                    {
                        int ff = f + df, rr = r + dr;
                        while (Square.OnBoard(ff, rr))
                        {
                            int to = Square.Of(ff, rr);
                            var target = _board[to];
                            if (!target.IsNone && target.Color == us) break;
                            yield return new Move(from, to);
                            if (!target.IsNone) break;
                            ff += df;
                            rr += dr;
                        }
                    }
                    break;
            }
        }
    }

    private bool CanLandOn(int square, PieceColor us) => _board[square].IsNone || _board[square].Color != us;

    private IEnumerable<Move> PawnMoves(int from, int f, int r, PieceColor us)
    {
        int dir = us == PieceColor.White ? 1 : -1;
        int startRank = us == PieceColor.White ? 1 : 6, lastRank = us == PieceColor.White ? 7 : 0;
        int oneRank = r + dir;
        if (!Square.OnBoard(f, oneRank)) yield break;
        int one = Square.Of(f, oneRank);
        if (_board[one].IsNone)
        {
            foreach (var m in WithPromotions(from, one, oneRank == lastRank)) yield return m;
            int two = Square.Of(f, r + 2 * dir);
            if (r == startRank && _board[two].IsNone) yield return new Move(from, two);
        }
        foreach (int df in (int[])[-1, 1])
        {
            if (!Square.OnBoard(f + df, oneRank)) continue;
            int to = Square.Of(f + df, oneRank);
            var target = _board[to];
            if ((!target.IsNone && target.Color != us) || to == EnPassant)
                foreach (var m in WithPromotions(from, to, oneRank == lastRank)) yield return m;
        }
    }

    private static IEnumerable<Move> WithPromotions(int from, int to, bool promotes)
    {
        if (!promotes)
        {
            yield return new Move(from, to);
            yield break;
        }
        foreach (var type in Promotions) yield return new Move(from, to, type);
    }

    private IEnumerable<Move> CastlingMoves(PieceColor us)
    {
        int rank = us == PieceColor.White ? 0 : 7;
        int king = Square.Of(4, rank);
        if (_board[king] != new Piece(PieceType.King, us)) yield break;
        var them = us.Other();
        var kingside = us == PieceColor.White ? CastlingRights.WhiteKingside : CastlingRights.BlackKingside;
        var queenside = us == PieceColor.White ? CastlingRights.WhiteQueenside : CastlingRights.BlackQueenside;
        if (Castling.HasFlag(kingside) && _board[Square.Of(7, rank)] == new Piece(PieceType.Rook, us) &&
            _board[Square.Of(5, rank)].IsNone && _board[Square.Of(6, rank)].IsNone &&
            !IsAttacked(king, them) && !IsAttacked(Square.Of(5, rank), them) && !IsAttacked(Square.Of(6, rank), them))
            yield return new Move(king, Square.Of(6, rank));
        if (Castling.HasFlag(queenside) && _board[Square.Of(0, rank)] == new Piece(PieceType.Rook, us) &&
            _board[Square.Of(1, rank)].IsNone && _board[Square.Of(2, rank)].IsNone && _board[Square.Of(3, rank)].IsNone &&
            !IsAttacked(king, them) && !IsAttacked(Square.Of(3, rank), them) && !IsAttacked(Square.Of(2, rank), them))
            yield return new Move(king, Square.Of(2, rank));
    }

    #endregion

    #region Making moves

    /// <summary>The position after a legal move; throws for an illegal one.</summary>
    public Position Play(Move move)
    {
        if (!IsLegal(move)) throw new InvalidOperationException($"{move.Uci} is not legal in {ToFen()}.");
        return Apply(move);
    }

    /// <summary>Whether a move captures (en passant included).</summary>
    public bool IsCapture(Move move) =>
        !_board[move.To].IsNone || (_board[move.From].Type == PieceType.Pawn && move.To == EnPassant && Square.File(move.From) != Square.File(move.To));

    public bool IsCastling(Move move) =>
        _board[move.From].Type == PieceType.King && Math.Abs(Square.File(move.To) - Square.File(move.From)) == 2;

    /// <summary>Makes a pseudo-legal move without checking it.</summary>
    private Position Apply(Move move)
    {
        var board = (Piece[])_board.Clone();
        var piece = board[move.From];
        var us = piece.Color;
        bool capture = !board[move.To].IsNone;
        int ep = -1;

        if (piece.Type == PieceType.Pawn)
        {
            if (move.To == EnPassant && Square.File(move.From) != Square.File(move.To) && board[move.To].IsNone)
            {
                board[Square.Of(Square.File(move.To), Square.Rank(move.From))] = Piece.None;
                capture = true;
            }
            if (Math.Abs(Square.Rank(move.To) - Square.Rank(move.From)) == 2)
                ep = Square.Of(Square.File(move.From), (Square.Rank(move.From) + Square.Rank(move.To)) / 2);
        }
        if (piece.Type == PieceType.King && Math.Abs(Square.File(move.To) - Square.File(move.From)) == 2)
        {
            int rank = Square.Rank(move.From);
            bool kingside = Square.File(move.To) == 6;
            int rookFrom = Square.Of(kingside ? 7 : 0, rank), rookTo = Square.Of(kingside ? 5 : 3, rank);
            board[rookTo] = board[rookFrom];
            board[rookFrom] = Piece.None;
        }

        board[move.To] = move.Promotion != PieceType.None ? new Piece(move.Promotion, us) : piece;
        board[move.From] = Piece.None;

        var castling = Castling & ~(LostRights(move.From) | LostRights(move.To));
        int halfmove = piece.Type == PieceType.Pawn || capture ? 0 : HalfmoveClock + 1;
        int fullmove = us == PieceColor.Black ? FullmoveNumber + 1 : FullmoveNumber;
        return new Position(board, us.Other(), castling, ep, halfmove, fullmove);
    }

    private static CastlingRights LostRights(int square) => square switch
    {
        4 => CastlingRights.WhiteKingside | CastlingRights.WhiteQueenside,
        0 => CastlingRights.WhiteQueenside,
        7 => CastlingRights.WhiteKingside,
        60 => CastlingRights.BlackKingside | CastlingRights.BlackQueenside,
        56 => CastlingRights.BlackQueenside,
        63 => CastlingRights.BlackKingside,
        _ => CastlingRights.None
    };

    #endregion
}
