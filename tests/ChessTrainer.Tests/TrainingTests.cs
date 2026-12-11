using ChessTrainer.Core.Chess;
using ChessTrainer.Core.Training;

namespace ChessTrainer.Tests;

/// <summary>Traps, puzzle attempts with hints, rating and the mistake list.</summary>
public sealed class TrainingTests
{
    public static TheoryData<string> TrapIds() => [.. Traps.BuiltIn.Select(t => t.Id)];

    [Theory]
    [MemberData(nameof(TrapIds))]
    public void EveryTrapIsLegalAndSolvable(string id)
    {
        var trap = Traps.BuiltIn.Single(t => t.Id == id);
        var puzzle = trap.ToPuzzle();
        Assert.False(string.IsNullOrWhiteSpace(trap.Description));
        // The trap's side makes the last move; a line that ends in "#" really is mate.
        Assert.Equal(0, puzzle.Moves.Count % 2);
        var session = new PuzzleSession(puzzle);
        session.Begin();
        MoveVerdict last = MoveVerdict.Wrong;
        while (!session.Finished)
        {
            last = session.TryMove(session.ExpectedMove!.Value);
            Assert.NotEqual(MoveVerdict.Wrong, last);
            if (!session.Finished) session.PlayOpponent();
        }
        Assert.Equal(MoveVerdict.Solved, last);
        Assert.Equal(1, session.Score);
        if (trap.Solution.TrimEnd().EndsWith('#')) Assert.True(session.Position.IsCheckmate);
    }

    [Fact]
    public void TrapIdsAreUnique() =>
        Assert.Equal(Traps.BuiltIn.Count, Traps.BuiltIn.Select(t => t.Id).Distinct().Count());

    private static Puzzle MateInTwo() =>
        // Lichess form: Black's 1...Nf6?? is given first, then White mates.
        new("t1", "r1bqkbnr/pppp1ppp/2n5/4p2Q/2B1P3/8/PPPP1PPP/RNB1K1NR b KQkq - 3 3", ["g8f6", "h5f7"], 600, ["mateIn1", "opening"]);

    [Fact]
    public void AWrongMoveFailsAndHintsLowerTheScore()
    {
        var session = new PuzzleSession(MateInTwo());
        session.Begin();
        Assert.Equal(PieceColor.White, session.SolverColor);
        Assert.True(session.IsSolversTurn);
        Assert.Equal(Square.Parse("h5"), session.HintPiece());
        Assert.Equal(0.5, session.Score);
        Assert.Equal(MoveVerdict.Wrong, session.TryMove(Move.ParseUci("h5h7")));
        Assert.Equal(0, session.Score);
        Assert.Equal(MoveVerdict.Solved, session.TryMove(Move.ParseUci("h5f7")));
        Assert.Equal(new[] { "Nf6", "Qxf7#" }, session.PlayedSan);
    }

    [Fact]
    public void AnyMateCountsOnTheLastMove()
    {
        // Two different mates: the queen from h5 or from d1... here Qxf7# and nothing else, so build one with two.
        var puzzle = new Puzzle("t2", "6k1/5ppp/8/8/8/8/5PPP/R2R2K1 b - - 0 1", ["g8h8", "d1d8"], 800, ["backRankMate"]);
        var session = new PuzzleSession(puzzle);
        session.Begin();
        Assert.Equal(MoveVerdict.Solved, session.TryMove(Move.ParseUci("a1a8")));
        Assert.Equal(1, session.Score);
    }

    [Fact]
    public void RatingRisesForCleanSolvesAndFallsForMistakes()
    {
        var progress = new Progress();
        var now = new DateTime(2026, 12, 11, 12, 0, 0, DateTimeKind.Utc);
        var puzzle = MateInTwo() with { Rating = 1200 };
        int up = progress.Record(puzzle, 1, now);
        Assert.Equal(20, up); // 40 × (1 − 0.5) while fewer than 30 puzzles are played
        int withHint = Progress.EloChange(1200, 1200, 0.5, 40);
        Assert.Equal(0, withHint);
        int down = progress.Record(puzzle, 0, now);
        Assert.True(down < 0);
        Assert.Equal(2, progress.Themes["mateIn1"].Tried);
        Assert.Equal(50, progress.Themes["mateIn1"].Percent);
    }

    [Fact]
    public void MistakesComeBackAndLeaveAfterFiveCleanSolves()
    {
        var progress = new Progress();
        var now = new DateTime(2026, 12, 11, 12, 0, 0, DateTimeKind.Utc);
        var puzzle = MateInTwo();
        progress.Record(puzzle, 0.25, now);
        Assert.Empty(progress.DueMistakes(now));
        Assert.Single(progress.DueMistakes(now.AddDays(1)));
        for (int i = 0; i < 5; i++) progress.Record(puzzle, 1, now.AddDays(40 * (i + 1)));
        Assert.Empty(progress.Mistakes);
    }

    [Fact]
    public void ProgressSurvivesSavingAndLoading()
    {
        string path = Path.Combine(Path.GetTempPath(), $"chess-progress-{Guid.NewGuid():N}.json");
        try
        {
            var progress = new Progress();
            progress.Record(MateInTwo(), 0, DateTime.UtcNow);
            progress.Save(path);
            var loaded = Progress.Load(path);
            Assert.Equal(progress.PuzzleRating, loaded.PuzzleRating);
            Assert.Equal(new[] { "g8f6", "h5f7" }, Assert.Single(loaded.Mistakes).Puzzle!.Moves);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void OwnTrapsAreBuiltFromAPlayedLine()
    {
        var trap = Traps.FromPlayedLine("Test", "Italienisch", "", ["e4", "e5", "Bc4", "Nc6", "Qh5", "Nf6", "Qxf7#"], 5);
        Assert.Equal("e4 e5 Bc4 Nc6 Qh5", trap.Setup);
        Assert.Equal("Nf6", trap.Blunder);
        Assert.Equal(PuzzleSource.OwnTrap, trap.ToPuzzle().Source);
        // The answer must come from the side that sets the trap.
        Assert.Throws<ArgumentException>(() => Traps.FromPlayedLine("x", "", "", ["e4", "e5", "Bc4", "Nc6"], 3));
    }
}

/// <summary>The compact puzzle file: import from the Lichess CSV, filter, sort, search by rating and theme.</summary>
public sealed class PuzzleDatabaseTests
{
    /// <summary>Looser than the default so the small sample keeps its popular rows.</summary>
    private static readonly PuzzleDatabase.ImportFilter TestFilter = new(MinPopularity: 80, MinPlays: 300, MaxDeviation: 90);

    private const string Csv = """
        PuzzleId,FEN,Moves,Rating,RatingDeviation,Popularity,NbPlays,Themes,GameUrl,OpeningTags
        00001,r1bqkbnr/pppp1ppp/2n5/4p2Q/2B1P3/8/PPPP1PPP/RNB1K1NR b KQkq - 3 3,g8f6 h5f7,700,75,95,900,mate mateIn1 opening short,https://lichess.org/x,Italian_Game Italian_Game_Other
        00002,6k1/5ppp/8/8/8/8/5PPP/R2R2K1 b - - 0 1,g8h8 d1d8,1500,75,90,1000,backRankMate mate mateIn1 endgame,https://lichess.org/y,
        00003,6k1/5ppp/8/8/8/8/5PPP/R2R2K1 b - - 0 1,g8h8 d1d8,1100,75,10,1000,fork,https://lichess.org/z,
        00004,6k1/5ppp/8/8/8/8/5PPP/R2R2K1 b - - 0 1,g8h8 d1d8,1200,75,99,5000,fork middlegame,https://lichess.org/w,
        """;

    [Fact]
    public void ImportKeepsGoodPuzzlesAndFindsThemByRatingAndTheme()
    {
        string path = Path.Combine(Path.GetTempPath(), $"chess-db-{Guid.NewGuid():N}.bin");
        try
        {
            int kept = PuzzleDatabase.Import(new StringReader(Csv), path, TestFilter);
            Assert.Equal(3, kept); // 00003 is unpopular
            using var db = PuzzleDatabase.Open(path);
            Assert.Equal(3, db.Count);
            var fork = db.Random(1000, 1300, db.Mask(["fork"]));
            Assert.Equal("00004", fork!.Id);
            Assert.Contains("middlegame", fork.Themes);
            Assert.Null(db.Random(1000, 1300, db.Mask(["fork"]), new HashSet<string> { "00004" }));
            var any = db.Random(600, 800, default);
            Assert.Equal(("00001", "Italian_Game"), (any!.Id, any.Opening));
            Assert.Equal(new[] { "g8f6", "h5f7" }, any.Moves);
            Assert.Equal("00002", db.ById("00002")!.Id);
            Assert.Equal(1, db.CountWith(db.ThemeNames.ToList().IndexOf("backRankMate"), 0, 3000));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void ImportReadsTheZstdPackedFile()
    {
        string path = Path.Combine(Path.GetTempPath(), $"chess-db-{Guid.NewGuid():N}.bin");
        try
        {
            var packed = new MemoryStream();
            using (var zstd = new ZstdSharp.CompressionStream(packed, leaveOpen: true))
            using (var writer = new StreamWriter(zstd))
                writer.Write(Csv);
            packed.Position = 0;
            long seen = 0;
            using var counting = new CountingStream(packed, n => seen = n);
            Assert.Equal(3, PuzzleDatabase.ImportCompressed(counting, path, TestFilter));
            Assert.Equal(packed.Length, seen);
        }
        finally { File.Delete(path); }
    }
}
