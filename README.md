# TimeTrack

Tray-App zur Zeiterfassung auf Aufträge – Export im Format der Kapa-Planung
(`Name | Tätigkeit | Kommentar | Jahr | KW | Stunden`, Blatt „Planung“).

## Regeln

- **Lückenloser Arbeitstag:** Ab dem ersten Start am Tag läuft immer ein Auftrag, bis „Feierabend“ geklickt wird.
  Wechseln geht nahtlos (▶ in der Liste oder „Wechseln“ → Auftrag suchen/neu).
- **Sperre / Standby / App beenden:** Die Zeit läuft einfach weiter.
- **Feste Pausen** (Standard 9:00–9:15 und 12:00–12:30) werden automatisch von der laufenden Zeit abgezogen –
  in Uhr, Tages-/Wochensumme und Export.
- **Timer über Nacht gelaufen:** Am nächsten Morgen fragt die App, wann am Vortag Feierabend war
  (Vorschlag: zuletzt am PC aktiv / Sperrzeitpunkt) und kürzt den Eintrag rückwirkend.
- **Erinnerung** alle 15 min nur vor dem ersten Start des Tages (in der Arbeitszeit, nicht in Pausen, nicht nach Feierabend).
- **Regelmäßige Termine** (Einstellungen: Bezeichnung, Tätigkeit, von/bis, Tage): Zu Beginn wird automatisch
  auf den Termin gewechselt, am Ende zurück zur vorherigen Aufgabe – nur wenn schon ein Timer läuft (nie vor dem
  ersten Start, nie nach Feierabend). Gebucht wird zu den geplanten Zeiten, nach Standby auch rückwirkend.
  Ein Hinweis bietet „Nicht teilnehmen“ (die vorherige Aufgabe läuft lückenlos weiter). Wer während des Termins
  selbst wechselt, wird nicht zurückgewechselt. Jeder Termin löst höchstens einmal pro Tag aus.
- **Pflicht-Nummer:** Bei „01 Projektkonstruktion“ (in den Einstellungen je Tätigkeit einstellbar) muss der Kommentar
  eine Projekt- oder Mietvertragsnummer enthalten (mind. 4 Ziffern am Stück, z. B. `26-12345`, `MV-012345`).
  Gilt beim Starten, Fortsetzen, Nachtragen/Bearbeiten und für Termine; alte Einträge bleiben unverändert.
  Ein gemerkter Auftrag ohne Nummer startet nicht, sondern landet zum Ergänzen im Eingabefeld.
- **Name** für die Kapa-Planung kommt fest aus der Windows-Anmeldung (`vorname.nachname` → `Nachname`).

## Bedienung

- **Tray-Icon anklicken** → laufender Auftrag, „Wechseln“, „Feierabend“, Suche/Neuanlage, „Zuletzt“-Liste.
  Nach Feierabend: „Feierabend rückgängig“ (der letzte Auftrag läuft lückenlos weiter).
- **Immer im Vordergrund** (Einstellungen oder Tray-Menü): Das Popup bleibt offen, auch bei Fokusverlust und nach
  dem Starten/Wechseln, und erscheint auch beim Autostart. Ohne Fokus ist es eingeklappt (nur Timer und laufender
  Auftrag), ein Klick darauf oder aufs Tray-Icon klappt es auf. Schließen per Esc oder Tray-Klick im aufgeklappten Zustand.
- **Popup verschieben:** Strg gedrückt halten und mit der Maus ziehen – ein eingeklapptes Popup bleibt dabei eingeklappt.
  Die Position wird gemerkt (Unterkante bleibt stehen, Aufklappen wächst nach oben);
  Tray-Menü „Popup-Position zurücksetzen“ holt es zurück nach unten rechts.
- **Farben** (Einstellungen → Allgemein): Akzent, „läuft“ und Hinweis – Vorschläge oder eigene Farbe, mit Vorschau.
  Helle/dunkle Varianten werden automatisch abgeleitet; „läuft“ und Hinweis färben auch den Punkt im Tray-Icon.
- **Tray-Icon:** grüner Punkt = läuft, oranger Punkt = noch nicht gestartet, grau = Feierabend / außerhalb der Arbeitszeit.
- **Wochenübersicht:** Bearbeiten passt Nachbarn automatisch an (keine Lücken), Löschen fragt, wem die Zeit gehört,
  Nachtragen überschreibt den Zeitraum. Alte Lücken werden gelb markiert und lassen sich mit „Füllen“ schließen.
  „Für Excel kopieren“ → im Blatt „Planung“ in Spalte A der ersten freien Zeile mit Strg+V einfügen.
- **Projektstunden** (Button in der Wochenübersicht oder Tray-Menü): alle Stunden der Tätigkeiten mit Pflicht-Nummer
  (Standard „01 Projektkonstruktion“) über den gesamten Zeitraum, je Projekt-/Mietvertragsnummer zusammengerechnet
  (Pausen abgezogen, ungerundet) – mit Kommentaren, Zeitraum, Stunden dieser Woche und Gesamtsumme, filterbar.
  Gruppiert wird nach dem Wort im Kommentar mit der Nummer (`26-12345 Treppe` und `26-12345 Änderung` = eine Zeile).

## Daten

`%APPDATA%\TimeTrack\data.json` (plus `data.json.bak`). Startparameter: `--tray`, `--week`, `--projects`, `--settings`.
Testmodus: Umgebungsvariable `TIMETRACK_DATA=<Ordner>` – eigener Datenordner, kein Autostart-Eintrag, keine Updates.

## Installation

1. Auf der [Releases-Seite](https://github.com/NeoGeneTixXX/TimeTrack/releases/latest) `TimeTrack-win-Setup.exe` herunterladen.
2. Ausführen – TimeTrack wird ohne Adminrechte nach `%LOCALAPPDATA%\TimeTrack` installiert und startet.
   Läuft noch eine ältere, nicht installierte Version, fragt TimeTrack, ob sie beendet werden soll.
3. Der Autostart wird von der installierten Version eingetragen (abschaltbar in den Einstellungen).

Deinstallieren über *Windows-Einstellungen → Apps*. Die Zeitdaten in `%APPDATA%\TimeTrack` bleiben dabei erhalten.

## Updates

- Die installierte Version sucht ~20 Sekunden nach dem Start und danach **alle 4 Stunden** im Hintergrund
  auf GitHub nach einer neuen Version. Manuell: Tray-Menü → „Nach Updates suchen“.
- Gibt es eine, fragt ein Dialog mit alter und neuer Versionsnummer. Nach „Ja“ wird geladen, installiert und
  neu gestartet – ein laufender Timer läuft dabei einfach weiter. Bei „Nein“ fragt die automatische Prüfung
  für diese Version nicht noch einmal (bis zum nächsten Programmstart).
- Kein Internet / GitHub nicht erreichbar: keine Meldung, nur ein Eintrag im Log
  `%LOCALAPPDATA%\TimeTrack\logs\update.log`.
- Debug- und Testbuilds (nicht über das Setup installiert) suchen nicht nach Updates und ändern den Autostart nicht.

## Release-Ablauf

1. Version in `TimeTrack.csproj` erhöhen (`<Version>X.Y.Z</Version>`, Semantic Versioning).
2. `git commit -am "Release vX.Y.Z"`
3. `git tag vX.Y.Z`
4. `git push && git push --tags`
5. GitHub Actions (`.github/workflows/release.yml`) baut self-contained, packt mit Velopack und veröffentlicht das
   Release. Installierte Programme finden es beim nächsten Update-Check.

Der Tag muss zur Version in der `.csproj` passen, sonst bricht der Workflow ab.

## Lokal bauen

`publish.cmd` doppelklicken – Testbuild mit dem portablen SDK (`C:\_ComPiLER`) nach `publish\`; danach werden
`bin\` und `obj\` gelöscht. Die installierte Version wird dabei nicht angefasst. Zum Testen mit
`TIMETRACK_DATA` starten (siehe *Daten*). Benötigt die .NET 8 Desktop Runtime.
Icon neu erzeugen: `powershell -ExecutionPolicy Bypass -File tools\make-icon.ps1`.
