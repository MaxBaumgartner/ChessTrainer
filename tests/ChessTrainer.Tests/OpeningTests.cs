using ChessTrainer.Core.Chess;
using ChessTrainer.Core.Training;

namespace ChessTrainer.Tests;

public class OpeningTests
{
    [Fact]
    public void EveryOpeningIsLegalAndEndsWithTheLearnersMove()
    {
        Assert.True(Openings.All.Count >= 15);
        Assert.Equal(Openings.All.Count, Openings.All.Select(o => o.Id).Distinct().Count());
        foreach (var opening in Openings.All)
        {
            Assert.Contains(opening.Group, Openings.Groups);
            Assert.True(opening.Line.Count >= 10, opening.Id);
            // The last move is the learner's, so a run ends on their own move.
            Assert.Equal(opening.Side.Other(), opening.End.SideToMove);
            Assert.False(string.IsNullOrWhiteSpace(opening.Description), opening.Id);
        }
    }

    [Fact]
    public void SessionPlaysTheOtherSideAndCountsMistakes()
    {
        var opening = Openings.All.First(o => o.Side == PieceColor.Black);
        var session = new OpeningSession(opening);
        Assert.False(session.IsLearnersTurn);
        Assert.NotNull(session.PlayOpponent());
        Assert.True(session.IsLearnersTurn);

        var wrong = session.Position.LegalMoves().First(m => m != session.ExpectedMove);
        Assert.Equal(OpeningVerdict.Wrong, session.TryMove(wrong));
        Assert.Equal(1, session.Played); // the wrong move is not played

        while (!session.Finished)
        {
            if (session.IsLearnersTurn) session.TryMove(session.ExpectedMove!.Value);
            else session.PlayOpponent();
        }
        Assert.False(session.Clean);
        Assert.Equal(opening.Line.Count, session.PlayedSan.Count);
    }

    [Fact]
    public void TrapsBelongToOpeningsWithTheSameStart()
    {
        var italian = Openings.All.First(o => o.Id == "italienisch");
        Assert.Contains(Traps.BuiltIn, t => italian.Contains(t) && t.Id == "legal");
        Assert.DoesNotContain(Traps.BuiltIn, t => italian.Contains(t) && t.Id == "englund");
    }

    [Fact]
    public void OpeningProgressIsSaved()
    {
        string path = Path.Combine(Path.GetTempPath(), "ct-openings-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var progress = new Progress();
            Assert.Null(progress.ChosenOpenings);
            progress.ChosenOpenings = ["italienisch", "slawisch"];
            for (int i = 0; i < Openings.LearnedAfter; i++) progress.RecordOpening("italienisch", clean: true);
            progress.RecordOpening("slawisch", clean: false);
            progress.Save(path);
            var loaded = Progress.Load(path);
            Assert.Equal(["italienisch", "slawisch"], loaded.ChosenOpenings);
            Assert.True(loaded.OpeningLearned("italienisch"));
            Assert.False(loaded.OpeningLearned("slawisch"));
            Assert.Equal(Openings.LearnedAfter + 1, loaded.OpeningsPracticed);
        }
        finally { File.Delete(path); }
    }
}
