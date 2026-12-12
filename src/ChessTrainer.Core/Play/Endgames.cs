namespace ChessTrainer.Core.Play;

public enum EndgameGoal { Mate, Promote }

/// <summary>A basic endgame to win against the computer, which defends at full strength.</summary>
public sealed record Endgame(string Id, string Name, string Fen, EndgameGoal Goal, int Par, string Tip);

public static class Endgames
{
    public static IReadOnlyList<Endgame> All { get; } =
    [
        new("dame", "Dame gegen König", "8/8/4k3/8/8/8/8/3QK3 w - - 0 1", EndgameGoal.Mate, 10,
            "Eng den König mit der Dame ein (Springerabstand), hol den eigenen König dazu – und Vorsicht vor Patt!"),
        new("tuerme", "Zwei Türme", "8/8/3k4/8/8/8/8/R3K2R w - - 0 1", EndgameGoal.Mate, 8,
            "Die Türme schieben den König abwechselnd Reihe für Reihe an den Rand (Treppenmatt)."),
        new("turm", "Turm gegen König", "8/8/3k4/8/8/8/8/R3K3 w - - 0 1", EndgameGoal.Mate, 16,
            "Der Turm schneidet den König ab, dein König geht in Opposition – dann Schach am Rand."),
        new("laeufer", "Zwei Läufer", "8/8/3k4/8/8/8/8/2B1KB2 w - - 0 1", EndgameGoal.Mate, 19,
            "Die Läufer bilden nebeneinander eine Wand; treib den König in eine Ecke."),
        new("bauer", "Bauer zur Dame", "8/8/3k4/8/3K4/8/3P4/8 w - - 0 1", EndgameGoal.Promote, 14,
            "Der König bleibt vor dem Bauern. Stehen sich die Könige gegenüber, mach mit dem Bauern einen Wartezug (Opposition)!")
    ];
}
