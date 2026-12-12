using ChessTrainer.Core.Chess;
using ChessTrainer.Core.Training;

namespace ChessTrainer.Tests;

public class OpeningMistakeTests
{
    // Made-up rows: 4...Nf6?? in an Italian (White punishes), a Dragon and a plain Sicilian (Black punishes), one without opening.
    private const string Csv = """
        PuzzleId,FEN,Moves,Rating,RatingDeviation,Popularity,NbPlays,Themes,GameUrl,OpeningTags
        ital1,r1bqkbnr/pppp1ppp/2n5/4p2Q/2B1P3/8/PPPP1PPP/RNB1K1NR b KQkq - 3 3,g8f6 h5f7,900,75,95,5000,mateIn1 opening,x,Italian_Game Italian_Game_Other
        ital2,r1bqkbnr/pppp1ppp/2n5/4p2Q/2B1P3/8/PPPP1PPP/RNB1K1NR b KQkq - 3 30,g8f6 h5f7,950,75,95,5000,mateIn1,x,Italian_Game
        drag1,rnbqkb1r/pp2pp1p/3p1np1/8/3NP3/2N5/PPP2PPP/R1BQKB1R w KQkq - 0 6,f1b5 c8d7,1300,75,95,5000,opening,x,Sicilian_Defense
        sici1,rnbqkb1r/1p2pppp/p2p1n2/8/3NP3/2N5/PPP2PPP/R1BQKB1R w KQkq - 0 6,e4e5 d6e5,1500,75,95,5000,opening,x,Sicilian_Defense
        none1,4k3/8/8/8/8/8/4R3/4K2r w - - 0 40,e1d2 h1h2,1000,75,95,5000,endgame,x,
        """;

    private static void WithIndex(Action<OpeningMistakes> test)
    {
        string path = Path.Combine(Path.GetTempPath(), "ct-mistakes-" + Guid.NewGuid().ToString("N") + ".bin");
        try
        {
            PuzzleDatabase.Import(new StringReader(Csv), path);
            using var db = PuzzleDatabase.Open(path);
            test(OpeningMistakes.Build(db));
        }
        finally { File.Delete(path); }
    }

    private static Opening Get(string id) => Openings.All.First(o => o.Id == id);

    [Fact]
    public void PuzzlesAreSortedIntoOpeningsByTagColourAndBoard() => WithIndex(mistakes =>
    {
        Assert.Equal(1, mistakes.Count(Get("italienisch"))); // move 30 is no opening any more
        Assert.Equal(0, mistakes.Count(Get("italienisch-schwarz"))); // White punishes there
        Assert.Equal(2, mistakes.Count(Get("sizilianisch")));
        Assert.Equal(1, mistakes.Count(Get("drache")));
        Assert.Equal(0, mistakes.Count(Get("offenes-sizilianisch")));
        Assert.Equal(0, mistakes.Count(Get("benko")));
    });

    [Fact]
    public void PickGivesTheOpeningsColourAndWidensTheRange() => WithIndex(mistakes =>
    {
        var puzzle = mistakes.Pick(Get("drache"), 600, 700);
        Assert.NotNull(puzzle);
        Assert.Equal("drag1", puzzle.Id);
        Assert.Equal(PieceColor.Black, puzzle.SolverColor);
        Assert.Equal(PuzzleSource.Opening, puzzle.Source);
        Assert.Equal("drache", puzzle.Opening);
        Assert.Null(mistakes.Pick(Get("drache"), 600, 700, new HashSet<string> { "drag1" }));
        Assert.Null(mistakes.Pick(Get("benko"), 600, 700));
    });

    [Fact]
    public void MistakesCountForTheTrapRatingAndTheirOpeningOnly() => WithIndex(mistakes =>
    {
        var progress = new Progress();
        int tactics = progress.PuzzleRating, traps = progress.TrapRating;
        progress.Record(mistakes.Pick(Get("drache"), 1300, 1300)!, 1, DateTime.UtcNow);
        Assert.Equal(tactics, progress.PuzzleRating);
        Assert.True(progress.TrapRating > traps);
        Assert.Equal(1, progress.PunishScores["drache"].Solved);
        Assert.Empty(progress.Themes);
        Assert.Empty(progress.SolvedTraps);
    });

    [Fact]
    public void TheOldChoiceStartsBothSeparateChoices()
    {
        var progress = new Progress { ChosenOpenings = ["drache"], DisabledOpeningParts = ["line:drache/jugo", "trap:drache/x"] };
        progress.MigrateOpenings();
        Assert.Equal(["drache"], progress.PunishOpenings!);
        Assert.Equal(["trap:drache/x"], progress.DisabledPunishParts);
        progress.ChosenOpenings.Add("benko");
        progress.MigrateOpenings();
        Assert.Equal(["drache"], progress.PunishOpenings!); // separate from now on
    }
}
