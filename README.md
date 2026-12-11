# Schachtrainer

Eine Windows-App zum Schach-Üben – offline, ohne Online-Partien.

- **Taktik-Rätsel** aus der freien Lichess-Rätseldatenbank: Themen auswählen (Gabel, Fesselung, Matt in 2 …), Wertungsbereich festlegen, eigene Rätsel-Wertung.
- **Eröffnungsfallen** als Rätsel: Die Eröffnung wird vorgespielt, der Gegner macht den typischen Fehler, du findest die Strafe. 20 bekannte Fallen für Weiß und Schwarz sind dabei (Légal-Matt, Lasker-Falle, Elefantenfalle, Arche-Noah-Falle, Fried Liver …).
- **Eigene Fallen**: Züge auf dem Brett spielen, den Fehler markieren, speichern.
- **Tipps mit Abzug**: Erst die Figur, dann der Zug. Mit Tipp zählt ein Rätsel nur halb bzw. ein Viertel, die Lösung zählt als Fehler.
- **Aussehen**: 28 Figurensätze – 9 eigene (Standard, Zeitung, Holz, Metall, Glas, Neon, 8-Bit, Buchstaben, Blind) und 19 freie Sätze von Lichess (CBurnett, Merida, California, …) und 14 Bretter (Grün, Braun, Holz, Walnuss, Marmor, Metall, Eismeer, Ozean, Himmel, Lila, Rosa, Nacht, Zeitung, 8-Bit), Koordinaten und Zug-Punkte abschaltbar.
- **Fortschritt**: Wertung für Taktik und Fallen, Prozent gelöst pro Thema, falsch gelöste Rätsel kommen nach 1, 3, 7, 14 und 30 Tagen wieder.

## Bauen

```
dotnet build
dotnet test
dotnet run --project src/ChessTrainer
```

Braucht das .NET 10 SDK. Daten (Fortschritt, eigene Fallen, Rätsel) liegen unter `%LOCALAPPDATA%\ChessTrainer`.

## Quellen

- Rätsel: [Lichess-Rätseldatenbank](https://database.lichess.org/#puzzles), CC0.
- Lichess-Figurensätze: Urheber und Lizenzen in [LIZENZEN.md](LIZENZEN.md).
- Eigene Figuren und Bretter: im Code gezeichnet (Schriftart *Segoe UI Symbol* aus Windows, eigene 8-Bit-Figuren, Holz/Marmor/Metall aus Rauschen), keine Bilddateien.
