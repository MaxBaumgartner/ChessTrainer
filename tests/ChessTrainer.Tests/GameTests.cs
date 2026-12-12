using System.Text.Json;
using ChessTrainer.Core.Chess;
using ChessTrainer.Core.Games;
using ChessTrainer.Core.Training;

namespace ChessTrainer.Tests;

public class GameTests
{
    private static PlayedGame Game(string moves) => new("11111111-2222-3333-4444-555555555555", "", "weiss", "schwarz", 1000, 1100,
        "win", "resigned", new DateTime(2026, 1, 2, 12, 0, 0, DateTimeKind.Utc), "rapid", "", string.Join(' ', San.Tokens(moves)));

    private static PositionEval Eval(int cp, string best = "", int? second = null) => new(cp, null, best, second, null);

    [Fact]
    public void PgnWithClocksAndCommentsGivesBareMoves()
    {
        const string pgn = "[Event \"Live\"]\n[White \"a\"]\n\n1. e4 {[%clk 0:09:58]} 1... e5 {[%clk 0:09:59.1]} 2. Nf3 $1 (2. f4) 2... Nc6 1-0\n";
        Assert.Equal("e4 e5 Nf3 Nc6", ChessComClient.CleanMoves(pgn));
    }

    [Fact]
    public void MonthKeepsStandardGamesOnly()
    {
        static object Row(string rules, string uuid) => new
        {
            url = "https://www.chess.com/game/live/1",
            pgn = "[ECOUrl \"https://www.chess.com/openings/Owens-Defense...3.Bd3-Nf6\"]\n\n1. e4 b6 0-1\n",
            end_time = 1700000000, uuid, rules, time_class = "blitz",
            white = new { rating = 900, result = "resigned", username = "Anna" },
            black = new { rating = 950, result = "win", username = "Ben" }
        };
        var month = new
        {
            games = new[]
            {
                Row("chess", "bdde29fe-0333-11ef-b720-e51fb601000b"), Row("chess960", "bdde29fe-0333-11ef-b720-e51fb601000c"), Row("chess", "../x")
            }
        };
        using var doc = JsonDocument.Parse(JsonSerializer.Serialize(month));
        var game = Assert.Single(ChessComClient.ParseMonth(doc.RootElement));
        Assert.Equal("Owens Defense", game.Opening);
        Assert.Equal("e4 b6", game.Moves);
        Assert.Equal(0, game.ScoreFor("anna"));
        Assert.Equal(1, game.ScoreFor("Ben"));
    }

    [Theory]
    [InlineData("anna-1_x", true)]
    [InlineData("../anna", false)]
    [InlineData("a b", false)]
    [InlineData("", false)]
    public void OnlyRealUserNamesAreAccepted(string user, bool valid) => Assert.Equal(valid, ChessComClient.IsValidUser(user));

    [Fact]
    public void AccuracyIsHighForGoodPlayAndLowForBlunders()
    {
        Assert.True(Winning.GameAccuracy([50, 50, 50, 50, 50, 50, 50], true) > 99);
        Assert.True(Winning.GameAccuracy([50, 10, 50, 10, 50, 10, 50], true) < 30); // White loses 40 % every move
        Assert.Null(Winning.GameAccuracy([50], true));
        Assert.Equal(100, Winning.Percent(null, 3));
        Assert.Equal(0, Winning.Percent(null, -3));
    }

    [Fact]
    public void SacrificeIsSeenButATradeIsNot()
    {
        // Légal's mate: 5.Nxe5 gives up the queen.
        var before = San.PlayLine(Position.Start, San.Tokens("1. e4 e5 2. Nf3 d6 3. Bc4 Bg4 4. Nc3 g6")).End;
        var sacrifice = San.Parse(before, "Nxe5");
        Assert.True(GameReview.IsSacrifice(before, before.Play(sacrifice), sacrifice));
        var quiet = San.Parse(before, "h3");
        Assert.False(GameReview.IsSacrifice(before, before.Play(quiet), quiet));
        // Bishop for knight is a trade.
        var spanish = San.PlayLine(Position.Start, San.Tokens("1. e4 e5 2. Nf3 Nc6 3. Bb5 a6")).End;
        var trade = San.Parse(spanish, "Bxc6");
        Assert.False(GameReview.IsSacrifice(spanish, spanish.Play(trade), trade));
    }

    [Fact]
    public void MovesAreJudged()
    {
        var game = Game("1. e4 e5 2. Nf3 d6 3. Bc4 Bg4 4. Nc3 g6 5. Nxe5 Bxd1");
        var evals = new List<PositionEval>
        {
            Eval(30), Eval(-30), Eval(30), Eval(-60), Eval(60), Eval(-60), Eval(60), Eval(-60), // … before 4...g6
            Eval(400, "f3e5", 100), Eval(-400, "d6e5", -900), new(null, 2, "c4f7", 500, null)
        };
        var review = new GameReview(game, evals);
        Assert.Equal(MoveClass.Book, review.Moves[0].Class);
        Assert.Equal(MoveClass.Blunder, review.Moves[7].Class); // 4...g6
        Assert.Equal(MoveClass.Brilliant, review.Moves[8].Class); // 5.Nxe5!!
        evals[8] = Eval(0, "f3e5", 0);
        evals[9] = Eval(0, "d6e5", 0);
        Assert.NotEqual(MoveClass.Brilliant, new GameReview(game, evals).Moves[8].Class); // dead equal either way
        Assert.True(review.Moves[9].Loss > 5); // 5...Bxd1 runs into mate
        Assert.Equal("dxe5", review.Moves[9].BestSan);
    }

    [Fact]
    public void BlundersBecomePuzzlesThatChangeNoRating()
    {
        var game = Game("1. e4 e5 2. Bc4 Nc6 3. Qh5 Nf6 4. d3 d6");
        var evals = new List<PositionEval>
        {
            Eval(30), Eval(-30), Eval(20), Eval(-20), Eval(20), Eval(0, "g7g6", -30),
            new(null, 1, "h5f7", 50, null), // White misses mate
            Eval(50, "f6h5", -50), Eval(-500)
        };
        var puzzle = Assert.Single(new GameReview(game, evals).Blunders(PieceColor.White));
        Assert.Equal(["g8f6", "h5f7"], puzzle.Moves);
        Assert.Equal("d3", puzzle.Description);
        Assert.Equal(PieceColor.White, puzzle.SolverColor);
        var session = new PuzzleSession(puzzle);
        session.Begin();
        Assert.Equal(MoveVerdict.Solved, session.TryMove(San.Parse(session.Position, "Qxf7#")));

        var progress = new Progress();
        int tactics = progress.PuzzleRating, traps = progress.TrapRating;
        Assert.Equal(0, progress.Record(puzzle, 0, DateTime.UtcNow));
        Assert.Single(progress.Mistakes); // comes back later
        progress.Record(puzzle, 1, DateTime.UtcNow);
        Assert.Contains(puzzle.Id, progress.SolvedBlunders);
        Assert.Equal((tactics, traps, 0), (progress.PuzzleRating, progress.TrapRating, progress.PuzzlesPlayed));
    }

    [Fact]
    public void TwoEquallyGoodMovesAreBothRight()
    {
        var game = Game("1. e4 e5 2. Bc4 Nc6 3. Qh5 Nf6 4. d3 d6");
        List<PositionEval> Evals(int third) =>
        [
            Eval(30), Eval(-30), Eval(20), Eval(-20), Eval(20), Eval(0, "g7g6", -30),
            new(500, null, "h5f7", 490, null, "c4f7", third), Eval(50, "f6h5", -50), Eval(-500)
        ];
        var puzzle = Assert.Single(new GameReview(game, Evals(0)).Blunders(PieceColor.White));
        var session = new PuzzleSession(puzzle);
        session.Begin();
        Assert.Equal(MoveVerdict.Solved, session.TryMove(San.Parse(session.Position, "Bxf7+")));
        Assert.Empty(new GameReview(game, Evals(480)).Blunders(PieceColor.White)); // three good moves: no clear answer
    }

    [Fact]
    public void LibraryAndAnalysisSurviveSaving()
    {
        string folder = Path.Combine(Path.GetTempPath(), "ct-games-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new GameStore(folder);
            var library = store.LoadLibrary("Anna");
            library.Months = ["2026/01", "2026/02"];
            library.Add("2026/02", [Game("1. e4 e5")]);
            library.Add("2026/02", [Game("1. e4 e5")]); // again: no doubles
            store.SaveLibrary(library);
            var loaded = store.LoadLibrary("anna");
            var game = Assert.Single(loaded.Games);
            Assert.True(loaded.HasOlder);
            store.SaveAnalysis(game.Id, new GameAnalysis { Version = GameAnalysis.CurrentVersion, Evals = [Eval(20, "e2e4", 10)] });
            Assert.Equal(10, store.LoadAnalysis(game.Id)!.Evals[0].SecondCp);
            Assert.Null(store.LoadAnalysis("nix"));
        }
        finally { Directory.Delete(folder, true); }
    }
}
