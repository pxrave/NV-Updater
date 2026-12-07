# Auto-Update (Selbst-Aktualisierung)

NV Updater kann sich selbst aktualisieren: Er fragt GitHub nach dem neuesten Release, lädt die ZIP, entpackt sie in den
Programmordner und startet sich neu.

## Ablauf

1. **Prüfung.** Etwa 8 Sekunden nach dem Start (wenn in den Optionen *Check for own application updates at program start*
   aktiv ist) und jederzeit über das Tray-Menü **Check for NV Updater update**.
   Abgefragt wird das JSON `https://api.github.com/repos/pxrave/NV-Updater/releases/latest`
   (nur veröffentlichte Releases, keine Entwürfe und keine Pre-Releases).
2. **Vergleich.** Der Tag des neuesten Releases wird mit dem Tag des installierten Programms verglichen, bei Tags mit
   Versionsnummer zusätzlich nach der Nummer (`v0.7.1` wird zu `0.7.1.0`). Regeln: siehe „Ein Release erstellen“.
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

Der Tag-Name ist frei wählbar. Jeder Tag, der gepusht wird, erzeugt ein Release:

```
git tag v0.7.1.0        (oder 0.7.1, release-2.5, stable, beta-3 ...)
git push origin v0.7.1.0
```

Der Workflow `.github/workflows/release.yml` schreibt den Tag ins Programm, führt die Tests aus, baut mit `dotnet publish`,
packt `NV-Updater-<tag>-win-x64.zip` (Sonderzeichen im Tag werden im Dateinamen zu `-`) und legt das Release an.

**Wie der Updater entscheidet, ob es ein Update gibt**

| Situation | Ergebnis |
|---|---|
| Der neueste Tag ist derselbe wie der des installierten Programms | kein Update |
| Der neueste Tag enthält eine Versionsnummer (`v0.7.1.0`, `0.8`, `release-2.5`, `NV-Updater_1.0.3-beta`) | Update, wenn die Nummer **höher** ist als die installierte. Ältere Nummern werden nie angeboten. |
| Der neueste Tag enthält keine Nummer (`stable`, `nightly`, `build-2025-12-08`) | Update, sobald er sich vom installierten Tag unterscheidet (eine Reihenfolge lässt sich hier nicht erkennen) |

Als Versionsnummer gilt die erste Zahl mit 2 bis 4 Teilen im Tag (`1.2`, `1.2.3`, `1.2.3.4`) oder ein Tag, der nur aus einer
Zahl besteht (`v3`). Daten wie `2025-12-08` zählen nicht als Nummer.

Zusätzlich setzt der Workflow bei Tags mit Nummer die Programmversion (sichtbar im Info-Fenster). Passt die Nummer nicht in
eine Programmversion (Teile über 65534, etwa `20251207.1`), bleibt die Nummer aus `nv_updater/My Project/AssemblyInfo.vb`
(aktuell `0.7.0.0`). Der Updater erkennt das installierte Release trotzdem am Tag.

**Neuestes Release:** GitHub bestimmt das „neueste“ Release selbst, es ist das zuletzt erstellte, das weder Entwurf noch
Pre-Release ist. Der Updater fragt genau dieses ab. Pre-Releases werden nie angeboten.

## Testen

Das erste Release mit eingebautem Updater kann nur von einem Programm erkannt werden, das den Updater bereits enthält.
Zum Ausprobieren: ein Release erstellen (z. B. Tag `v0.7.1.0`), dann lokal einen Build starten (Nummer `0.7.0.0`, kein Tag).
Er muss das Update anbieten.

## Grenzen

- Aktualisiert wird der Ordner, aus dem das Programm gestartet wurde. Wurden Dateien im Programmordner selbst geändert,
  werden sie bei Namensgleichheit überschrieben. Dateien, die nicht im Release stehen, bleiben liegen.
- Das Austauschskript ist PowerShell (in Windows enthalten). Ist PowerShell per Richtlinie gesperrt, scheitert der Austausch.
  Das steht dann im Update-Protokoll, und die alte Version bleibt installiert.
- Das Programm braucht die .NET 8 Desktop Runtime (das Release ist nicht selbstenthalten).
