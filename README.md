# Schachtrainer

Eine Windows-App zum Schach-Üben – offline; nur die eigenen chess.com-Partien holt sie auf Wunsch aus dem Internet.

- **Taktik-Rätsel** aus der freien Lichess-Rätseldatenbank: Themen auswählen (Gabel, Fesselung, Matt in 2 …), eigene Rätsel-Wertung. Der Wertungsbereich folgt automatisch deiner Wertung (bis 250 darüber) oder wird fest eingestellt. Auf Wunsch kommen schwache Themen (wenig Prozent gelöst) viel öfter. Im Rätsel stehen seine Wertung und deine.
- **Tägliches Rätsel** mit Serie (🔥 Tage am Stück).
- **Fallen & Fehler**: Du landest direkt in einer Stellung aus deinen Eröffnungen, der Gegner macht einen Fehler oder tappt in eine Falle, und du bestrafst ihn. Die Fehler sind echte Partiestellungen aus der Rätseldatenbank, nach Eröffnung und Farbe sortiert (für alle 45 Eröffnungen, möglichst aus den ersten 10 Zügen). Mit eigener Auswahl der Eröffnungen, Prozent pro Eröffnung und eigener Wertung.
- **Eröffnungen lernen** (eigene Auswahl, getrennt von „Fallen & Fehler“): Beim ersten Start wählst du in drei Schritten (Farbe, erster Zug, Bilder der Stellungen; seitliche Maustasten für zurück und vor) deine Eröffnungen aus 45 Eröffnungen mit 116 Varianten (Italienisch, Spanisch, Londoner, Katalanisch, Réti, Sizilianisch, Caro-Kann, Slawisch, Grünfeld, Königsindisch …, für Weiß und für Schwarz). Mit dem Stift schaltest du einzelne Varianten und die Fallen der Eröffnung an oder aus. Beim Üben kommen Varianten und Fallen abwechselnd; du spielst deine Züge, der Gegner antwortet nach Theorie; nach zwei fehlerfreien Durchgängen ist eine Variante gelernt. Jede Variante ist mit Stockfish geprüft (kein Zug verliert mehr als 0,7 Bauern; einzige Ausnahme ist das Königsgambit selbst).
- **Gegen alle Eröffnungen**: Der Gegner spielt zufällig irgendeine der 116 Varianten (oder nur deine), du antwortest mit Theorie – jeder passende Theoriezug zählt. Am Ende siehst du, welche Eröffnung es war; Rekord für fehlerfreie Runden in Folge.
- **Einzelne Eröffnungsfallen** als Rätsel: Die Eröffnung wird vorgespielt, der Gegner macht den typischen Fehler, du findest die Strafe. 36 bekannte Fallen für Weiß und Schwarz (Légal-Matt, Lasker-Falle, Elefantenfalle, Arche-Noah-Falle, Halosar-Falle, Magnus-Smith-Falle, Marshall-Falle …), filterbar nach Farbe und Eröffnung (1.e4, 1.d4, andere, nur deine Eröffnungen). Jede Falle ist mit Stockfish geprüft: Der Fehler kostet wirklich etwas, und jeder Zug der Lösung ist einer der besten.
- **Eigene Fallen**: Züge auf dem Brett spielen, den Fehler markieren, speichern.
- **Tipps mit Abzug**: Erst die Figur, dann der Zug. Mit Tipp zählt ein Rätsel nur halb bzw. ein Viertel, die Lösung zählt als Fehler.
- **Aussehen**: 28 Figurensätze – 9 eigene (Standard, Zeitung, Holz, Metall, Glas, Neon, 8-Bit, Buchstaben, Blind) und 19 freie Sätze von Lichess (CBurnett, Merida, California, …) und 14 Bretter (Grün, Braun, Holz, Walnuss, Marmor, Metall, Eismeer, Ozean, Himmel, Lila, Rosa, Nacht, Zeitung, 8-Bit), Koordinaten und Zug-Punkte abschaltbar. Rechtsklick markiert Felder (rot), Rechtsklick und Ziehen zeichnet Pfeile (gelb).
- **Üben**: Puzzle Rush (3 Minuten, 5 Minuten oder Überleben – immer schwerer, drei Fehler und Schluss), Koordinaten-Training (10, 15 oder 20 Sekunden) und Blind-Quiz (Stellung merken, dann „Wo steht der schwarze König?“).
- **Spielen gegen Stockfish**: 8 Stufen von Anfänger (≈ 500) bis volle Stärke, Zug zurück und Tipp. Endspiele gegen die volle Stärke: Dame, Turm, zwei Türme, zwei Läufer, Bauer zur Dame.
- **Partien von chess.com**: Benutzernamen eingeben (ohne Login), die fertigen Partien werden geladen. Stockfish analysiert sie auf dem eigenen PC: Genauigkeit für beide Seiten, Bewertungsbalken, Verlaufskurve, bester Zug als Pfeil und ein Urteil pro Zug von „Brillant“ bis „Patzer“ (eigene Regeln, also nicht immer gleich wie auf chess.com). Einmal analysierte Partien öffnen sich sofort, auch ohne Internet.
- **Ab hier weiterspielen**: Aus jeder Stellung einer analysierten Partie gegen Stockfish weiterspielen, danach zurück zur Analyse.
- **Eröffnungs-Analyse**: Welche Eröffnungen liegen dir, welche nicht? Punkte pro Eröffnung und Farbe im Vergleich zu dem, was die Wertungen erwarten lassen, dazu Theorietiefe, Stellung nach Zug 10 und Patzer pro Partiephase (aus analysierten Partien). Mit einem Klick zur passenden Übung.
- **Meisterpartien**: Zwölf berühmte Partien (Unsterbliche, Opernpartie, Partie des Jahrhunderts …) aus der Sicht des Siegers nachspielen und jeden Zug raten.
- **Notation lernen**: Ein Feld wird genannt und vorgelesen (abschaltbar, Stimme von Windows) und du klickst es an, oder ein Feld leuchtet und du tippst seinen Namen. Ohne Zeitdruck, falsche Felder kommen wieder.
- **Eigene Patzer als Rätsel**: Stellungen, in denen du in deinen Partien danebengegriffen hast, kommen etwa bei jedem vierten Rätsel (abschaltbar, ohne Wertung).
- **„Warum war mein Zug falsch?“**: Nach einem Fehler im Rätsel zeigt Stockfish die Widerlegung.
- **Fortschritt**: Wertung für Taktik und Fallen mit Verlaufskurve, Prozent gelöst pro Thema, Rekorde, 27 Erfolge. Falsch gelöste Rätsel kommen nach 1, 3, 7, 14 und 30 Tagen wieder.

## Bauen

```
dotnet build
dotnet test
dotnet run --project src/ChessTrainer
```

Braucht das .NET 10 SDK. Daten (Fortschritt, eigene Fallen, geladene Partien, Rätsel, Stockfish) liegen unter `%LOCALAPPDATA%\ChessTrainer`.

## Quellen

- Rätsel: [Lichess-Rätseldatenbank](https://database.lichess.org/#puzzles), CC0.
- Partien: [öffentliche API von chess.com](https://www.chess.com/news/view/published-data-api); gesendet wird nur der eingegebene Benutzername.
- Formeln für Gewinnchance und Genauigkeit: [Lichess](https://lichess.org/page/accuracy).
- Engine: [Stockfish](https://stockfishchess.org/), GPLv3 – wird auf Wunsch in der App von den offiziellen GitHub-Releases geladen und ist nicht Teil dieses Repos. Die App spricht mit ihr nur über das UCI-Protokoll (eigener Prozess).
- Lichess-Figurensätze: Urheber und Lizenzen in [LIZENZEN.md](LIZENZEN.md).
- Eigene Figuren und Bretter: im Code gezeichnet (Schriftart *Segoe UI Symbol* aus Windows, eigene 8-Bit-Figuren, Holz/Marmor/Metall aus Rauschen), keine Bilddateien.
