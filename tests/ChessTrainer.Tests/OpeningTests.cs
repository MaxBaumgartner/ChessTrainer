using ChessTrainer.Core.Chess;
using ChessTrainer.Core.Training;

namespace ChessTrainer.Tests;

public class OpeningTests
{
    [Fact]
    public void EveryVariationIsLegalAndEndsWithTheLearnersMove()
    {
        Assert.True(Openings.All.Count >= 40);
        Assert.Equal(Openings.All.Count, Openings.All.Select(o => o.Id).Distinct().Count());
        foreach (var opening in Openings.All)
        {
            Assert.NotEmpty(opening.Lines);
            Assert.False(string.IsNullOrWhiteSpace(opening.Description), opening.Id);
            Assert.Equal(opening.Lines.Count, opening.Lines.Select(l => l.Id).Distinct().Count());
            var trunk = San.Tokens(opening.Trunk).ToList();
            foreach (var line in opening.Lines)
            {
                string where = opening.Id + "/" + line.Id;
                Assert.True(line.Line.Count >= 6, where);
                Assert.Equal(opening.Side.Other(), line.End.SideToMove); // ends on the learner's move
                Assert.Equal(opening.FirstMove, San.Tokens(line.Moves).First());
            }
            // The trunk is legal and at least the first line starts with it.
            San.PlayLine(Position.Start, trunk);
            Assert.Equal(trunk, San.Tokens(opening.Lines[0].Moves).Take(trunk.Count).ToList());
        }
    }

    [Fact]
    public void SessionPlaysTheOtherSideAndCountsMistakes()
    {
        var opening = Openings.All.First(o => o.Side == PieceColor.Black);
        var session = new OpeningSession(opening, opening.Lines[0]);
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
        Assert.Equal(opening.Lines[0].Line.Count, session.PlayedSan.Count);
    }

    [Fact]
    public void TrapsBelongToOpeningsWithTheSameTrunk()
    {
        var italian = Openings.All.First(o => o.Id == "italienisch");
        Assert.Contains(italian.Traps, t => t.Id == "blackburne-shilling");
        Assert.DoesNotContain(italian.Traps, t => t.Id == "legal"); // 2…d6, not 2…Sc6
        Assert.True(Openings.All.Sum(o => o.Traps.Count) >= 20);
    }

    [Fact]
    public void PartsCanBeSwitchedOffAndProgressIsSaved()
    {
        string path = Path.Combine(Path.GetTempPath(), "ct-openings-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var italian = Openings.All.First(o => o.Id == "italienisch");
            var progress = new Progress { ChosenOpenings = ["italienisch"] };
            Assert.Equal(italian.Lines.Count, progress.EnabledLines(italian).Count());
            foreach (var line in italian.Lines.Skip(1)) progress.DisabledOpeningParts.Add(Opening.LinePart(italian, line));
            progress.DisabledOpeningParts.Add(Opening.TrapPart(italian, italian.Traps[0]));
            for (int i = 0; i < Openings.LearnedAfter; i++) progress.RecordOpening(italian, italian.Lines[0], clean: true);
            Assert.True(progress.OpeningLearned(italian)); // only the first variation is on
            progress.Save(path);

            var loaded = Progress.Load(path);
            Assert.Single(loaded.EnabledLines(italian));
            Assert.Equal(italian.Traps.Count - 1, loaded.EnabledTraps(italian).Count());
            Assert.True(loaded.OpeningLearned(italian));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void OldRunsCountForTheFirstVariation()
    {
        var progress = new Progress();
        progress.OpeningRuns["slawisch"] = 3;
        progress.MigrateOpenings();
        Assert.Equal(3, progress.OpeningRuns["slawisch/hauptvariante"]);
        Assert.False(progress.OpeningRuns.ContainsKey("slawisch"));
    }
}

public class MixedOpeningTests
{
    private static List<OpeningChoice> Pool(PieceColor side) =>
        Openings.All.Where(o => o.Side == side).SelectMany(o => o.Lines.Select(l => new OpeningChoice(o, l))).ToList();

    [Fact]
    public void AnyFittingTheoryMoveIsRightAndBecomesTheTarget()
    {
        // As White the first moves decide the opening: 1.d4 is right even when the target starts 1.e4.
        for (int seed = 0; seed < 20; seed++)
        {
            var session = new OpeningSession(Pool(PieceColor.White), PieceColor.White, new Random(seed));
            var d4 = San.Parse(Position.Start, "d4");
            Assert.Contains(d4, session.TheoryMoves);
            Assert.Equal(OpeningVerdict.Correct, session.TryMove(d4));
            Assert.Equal("d4", session.Opening.FirstMove);
        }
    }

    [Fact]
    public void ARoundAsBlackEndsWithTheTargetVariation()
    {
        var random = new Random(7);
        for (int round = 0; round < 30; round++)
        {
            var session = new OpeningSession(Pool(PieceColor.Black), PieceColor.Black, random);
            while (!session.Finished)
            {
                if (session.IsLearnersTurn)
                {
                    // Pick any theory move, not always the expected one.
                    var moves = session.TheoryMoves;
                    Assert.NotEqual(OpeningVerdict.Wrong, session.TryMove(moves[random.Next(moves.Count)]));
                }
                else Assert.NotNull(session.PlayOpponent());
            }
            Assert.True(session.Clean);
            Assert.Equal(session.Variation.Line.Count, session.PlayedSan.Count);
            Assert.Equal(session.Variation.End.ToFen(), session.Position.ToFen());
        }
    }

    [Fact]
    public void AMoveOutsideTheoryIsWrong()
    {
        var session = new OpeningSession(Pool(PieceColor.White), PieceColor.White, new Random(1));
        Assert.Equal(OpeningVerdict.Wrong, session.TryMove(San.Parse(Position.Start, "h4")));
        Assert.Equal(0, session.Played);
    }
}
