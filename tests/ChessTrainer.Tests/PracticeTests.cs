using ChessTrainer.Core.Chess;
using ChessTrainer.Core.Play;
using ChessTrainer.Core.Training;

namespace ChessTrainer.Tests;

public class PracticeTests
{
    private static Puzzle Tactic(string id, int rating) =>
        new(id, "r1bqkbnr/pppp1ppp/2n5/4p2Q/2B1P3/8/PPPP1PPP/RNB1K1NR b KQkq - 3 3", ["g8f6", "h5f7"], rating, ["mateIn1"]);

    [Fact]
    public void DailyStreakCountsDaysInARowAndBreaksAfterAGap()
    {
        var p = new Progress();
        var day = new DateTime(2026, 3, 1, 18, 0, 0);
        p.SolveDaily(day);
        p.SolveDaily(day); // twice on one day counts once
        p.SolveDaily(day.AddDays(1));
        p.SolveDaily(day.AddDays(2));
        Assert.Equal(3, p.DailyStreak(day.AddDays(2)));
        Assert.Equal(3, p.DailyStreak(day.AddDays(3))); // still alive the next day
        Assert.Equal(0, p.DailyStreak(day.AddDays(4))); // a missed day ends it
        p.SolveDaily(day.AddDays(5));
        Assert.Equal(1, p.DailyStreak(day.AddDays(5)));
        Assert.Equal(3, p.BestDailyStreak);
    }

    [Fact]
    public void RecordsOnlyGoUp()
    {
        var records = new Dictionary<string, int>();
        Assert.True(Progress.Best(records, "3", 12));
        Assert.False(Progress.Best(records, "3", 10));
        Assert.False(Progress.Best(records, "3", 12));
        Assert.True(Progress.Best(records, "3", 13));
        Assert.Equal(13, records["3"]);
    }

    [Fact]
    public void RatingHistoryAndCleanStreakAreKept()
    {
        var p = new Progress();
        var now = new DateTime(2026, 3, 1, 12, 0, 0, DateTimeKind.Utc);
        p.Record(Tactic("a", 1200), 1, now);
        p.Record(Tactic("b", 1200), 1, now);
        p.Record(Tactic("c", 1200), 0, now);
        p.Record(Tactic("d", 1200), 1, now);
        Assert.Equal(4, p.PuzzleHistory.Count);
        Assert.Equal(p.PuzzleRating, p.PuzzleHistory[^1].Rating);
        Assert.Equal(2, p.BestCleanStreak);
        Assert.Equal(1, p.CleanStreak);
        Assert.Equal(3, p.CleanSolves);
    }

    [Fact]
    public void AchievementsAreEarnedOnce()
    {
        var p = new Progress();
        var context = new AchievementContext(10, 0, 5, new DateTime(2026, 3, 1));
        Assert.Empty(Achievements.Check(p, context));
        p.Record(Tactic("a", 1200), 1, DateTime.UtcNow);
        var fresh = Achievements.Check(p, context);
        Assert.Contains(fresh, a => a.Id == "erstes");
        Assert.DoesNotContain(Achievements.Check(p, context), a => a.Id == "erstes");
        Assert.Equal(Achievements.All.Count, Achievements.All.Select(a => a.Id).Distinct().Count());
    }

    [Fact]
    public void GamesCountPerLevel()
    {
        var p = new Progress();
        p.RecordGame(3, 1);
        p.RecordGame(5, 0.5);
        p.RecordGame(6, 0);
        Assert.Equal(3, p.GamesPlayed);
        Assert.Equal(3, p.BestWinLevel);
        Assert.Equal(1, p.GamesDrawn[5]);
    }

    [Fact]
    public void ProgressWithNewFieldsSurvivesSaveAndLoad()
    {
        string path = Path.Combine(Path.GetTempPath(), $"ct-test-{Guid.NewGuid():N}.json");
        try
        {
            var p = new Progress();
            p.Record(Tactic("a", 1200), 1, DateTime.UtcNow);
            p.RushBest["3"] = 17;
            p.GamesWon[4] = 2;
            p.SolveDaily(DateTime.Now);
            p.Achievements["erstes"] = DateTime.UtcNow;
            p.Save(path);
            var back = Progress.Load(path);
            Assert.Equal(17, back.RushBest["3"]);
            Assert.Equal(2, back.GamesWon[4]);
            Assert.Single(back.PuzzleHistory);
            Assert.True(back.DailySolvedToday(DateTime.Now));
            Assert.True(back.Achievements.ContainsKey("erstes"));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void RushGetsHarder()
    {
        Assert.True(Rush.Band(10).Min > Rush.Band(0).Min);
        Assert.True(Rush.Band(0).Min >= 400);
    }

    [Fact]
    public void BlindQuestionsHaveClearAnswers()
    {
        var position = Position.FromFen("r1bqkbnr/pppp1ppp/2n5/4p3/2B1P3/5N2/PPPP1PPP/RNBQK2R b KQkq - 3 3");
        for (int seed = 0; seed < 50; seed++)
        {
            var questions = BlindQuiz.Questions(position, new Random(seed));
            Assert.Equal(5, questions.Count);
            Assert.Equal(5, questions.Select(q => q.AsksForSquare ? BlindQuiz.Find(position, q.Piece!.Value) : q.Square!.Value).Distinct().Count());
            foreach (var q in questions.Where(q => q.AsksForSquare))
                Assert.Equal(1, Enumerable.Range(0, 64).Count(sq => position[sq] == q.Piece));
        }
    }

    [Fact]
    public void GameRulesFindMateStalemateAndDraws()
    {
        var mate = Position.FromFen("rnb1kbnr/pppp1ppp/8/4p3/6Pq/5P2/PPPPP2P/RNBQKBNR w KQkq - 1 3");
        Assert.Equal(new GameResult(PieceColor.Black, GameEnd.Checkmate), GameRules.Result([mate]));
        var stalemate = Position.FromFen("7k/5Q2/6K1/8/8/8/8/8 b - - 0 1");
        Assert.Equal(GameEnd.Stalemate, GameRules.Result([stalemate])!.Reason);
        Assert.Equal(GameEnd.InsufficientMaterial, GameRules.Result([Position.FromFen("8/8/3k4/8/8/2B5/8/4K3 w - - 0 1")])!.Reason);
        Assert.Null(GameRules.Result([Position.Start]));

        // Knights out and back twice: the start position comes up a third time.
        var history = new List<Position> { Position.Start };
        foreach (string san in "Nf3 Nf6 Ng1 Ng8 Nf3 Nf6 Ng1 Ng8".Split(' '))
            history.Add(history[^1].Play(San.Parse(history[^1], san)));
        Assert.Equal(GameEnd.Repetition, GameRules.Result(history)!.Reason);
    }

    [Fact]
    public void EndgamesAreLegalStartPositions()
    {
        foreach (var endgame in Endgames.All)
        {
            var position = Position.FromFen(endgame.Fen);
            Assert.NotEmpty(position.LegalMoves());
            Assert.False(position.IsCheck);
            // The side that just moved must not stand in check either, or its king could be taken.
            Assert.False(position.IsAttacked(position.KingSquare(position.SideToMove.Other()), position.SideToMove));
            Assert.Null(GameRules.Result([position]));
        }
    }

    [Fact]
    public void WeakLevelsPickAmongGoodMovesButNeverMissMateInOne()
    {
        var level = EngineLevel.All[0];
        var lines = new List<EngineLine>
        {
            new(null, 1, ["h5f7"]),
            new(50, null, ["a2a3"]),
            new(40, null, ["b2b3"])
        };
        var random = new Random(1);
        for (int i = 0; i < 20; i++) Assert.Equal("h5f7", level.Choose(new EngineResult("h5f7", lines), random));

        var quiet = new List<EngineLine> { new(30, null, ["e2e4"]), new(10, null, ["d2d4"]), new(-900, null, ["g2g4"]) };
        var picks = Enumerable.Range(0, 50).Select(_ => level.Choose(new EngineResult("e2e4", quiet), random)).ToHashSet();
        Assert.Contains("d2d4", picks);
        Assert.DoesNotContain("g2g4", picks);
        Assert.Equal("e2e4", EngineLevel.All[^1].Choose(new EngineResult("e2e4", quiet), random));
    }
}
