namespace ChessTrainer.Core.Training;

/// <summary>German names for the Lichess puzzle themes, and which ones the theme list shows.</summary>
public static class ThemeNames
{
    private static readonly Dictionary<string, string> German = new(StringComparer.Ordinal)
    {
        ["advancedPawn"] = "Vorgerückter Bauer",
        ["advantage"] = "Vorteil",
        ["anastasiaMate"] = "Anastasias Matt",
        ["arabianMate"] = "Arabisches Matt",
        ["attackingF2F7"] = "Angriff auf f2/f7",
        ["attraction"] = "Hinlenkung",
        ["backRankMate"] = "Grundreihenmatt",
        ["bishopEndgame"] = "Läuferendspiel",
        ["bodenMate"] = "Bodens Matt",
        ["capturingDefender"] = "Verteidiger schlagen",
        ["castling"] = "Rochade",
        ["clearance"] = "Räumung",
        ["collinearMove"] = "Zug auf derselben Linie",
        ["crushing"] = "Entscheidender Vorteil",
        ["defensiveMove"] = "Verteidigungszug",
        ["deflection"] = "Ablenkung",
        ["discoveredAttack"] = "Abzugsangriff",
        ["discoveredCheck"] = "Abzugsschach",
        ["doubleBishopMate"] = "Matt mit zwei Läufern",
        ["doubleCheck"] = "Doppelschach",
        ["dovetailMate"] = "Schwalbenschwanzmatt",
        ["enPassant"] = "En passant",
        ["endgame"] = "Endspiel",
        ["equality"] = "Ausgleich",
        ["exposedKing"] = "Ungeschützter König",
        ["fork"] = "Gabel",
        ["hangingPiece"] = "Hängende Figur",
        ["hookMate"] = "Hakenmatt",
        ["interference"] = "Unterbrechung",
        ["intermezzo"] = "Zwischenzug",
        ["killBoxMate"] = "Kill-Box-Matt",
        ["kingsideAttack"] = "Königsangriff",
        ["knightEndgame"] = "Springerendspiel",
        ["long"] = "Lange Lösung",
        ["master"] = "Meisterpartie",
        ["masterVsMaster"] = "Meister gegen Meister",
        ["mate"] = "Matt",
        ["mateIn1"] = "Matt in 1 Zug",
        ["mateIn2"] = "Matt in 2 Zügen",
        ["mateIn3"] = "Matt in 3 Zügen",
        ["mateIn4"] = "Matt in 4 Zügen",
        ["mateIn5"] = "Matt in 5 oder mehr Zügen",
        ["middlegame"] = "Mittelspiel",
        ["oneMove"] = "Ein Zug",
        ["opening"] = "Eröffnung",
        ["pawnEndgame"] = "Bauernendspiel",
        ["pin"] = "Fesselung",
        ["promotion"] = "Umwandlung",
        ["queenEndgame"] = "Damenendspiel",
        ["queenRookEndgame"] = "Dame-und-Turm-Endspiel",
        ["queensideAttack"] = "Angriff am Damenflügel",
        ["quietMove"] = "Stiller Zug",
        ["rookEndgame"] = "Turmendspiel",
        ["sacrifice"] = "Opfer",
        ["short"] = "Kurze Lösung",
        ["skewer"] = "Spieß",
        ["smotheredMate"] = "Ersticktes Matt",
        ["superGM"] = "Superturnier",
        ["trappedPiece"] = "Gefangene Figur",
        ["underPromotion"] = "Unterverwandlung",
        ["veryLong"] = "Sehr lange Lösung",
        ["vukovicMate"] = "Vukovic-Matt",
        ["xRayAttack"] = "Röntgenangriff",
        ["zugzwang"] = "Zugzwang",
        ["balestraMate"] = "Balestra-Matt",
        ["blindSwineMate"] = "Matt der blinden Schweine",
        ["cornerMate"] = "Eckmatt",
        ["epauletteMate"] = "Epaulettenmatt",
        ["morphysMate"] = "Morphys Matt",
        ["operaMate"] = "Opernmatt",
        ["pillsburysMate"] = "Pillsburys Matt",
        ["swallowstailMate"] = "Schwalbenschwanzmatt",
        ["triangleMate"] = "Dreiecksmatt"
    };

    /// <summary>Themes that describe length, origin or evaluation rather than a tactic: not offered for training.</summary>
    private static readonly HashSet<string> Hidden = new(StringComparer.Ordinal)
    {
        "advantage", "crushing", "equality", "long", "short", "veryLong", "oneMove", "master", "masterVsMaster", "superGM", "mate"
    };

    public static string Display(string key) => German.TryGetValue(key, out string? name) ? name : key;

    public static bool IsTrainable(string key) => !Hidden.Contains(key);
}
