# Setup-Paketoptionen: Erklärung

Diese Seite legt fest, welche Teile des NVIDIA-Installers (Treiberpaket) **installiert** werden. NV Updater entpackt den
Treiber vor der Installation und löscht die Ordner der Komponenten, die du abgewählt hast. Der Treiber selbst
(`Display.Driver`) ist immer dabei und kann nicht abgewählt werden.

Die Seite findest du in den Optionen unter **Package Options**. Der Reiter **Driver Options** enthält nur noch die
Treiberart (Game Ready oder Studio), Hotfix, Silent- und Clean-Installation. Die frühere Option **DCH** ist entfallen:
Aktuelle Treiber (Game Ready und Studio) gibt es nur noch als DCH-Paket, es gab dort also nichts mehr zu wählen.

## So bedienst du die Seite

- **Häkchen = wird installiert.** Kein Häkchen = der Ordner wird aus dem Installer entfernt (ausgegraut dargestellt).
- **Voreinstellung** (Dropdown oben):
  - *Vollständig*: nichts wird entfernt, der Installer bleibt unverändert.
  - *Empfohlen*: entfernt Telemetrie, Updater, GeForce Experience samt Backend, Shield-Treiber und Ähnliches.
    HD-Audio, PhysX, NGX/DLSS und der NVIDIA Container (für die Systemsteuerung) bleiben. Notebook-Teile (Optimus,
    NVPCF) werden nur auf Desktop-PCs entfernt. Auf einem Notebook bleiben sie.
  - *Minimal*: wie *Empfohlen*, zusätzlich werden auch als „Optional“ markierte Teile entfernt (z. B. NVIDIA App,
    ShadowPlay, WMI-Anbieter, USB-C-Treiber, C++-Laufzeit).
  - *Benutzerdefiniert*: erscheint automatisch, sobald du selbst etwas änderst.
- Klickst du eine Komponente an, zeigt das **Detailfeld rechts**, was sie tut, **was sie braucht** und **von wem sie
  gebraucht wird**. Ein Tooltip in der Liste zeigt dasselbe in Kurzform.

### Abhängigkeiten werden automatisch berücksichtigt

Du kannst keine Kombination wählen, in der eine Komponente ohne ihre Voraussetzungen übrig bleibt:

- **Abwählen** einer Komponente entfernt automatisch alles, was ohne sie nicht funktioniert.
  Beispiel: Ohne *NVIDIA Container* werden auch NVIDIA App, GeForce Experience und ShadowPlay entfernt.
- **Anwählen** einer Komponente aktiviert automatisch, was sie braucht.
  Beispiel: *ShadowPlay* aktiviert Container, Backend, Node.js und die NVIDIA App bzw. GeForce Experience.
- Was dabei zusätzlich geändert wurde, steht unter der Liste („Zusätzlich entfernt, weil …“ / „Zusätzlich behalten, weil …“).
- „Eine von“ bedeutet: Es genügt eine der genannten Komponenten (z. B. ShadowPlay läuft mit der NVIDIA App **oder**
  mit GeForce Experience, je nach Treiberversion).
- Alte Einstellungsdateien, die eine Abhängigkeit verletzen, werden beim Laden und vor der Installation automatisch
  korrigiert.

## Die Komponenten

Die Tabelle wird aus der Komponentenliste im Programm (`ComponentCatalog.vb`) erzeugt und gilt damit genau so, wie sie
auf der Seite angezeigt wird.

### Kernfunktionen

| Komponente | Installer-Ordner | Funktion | Braucht | Wird gebraucht von | Empfehlung |
|---|---|---|---|---|---|
| HD-Audiotreiber | `HDAudio` | Ton über HDMI / DisplayPort | - | - | Behalten |
| PhysX-Systemsoftware | `PhysX` | Physik-Laufzeit für einige Spiele | - | - | Behalten |
| NGX Core (DLSS-Laufzeit) | `NGXCore` | Laufzeit für DLSS / KI-Funktionen in Programmen | - | - | Behalten |
| NVIDIA Container | `NvContainer` | Dienst-Host für die NVIDIA-Systemsteuerung | - | NVIDIA App, GeForce Experience, ShadowPlay | Behalten |
| Visual-C++-Laufzeit | `MSVCRT` | C++-Laufzeit für NVIDIA-Komponenten | - | NVIDIA Backend | Optional |
| NVIDIA-WMI-Anbieter | `NVWMI` | GPU-Daten für Überwachungs- und Verwaltungsprogramme | - | - | Optional |

### Hardware und Notebooks

| Komponente | Installer-Ordner | Funktion | Braucht | Wird gebraucht von | Empfehlung |
|---|---|---|---|---|---|
| Optimus (Hybrid-Grafik) (Notebook) | `Display.Optimus` | Umschalten zwischen integrierter und NVIDIA-Grafik | - | - | Optional |
| Platform Controllers and Framework (Notebook) | `NVPCF` | Energie- und Temperaturverwaltung bei Notebooks (z. B. Dynamic Boost) | - | - | Optional |
| USB-Typ-C-Treiber (VirtualLink) | `PPC` | USB-C-Anschluss an der Grafikkarte | - | - | Optional |
| Shield-Funk-Controller | `ShieldWirelessController` | Treiber für den kabellosen NVIDIA-Shield-Controller | - | - | Entfernen |
| Virtueller Host-Controller (Shield) | `NvvHCI` | Virtueller USB-Host-Controller für NVIDIA-Shield-Geräte | - | - | Entfernen |
| Virtuelles Audiogerät | `NvVAD` | Virtuelles Audio für NVIDIA Shield / GameStream-Streaming | - | - | Entfernen |

### NVIDIA App und GeForce Experience

| Komponente | Installer-Ordner | Funktion | Braucht | Wird gebraucht von | Empfehlung |
|---|---|---|---|---|---|
| NVIDIA App (aktuelle Treiber) | `NvApp` | Begleit-App (Nachfolger von GeForce Experience) | NVIDIA Container, NVIDIA App MessageBus, NVIDIA Backend | ShadowPlay | Optional |
| NVIDIA App MessageBus (aktuelle Treiber) | `NvApp.MessageBus` | Nachrichtendienst der NVIDIA App | - | NVIDIA App | Entfernen |
| GeForce Experience (ältere Treiber) | `GFExperience`, `GFExperience.NvStreamSrv` | Vorgänger der NVIDIA App | NVIDIA Backend, Node.js, NVIDIA Container | ShadowPlay | Entfernen |
| NVIDIA Backend | `NvBackend` | Hintergrunddienst von GeForce Experience / NVIDIA App | Node.js, Visual-C++-Laufzeit | NVIDIA App, GeForce Experience, ShadowPlay | Entfernen |
| Node.js | `nodejs` | JavaScript-Laufzeit des NVIDIA Backends | - | GeForce Experience, NVIDIA Backend | Entfernen |
| ShadowPlay | `ShadowPlay` | Instant Replay und Bildschirmaufnahme | NVIDIA Container, NVIDIA Backend; eine von: NVIDIA App / GeForce Experience | - | Optional |
| Ansel (Fotomodus) | `NvCamera` | Fotomodus in Spielen | - | - | Entfernen |
| FrameView SDK | `FrameViewSDK` | Bildzeit-Messung für NVIDIA-Overlay und -Tools | - | - | Entfernen |
| AbHub | `NvAbHub` | Hilfskomponente von GeForce Experience / NVIDIA App | - | - | Entfernen |

### Telemetrie und Updater

| Komponente | Installer-Ordner | Funktion | Braucht | Wird gebraucht von | Empfehlung |
|---|---|---|---|---|---|
| NVIDIA-Telemetrie | `NvTelemetry` | Sammelt und sendet Nutzungs- und Diagnosedaten | - | - | Entfernen |
| Prozess- und Modulüberwachung | `NvModuleTracker` | Überwacht geladene Module von NVIDIA-Komponenten | - | - | Entfernen |
| Update.Core | `Update.Core` | Benachrichtigung über neue Treiber | - | - | Entfernen |
| Display.Update | `Display.Update` | Automatische Treiberaktualisierung | - | - | Entfernen |

### Sonstiges

| Komponente | Installer-Ordner | Funktion | Braucht | Wird gebraucht von | Empfehlung |
|---|---|---|---|---|---|
| nView Desktop-Manager | `Display.NView` | Mehrbildschirm-Verwaltung (veraltet) | - | - | Entfernen |
| NvDLISR (aktuelle Treiber) | `NvDLISR` | Neuere Komponente aktueller Treiberpakete | - | - | Behalten |

### Notizen je Komponente

- **HD-Audiotreiber**: Nötig, wenn die Lautsprecher von Monitor oder Fernseher an der Grafikkarte hängen. Kann entfernt werden, wenn du nur andere Audioausgänge nutzt.
- **PhysX-Systemsoftware**: Einige (meist ältere) Spiele brauchen sie. Sie ist klein, behalten schadet nicht.
- **NGX Core (DLSS-Laufzeit)**: Wird von Programmen genutzt, die DLSS oder andere NVIDIA-KI-Funktionen mitbringen. Spiele liefern DLSS meist selbst mit, NVIDIA dokumentiert die genaue Nutzung aber nicht im Detail. Bei RTX-Karten im Zweifel behalten.
- **NVIDIA Container**: Ohne ihn funktioniert die NVIDIA-Systemsteuerung nicht. Wird außerdem von NVIDIA App, GeForce Experience und ShadowPlay benötigt.
- **Visual-C++-Laufzeit**: Wird von den Teilen der NVIDIA App / GeForce Experience gebraucht. Kann entfernt werden, wenn nur der Treiber installiert wird und das Microsoft Visual C++ Redistributable schon auf dem PC ist (bei den meisten Systemen der Fall).
- **NVIDIA-WMI-Anbieter**: Manche Überwachungs- oder Unternehmenstools lesen GPU-Daten über WMI. Heim-PCs brauchen es selten.
- **Optimus (Hybrid-Grafik)**: Nötig bei Notebooks mit Intel/AMD-Grafik plus NVIDIA-GPU. Auf Desktop-PCs nicht nötig. Auf einem Hybrid-Notebook kann das Entfernen dazu führen, dass die NVIDIA-GPU nicht genutzt wird.
- **Platform Controllers and Framework**: Wird von manchen Notebooks genutzt, um Leistung zwischen CPU und GPU zu verteilen. Auf Desktop-PCs nicht nötig.
- **USB-Typ-C-Treiber (VirtualLink)**: Nur nötig, wenn deine Grafikkarte einen USB-C- / VirtualLink-Anschluss hat (meist RTX-20-Serie). Sonst gefahrlos entfernbar.
- **Shield-Funk-Controller**: Nur nötig, wenn du genau diesen Controller am PC nutzt.
- **Virtueller Host-Controller (Shield)**: Nur für NVIDIA-Shield-Geräte relevant.
- **Virtuelles Audiogerät**: Nur nötig, um Ton an NVIDIA-Shield-Produkte zu streamen.
- **NVIDIA App**: Spieleinstellungen, Overlay und Aufnahme. Treiber und Systemsteuerung funktionieren auch ohne sie. Ordnernamen können sich zwischen Treiberversionen unterscheiden; ein Ordner, der nicht im Paket ist, wird übersprungen.
- **NVIDIA App MessageBus**: Nur zusammen mit der NVIDIA App nötig. Der Name stammt aus Community-Tools; gibt es den Ordner im Paket nicht, wird er übersprungen.
- **GeForce Experience**: Spieleoptimierung, ShadowPlay und Update-Hinweise. In aktuellen Treibern durch die NVIDIA App ersetzt.
- **NVIDIA Backend**: Für den Treiber selbst nicht nötig.
- **Node.js**: Wird nur vom NVIDIA Backend genutzt. Node.js in GeForce Experience hatte in der Vergangenheit Sicherheitsprobleme, ein weiterer Grund, es wegzulassen.
- **ShadowPlay**: Behalten, wenn du Spielszenen mit NVIDIA-Tools aufnimmst. Benötigt NVIDIA App oder GeForce Experience, das Backend und den Container.
- **Ansel (Fotomodus)**: Nur wenige Spiele unterstützen ihn.
- **FrameView SDK**: Wird vom Leistungs-Overlay von NVIDIA genutzt. Fürs Spielen selbst nicht nötig.
- **AbHub**: NVIDIA dokumentiert den genauen Zweck nicht. Für den Treiber ist sie nicht nötig.
- **NVIDIA-Telemetrie**: Das Entfernen hat keinen Einfluss auf die Funktion des Treibers.
- **Prozess- und Modulüberwachung**: NVIDIA dokumentiert es nicht im Detail. Für Treiber und Spiele ist es nicht nötig.
- **Update.Core**: Um Updates kümmert sich bereits NV Updater.
- **Display.Update**: Um Updates kümmert sich bereits NV Updater.
- **nView Desktop-Manager**: Fensteranordnung und mehrere Bildschirme erledigt Windows selbst.
- **NvDLISR**: NVIDIA dokumentiert den Zweck nicht. Der Name stammt aus Community-Tools. Behalten, außer du weißt sicher, dass du es nicht brauchst.

## Abgleich mit aktuellen Tools

Die Liste wurde mit folgenden Quellen verglichen, weil NVIDIA die Bestandteile des Installers nicht offiziell
dokumentiert:

| Quelle | Wofür genutzt |
|---|---|
| NV Updater (ursprüngliche Optionsliste) | Basis: 24 bestehende Komponenten und ihre Ordnernamen |
| NVCleanstall | Gruppierung der NVIDIA-App-Komponenten (NVIDIA App, MessageBus, Container, Backend, ShadowPlay), Hinweis, dass der Container für die Systemsteuerung nötig ist |
| NVSlimmer / gHacks-Artikel | Abhängigkeiten zwischen GeForce Experience, Backend und Node.js, Hinweis auf frühere Node.js-Sicherheitsprobleme |
| nvidia-update (ZenitH-AT, `optional-components.cfg`) | Abgleich der klassischen Komponentenliste, Prinzip „Abhängigkeiten aus den `.nvi`-Dateien des Pakets lesen“ |
| nvdriver-installer (buswedg) | Ordnernamen neuerer Treiber: `NvApp`, `NvDLISR`, `FrameViewSDK` |

**TinyNvidiaUpdateChecker:** Nicht als Quelle für die Empfehlungen verwendet. Es kennt nur einen „Minimal install“ (nur
der Treiberkern, alles andere entfällt, auch HD-Audio und PhysX) und warnt, dass das für Notebooks nicht taugt. Einzelne
Komponenten oder Abhängigkeiten gibt es dort nicht. Die Voreinstellung *Minimal* auf dieser Seite ist weniger streng,
sie behält HD-Audio, PhysX, NGX und den Container, und Notebook-Teile bleiben auf Notebooks erhalten.

**Neu aufgenommen** (aktuelle Treiber ab etwa Version 566): *NVIDIA App*, *NVIDIA App MessageBus*, *NvDLISR*.
*GeForce Experience* ist als „ältere Treiber“ markiert, weil die NVIDIA App es ersetzt.

**Was ich nicht prüfen konnte, und was das bedeutet:**

- Ich konnte kein aktuelles Treiberpaket öffnen. Die Ordnernamen stammen aus der bisherigen Liste und aus den Tools oben.
  Ein Ordner, den es in deinem Paket nicht gibt, wird beim Installieren übersprungen und im Log vermerkt
  („Directory … does not exist“). Das ist unkritisch.
- Bei `NvApp.MessageBus` und `NvDLISR` ist der Ordnername bzw. Zweck aus Community-Tools übernommen. NVIDIA beschreibt
  sie nicht. Beide sind in der Oberfläche entsprechend vorsichtig beschrieben (`NvDLISR` steht standardmäßig auf „Behalten“).
- Die **Abhängigkeiten sind absichtlich vorsichtig** festgelegt: Ist unklar, ob etwas gebraucht wird, gilt es als
  gebraucht. Dadurch bietet die Seite lieber eine Kombination weniger an, als eine riskante zuzulassen.
- Die Installer-Dateien (`setup.cfg`, `.nvi`) werden **nicht umgeschrieben**. Es werden wie bisher nur Ordner gelöscht.
  Eine Auswertung der echten Abhängigkeiten aus dem entpackten Paket wäre ein möglicher nächster Schritt, braucht aber
  Tests gegen mehrere echte Treiberpakete.

## Technisches

- Neue Einstellungen in `nvu_config.json`: `NvApp`, `NvAppMessageBus`, `NvDLISR` (Wert `true` = entfernen, wie bei den
  übrigen Komponenten). Fehlen sie, gelten sie als „nicht entfernen“. Die alte Einstellung `dchdriver` wird nicht mehr
  verwendet, bleibt aber in der Datei erlaubt, damit alte Konfigurationen weiter laden.
- Die frühere feste Löschliste in `frm_download.vb` ist durch die Komponentenliste ersetzt. Alle 24 bisherigen
  Ordnerzuordnungen werden von einem Test geprüft.
- Tests: `dotnet run --project tests/CoreTests` (Abhängigkeitslogik, Voreinstellungen, Einstellungen, Treiberabfrage).
