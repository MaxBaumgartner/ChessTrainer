using ChessTrainer.Core.Chess;

namespace ChessTrainer.Tests;

/// <summary>The rules: move counts in well-known test positions (perft), FEN round trips, check, mate and SAN.</summary>
public sealed class ChessRulesTests
{
    private static long Perft(Position position, int depth)
    {
        if (depth == 0) return 1;
        var moves = position.LegalMoves();
        if (depth == 1) return moves.Count;
        long total = 0;
        foreach (var move in moves) total += Perft(position.Play(move), depth - 1);
        return total;
    }

    [Theory]
    [InlineData(Position.StartFen, 1, 20)]
    [InlineData(Position.StartFen, 2, 400)]
    [InlineData(Position.StartFen, 3, 8902)]
    // "Kiwipete": castling, en passant, promotions and pins all at once.
    [InlineData("r3k2r/p1ppqpb1/bn2pnp1/3PN3/1p2P3/2N2Q1p/PPPBBPPP/R3K2R w KQkq - 0 1", 1, 48)]
    [InlineData("r3k2r/p1ppqpb1/bn2pnp1/3PN3/1p2P3/2N2Q1p/PPPBBPPP/R3K2R w KQkq - 0 1", 2, 2039)]
    [InlineData("8/2p5/3p4/KP5r/1R3p1k/8/4P1P1/8 w - - 0 1", 3, 2812)]
    [InlineData("r3k2r/Pppp1ppp/1b3nbN/nP6/BBP1P3/q4N2/Pp1P2PP/R2Q1RK1 w kq - 0 1", 2, 264)]
    [InlineData("rnbq1k1r/pp1Pbppp/2p5/8/2B5/8/PPP1NnPP/RNBQK2R w KQ - 1 8", 2, 1486)]
    public void MoveCountsMatchTheKnownPerftNumbers(string fen, int depth, long expected) =>
        Assert.Equal(expected, Perft(Position.FromFen(fen), depth));

    [Theory]
    [InlineData(Position.StartFen)]
    [InlineData("r3k2r/p1ppqpb1/bn2pnp1/3PN3/1p2P3/2N2Q1p/PPPBBPPP/R3K2R w KQkq - 0 1")]
    [InlineData("8/8/8/3pP3/8/8/8/k6K w - d6 0 3")]
    public void FenRoundTrips(string fen) => Assert.Equal(fen, Position.FromFen(fen).ToFen());

    [Fact]
    public void ScholarsMateIsCheckmate()
    {
        var (_, end) = San.PlayLine(Position.Start, San.Tokens("1. e4 e5 2. Bc4 Nc6 3. Qh5 Nf6 4. Qxf7#"));
        Assert.True(end.IsCheckmate);
        Assert.False(end.IsStalemate);
    }

    [Fact]
    public void StalemateIsNotMate()
    {
        var position = Position.FromFen("7k/5Q2/6K1/8/8/8/8/8 b - - 0 1");
        Assert.True(position.IsStalemate);
        Assert.False(position.IsCheckmate);
    }

    [Theory]
    [InlineData(Position.StartFen, "g1f3", "Nf3")]
    [InlineData("r3k2r/8/8/8/8/8/8/R3K2R w KQkq - 0 1", "e1g1", "O-O")]
    [InlineData("r3k2r/8/8/8/8/8/8/R3K2R w KQkq - 0 1", "e1c1", "O-O-O")]
    [InlineData("8/P7/8/8/8/8/8/k6K w - - 0 1", "a7a8q", "a8=Q+")]
    [InlineData("8/8/8/3pP3/8/8/8/k6K w - d6 0 3", "e5d6", "exd6")]
    // Two knights can reach d2: the file tells them apart.
    [InlineData("4k3/8/8/8/8/5N2/8/1N2K3 w - - 0 1", "b1d2", "Nbd2")]
    // Two rooks on the same file: the rank tells them apart.
    [InlineData("4k3/8/R7/8/8/8/R7/4K3 w - - 0 1", "a2a4", "R2a4")]
    public void MovesAreWrittenInSan(string fen, string uci, string san)
    {
        var position = Position.FromFen(fen);
        var move = Move.ParseUci(uci);
        Assert.Equal(san, San.ToSan(position, move));
        Assert.Equal(move, San.Parse(position, san));
    }

    [Fact]
    public void LooseSanIsStillUnderstood()
    {
        var position = Position.Start;
        Assert.Equal(Move.ParseUci("g1f3"), San.Parse(position, "Ngf3"));
        Assert.Equal(Move.ParseUci("e2e4"), San.Parse(position, "e4!"));
        Assert.Throws<FormatException>(() => San.Parse(position, "e5"));
    }

    [Fact]
    public void CastlingRightsAreLostWhenKingOrRookMoves()
    {
        var position = Position.FromFen("r3k2r/8/8/8/8/8/8/R3K2R w KQkq - 0 1");
        Assert.Equal("Kkq", ToCastling(position.Play(Move.ParseUci("a1a2"))));
        Assert.Equal("kq", ToCastling(position.Play(Move.ParseUci("e1e2"))));
        // Capturing a rook takes the other side's right too.
        Assert.Equal("Qq", ToCastling(position.Play(Move.ParseUci("h1h8"))));

        static string ToCastling(Position p) => p.ToFen().Split(' ')[2];
    }
}
