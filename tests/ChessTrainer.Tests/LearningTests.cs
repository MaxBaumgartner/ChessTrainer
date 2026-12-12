using ChessTrainer.Core.Chess;
using ChessTrainer.Core.Games;
using ChessTrainer.Core.Training;

namespace ChessTrainer.Tests;

public class LearningTests
{
    [Fact]
    public void MasterGamesAreLegalToTheEnd()
    {
        Assert.Equal(MasterGames.All.Count, MasterGames.All.Select(g => g.Id).Distinct().Count());
        foreach (var game in MasterGames.All)
        {
            var sans = San.Tokens(game.Moves).ToList();
            var position = Position.Start;
            foreach (string san in sans)
            {
                var move = San.Parse(position, san);
                Assert.Equal(san, San.ToSan(position, move)); // also the signs for check and mate
                position = position.Play(move);
            }
            // The winner, whose moves are guessed, has the last word.
            Assert.Equal(game.Side, position.SideToMove.Other());
            Assert.InRange(game.Guesses, 5, 45);
        }
    }

    [Fact]
    public void GuessingGivesPointsForTheFirstTwoTries()
    {
        var session = new GuessSession(MasterGames.All.First(g => g.Id == "legal"));
        Assert.True(session.PlayersTurn);
        Assert.False(session.Guess(San.Parse(session.Position, "a3")));
        Assert.True(session.Guess(session.Expected));
        Assert.Equal(GuessSession.Second, session.Points);
        session.Advance();
        Assert.False(session.PlayersTurn);
        session.Advance();
        while (!session.Finished)
        {
            if (session.PlayersTurn) Assert.True(session.Guess(session.Expected));
            session.Advance();
        }
        Assert.Equal(session.MaxPoints - GuessSession.Full + GuessSession.Second, session.Points);
        Assert.Equal(session.Game.Guesses - 1, session.FirstTry);
    }

    [Fact]
    public void MissedSquaresComeAgainButCountOnce()
    {
        var round = new NotationRound(new Random(1), 5);
        int missed = round.Current;
        Assert.False(round.Answer((missed + 1) % 64));
        bool again = false;
        while (!round.Finished)
        {
            again |= round.Current == missed;
            Assert.True(round.Answer(round.Current));
        }
        Assert.True(again);
        Assert.Equal((4, 5, 5), (round.Right, round.Asked, round.Total));
    }

    [Theory]
    [InlineData("Sicilian Defense Najdorf Variation", "Sizilianisch")]
    [InlineData("Queens Pawn Opening Accelerated London System", "Londoner System")]
    [InlineData("Kings Indian Attack", "Königsindischer Angriff")]
    [InlineData("Hippopotamus Defense Something", "Hippopotamus Defense")]
    [InlineData("", "Ohne Namen")]
    public void OpeningNamesAreGrouped(string name, string family) => Assert.Equal(family, OpeningReport.Family(name));

    [Fact]
    public void ReportTellsStrongFromWeakOpenings()
    {
        int id = 0;
        PlayedGame Game(string opening, bool white, double score, string moves) => new($"g{id++}", "", white ? "ich" : "x", white ? "x" : "ich", 1000, 1000,
            score == 0.5 ? "agreed" : white == score > 0.5 ? "win" : "resigned", score == 0.5 ? "agreed" : white == score > 0.5 ? "resigned" : "win",
            DateTime.UnixEpoch, "rapid", opening, moves);
        const string sicilian = "e4 c5 Nf3 d6 d4 cxd4 Nxd4 Nf6 Nc3 a6", italian = "e4 e5 Nf3 Nc6 Bc4 Bc5";
        var games = new List<PlayedGame>();
        for (int i = 0; i < 6; i++)
        {
            games.Add(Game("Sicilian Defense Najdorf", false, i == 0 ? 0.5 : 0, sicilian));
            games.Add(Game(i < 3 ? "Italian Game" : "Giuoco Piano Game", true, 1, italian));
        }
        games.Add(Game("French Defense", true, 0, "e4 e6"));
        // One analysed game: White blunders on move 2.
        var analysis = new GameAnalysis
        {
            Version = 1, WhiteAccuracy = 70, BlackAccuracy = 90,
            Evals = [new(20, null, "", null, null), new(-20, null, "", null, null), new(20, null, "", null, null), new(600, null, "", null, null), new(-600, null, "", null, null)]
        };
        var report = new OpeningReport("ICH", games, g => g == "g1" ? analysis : null);

        var weak = Assert.Single(report.Weak);
        Assert.Equal(("Sizilianisch", PieceColor.Black, 0, 1, 5), (weak.Name, weak.Side, weak.Wins, weak.Draws, weak.Losses));
        Assert.Equal(PieceColor.Black, weak.Practice!.Side);
        Assert.Contains("Sizilianisch", weak.Practice.Name);
        Assert.Equal("Sizilianisch", weak.Title);
        Assert.Equal("Gegen Französisch", report.Openings.Single(o => o.Name == "Französisch").Title);
        Assert.Equal(5, weak.BookMoves);
        var strong = Assert.Single(report.Strong);
        Assert.Equal(("Italienisch", 6, 70.0), (strong.Name, strong.Count, strong.Accuracy));
        Assert.Equal("Italienisch", strong.Practice!.Name);
        Assert.Equal(OpeningRating.TooFew, report.Openings.Single(o => o.Name == "Französisch").Rating);
        Assert.Equal((1, 2, 1), (report.Analysed, report.Phases[0].Moves, report.Phases[0].Blunders));
        Assert.True(report.ScoreWith(PieceColor.White) > 80 && report.ScoreWith(PieceColor.Black) < 20);
    }
}
