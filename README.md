# Schachtrainer

Eine Windows-App zum Schach-Üben – offline, ohne Online-Partien.

- **Taktik-Rätsel** aus der freien Lichess-Rätseldatenbank: Themen auswählen (Gabel, Fesselung, Matt in 2 …), Wertungsbereich festlegen, eigene Rätsel-Wertung.
- **Eröffnungsfallen** als Rätsel: Die Eröffnung wird vorgespielt, der Gegner macht den typischen Fehler, du findest die Strafe. 20 bekannte Fallen für Weiß und Schwarz sind dabei (Légal-Matt, Lasker-Falle, Elefantenfalle, Arche-Noah-Falle, Fried Liver …).
- **Eigene Fallen**: Züge auf dem Brett spielen, den Fehler markieren, speichern.
- **Tipps mit Abzug**: Erst die Figur, dann der Zug. Mit Tipp zählt ein Rätsel nur halb bzw. ein Viertel, die Lösung zählt als Fehler.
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
- Figuren: Schriftart *Segoe UI Symbol* (Teil von Windows).
