# Auto-Update (Selbst-Aktualisierung)

NV Updater kann sich selbst aktualisieren: Er fragt GitHub nach dem neuesten Release, lädt die ZIP, entpackt sie in den
Programmordner und startet sich neu.

## Ablauf

1. **Prüfung.** Etwa 8 Sekunden nach dem Start (wenn in den Optionen *Check for own application updates at program start*
   aktiv ist) und jederzeit über das Tray-Menü **Check for NV Updater update**.
   Abgefragt wird das JSON `https://api.github.com/repos/pxrave/NV-Updater/releases/latest`
   (nur veröffentlichte Releases, keine Entwürfe und keine Pre-Releases).
2. **Vergleich.** Die Versionsnummer aus dem Tag (`v0.7.1` wird zu `0.7.1.0`) wird mit der Version des laufenden
   Programms verglichen. Nur eine höhere Nummer zählt als Update.
3. **Dialog.** Zeigt installierte und neue Version sowie die Release-Notes. Du kannst *Jetzt aktualisieren*,
   *Später* oder *Version überspringen* wählen (die übersprungene Version wird bei der automatischen Prüfung nicht
   mehr angeboten, über das Tray-Menü aber weiterhin).
4. **Download.** Es wird die ZIP aus dem Release geladen, bevorzugt die Datei mit `win-x64` im Namen. Gibt GitHub eine
   SHA-256-Prüfsumme für die Datei an, wird sie geprüft. Passt sie nicht, wird abgebrochen.
5. **Entpacken.** In einen temporären Ordner. Enthält das Archiv nicht `nv_updater.dll`, wird nichts verändert.
6. **Austausch.** NV Updater beendet sich. Ein kleines PowerShell-Skript wartet auf das Ende des Programms, sichert die
   Dateien, die ersetzt werden, kopiert die neuen Dateien über den Programmordner (mit Wiederholungen, falls Dateien noch
   gesperrt sind) und startet das Programm neu. Schlägt das Kopieren fehl, werden die gesicherten Dateien zurückgelegt und
   die alte Version startet wieder.

Deine Einstellungen liegen in `%AppData%\nv_updater\` und bleiben unberührt. Das Protokoll des Austauschs steht in
`%AppData%\nv_updater\Logs\nv_updater_update.log`, Fehler des Updaters im Error-Log im selben Ordner.

## Sicherheit

- Nur Downloads von `https://github.com/pxrave/NV-Updater/releases/download/...` werden akzeptiert. Jeder andere Host,
  `http`, ein anderes Repository oder ein anderer Pfad wird abgelehnt.
- Prüfsumme, sofern GitHub eine liefert.
- Das Repository ist an einer Stelle festgelegt: `AppUpdater.Repository` in `nv_updater/AppUpdater.vb`.
- Liegt das Programm in einem schreibgeschützten Ordner (z. B. `C:\Program Files`), fragt Windows für den Austausch nach
  Administratorrechten (UAC). Das neu gestartete Programm läuft dann ebenfalls mit diesen Rechten. Besser ist ein
  beschreibbarer Ordner, etwa unter `%LocalAppData%\Programs\NV Updater`.

## Ein Release erstellen

1. Version festlegen und Tag setzen, **genau** in der Form `vMAJOR.MINOR.PATCH`:
   ```
   git tag v0.7.1
   git push origin v0.7.1
   ```
2. Der Workflow `.github/workflows/release.yml` setzt die Versionsnummer aus dem Tag in das Programm, führt die Tests aus,
   baut mit `dotnet publish`, packt `NV-Updater-v0.7.1-win-x64.zip` und legt das Release an.
3. Installierte Programme melden das Update beim nächsten Start.

**Wichtig:** Die Versionsnummer im Programm kommt aus dem Tag. Ein Build, der nicht aus einem Tag stammt, trägt die
Nummer aus `nv_updater/My Project/AssemblyInfo.vb` (aktuell `0.7.0.0`). Würde ein Release eine niedrigere oder gleiche
Nummer als die installierte tragen, wird kein Update angeboten.

## Testen

Das erste Release mit eingebautem Updater (z. B. `v0.7.1`) kann nur von einem Programm erkannt werden, das den Updater
bereits enthält. Zum Ausprobieren: Release `v0.7.1` erstellen, dann lokal einen Build mit der Nummer `0.7.0.0` starten.
Er muss das Update anbieten.

## Grenzen

- Aktualisiert wird der Ordner, aus dem das Programm gestartet wurde. Wurden Dateien im Programmordner selbst geändert,
  werden sie bei Namensgleichheit überschrieben. Dateien, die nicht im Release stehen, bleiben liegen.
- Das Austauschskript ist PowerShell (in Windows enthalten). Ist PowerShell per Richtlinie gesperrt, scheitert der Austausch.
  Das steht dann im Update-Protokoll, und die alte Version bleibt installiert.
- Das Programm braucht die .NET 8 Desktop Runtime (das Release ist nicht selbstenthalten).
