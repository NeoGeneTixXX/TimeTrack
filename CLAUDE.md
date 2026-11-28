# CLAUDE.md – TimeTrack

## Standard „Was ist neu“ (gilt für alle Apps von Dennis)

Pflicht bei jedem Build/Release mit neuer Version, Handy wie Desktop:

- Nach einem Update zeigt die App beim ersten Start **genau einmal** „Was ist neu in <Version>“ mit Stichpunkten zu den Änderungen. Danach nicht wieder (zuletzt gezeigte Version bzw. Build lokal merken, je Gerät/Windows-Benutzer).
- Bei **jedem** Versionssprung oben einen Eintrag für die neue Version ergänzen, bevor gebaut wird. Neueste Version zuerst. Stichpunkte aus Nutzersicht (was ist neu, was ist besser), keine Commit- oder Technik-Sprache.
- Ohne Eintrag für die aktuelle Version erscheint nichts. Das gilt als vergessen, nicht als Absicht.
- Fehlt die Funktion in diesem Repo noch: beim nächsten Update zuerst nachrüsten, dann das Release bauen.
- Vorlagen:
  - Android/Compose: AiOS_APP `app/src/main/java/de/aios/voice/ui/WasIstNeu.kt` (Karte oben statt Dialog, wie die Update-Karte; gemerkt per SharedPreferences gegen VERSION_CODE).
  - WPF/.NET: CSV_DB_NaViGaTOR `Services/WasIstNeu.cs` + `Views/WasIstNeuWindow.xaml` (eigenes Fenster, gemerkt in `%APPDATA%\<App>\was_ist_neu.txt`).

Stand in diesem Repo (TimeTrack): noch nicht eingebaut, beim nächsten Update nachrüsten.
