# Archiv: Plan Gaze-Zielerkennung, erledigte Arbeit bis Dezember 2026

Archiviert am 2026-12-22 aus dem früheren `docs/PLAN_GazeTargeting.md`. Dieses
Dokument wird **nicht mehr gepflegt**. Es hält erledigte Arbeitspakete,
Entscheidungsgrundlagen und überholte Entwürfe fest, damit sie nachvollziehbar
bleiben.

Aktuelle Dokumente:
- [Roadmap](../ROADMAP.md): künftige und offene Arbeit
- [Status](../HEIMDALL_STATUS.md): Ist-Stand, Entscheidungen, Messstand

Pfade und Bezeichnungen entsprechen dem Stand zur Zeit der jeweiligen Arbeit.
„Bundle“ und die Abschnittsbuchstaben A–F beziehen sich auf die alte
Gliederung.

## 1. Erledigte Arbeitspakete: Grundlagen und Oberfläche

### A. Lizenz-Check (erledigter Teil)

- [x] Projektdateien, direkte Abhängigkeiten und versionierte Assets gesichtet
  und den vorläufigen Befund dokumentiert ([Lizenzanalyse](../LIZENZ_ANALYSE.md)).
- [x] MIT als Lizenz für den eigenen Projektcode gewählt.

### C. Projektordnerstruktur aufräumen

- [x] Bestehende Ordner und Dateien gesichtet und anhand der Systemübersicht
  eine Struktur für Code, Dokumentation, Tests, Werkzeuge und Mod vorgeschlagen.
- [x] Zusammengehörige Dateien behutsam verschoben; Aufzeichnungen,
  Nutzerdaten und generierte Dateien nicht ungeprüft gelöscht.
- [x] Projektdateien, Skripte und Dokumentationslinks an geänderte Pfade
  angepasst.
- [x] App, Mod und Tests nach der Umstrukturierung gebaut bzw. ausgeführt und
  die Dokumentation aktualisiert.

### D. UI-Konzept und Technologiewahl

- [x] Wesentliche Nutzeraufgaben und Navigation skizziert; Debug- und
  experimentelle Funktionen für einen separaten Developer-Bereich vorgesehen.
- [x] WinForms und Alternativen verglichen (Aufwand, Wartbarkeit,
  Overlay-Unterstützung, Lizenzen); Entscheidung vor dem Umbau getroffen.
- [x] Open-Source-Piktogramm-Sammlungen und ihre Lizenzen geprüft.
- [x] Flat Design im Dark Mode mit Goldgelb als Akzentfarbe entworfen.
- [x] Ansichten für Keybindings, Game Bridge mit Profilauswahl und
  Visual-Einstellungen mit Overlay-Vorschau skizziert.

#### Technologievergleich – Entscheidung: WPF

| Option | Stärken | Aufwand und Risiken für dieses Projekt |
|---|---|---|
| **WinForms** | Bereits im Einsatz; Windows-Anbindung, Tests und Overlays bleiben erhalten. Keine neue UI-Abhängigkeit. | Flat Design und einheitliches Styling benötigen eigene Arbeit; native Controls sind nicht beliebig gestaltbar. |
| **WPF** | XAML, Vorlagen und vektorbasierte Darstellung erleichtern ein konsistentes Design; Windows-only wie die heutige App. | Fenster, Steuerung und UI-Tests müssten schrittweise angepasst werden. Transparente, klickdurchlässige Overlays und Hotkeys zunächst unverändert behalten oder separat nachweisen. |
| **WinUI 3** | Moderne Windows-Oberfläche und Fluent Controls. | Andere Fenster-, Layout- und Deployment-Modelle; zusätzlicher Migrations- und Integrationsaufwand. Overlay- und Hotkey-Verhalten müsste separat geprüft werden. |
| **Avalonia** | XAML-artiges Styling, plattformübergreifendes UI-Framework. | Neue Abhängigkeit und UI-Migration; die bestehende Windows-Eingabe und das Spiel-Overlay würden dadurch nicht automatisch plattformübergreifend. |

Der Open-Source-Code von WinForms, WPF, Windows App SDK und Avalonia steht
jeweils unter MIT; für tatsächlich verwendete Pakete, Runtime-Bestandteile
und Zusatzprodukte gelten gegebenenfalls separate Bedingungen. Die
Beam-SDK- und Spiel-Lizenzen bleiben unabhängig von der UI-Wahl bestehen.

**Entscheidung:** WPF wurde die einzige Anwendungsoberfläche. Das frühere
WinForms-Hauptfenster und sein `--winforms`-Startpfad wurden in Bundle 4
entfernt; die Anwendung startet ohne verstecktes Backend und ohne
`WindowsFormsHost`. WinForms blieb nur als Abhängigkeit für
Windows-spezifische APIs, native Game-Bridge-Overlays und
message-only-Hotkey-Fenster. Diese Dienste bewahren Klickdurchlässigkeit,
nicht aktivierende Darstellung und globales Hotkey-Routing.

**Quellen:** [WinForms](https://learn.microsoft.com/en-us/dotnet/desktop/winforms/overview/),
[WPF](https://learn.microsoft.com/en-us/dotnet/desktop/wpf/overview/),
[WinUI-Migration](https://learn.microsoft.com/en-us/windows/apps/get-started/line-of-business/migrate-winforms-patterns),
[Avalonia](https://avaloniaui.net/avalonia).

#### Piktogramme

| Sammlung | Stil | Lizenz und Bedingung |
|---|---|---|
| [Lucide](https://lucide.dev/icons/) | Einheitliche Linien-Icons; Empfehlung für den Entwurf | [ISC](https://lucide.dev/license); einige von Feather abgeleitete Icons zusätzlich mit MIT-Hinweis. Copyright- und Lizenztexte bei Übernahme beilegen. |
| [Material Symbols](https://fonts.google.com/icons) | Umfangreiche Symbolsammlung | [Apache 2.0](https://github.com/google/material-design-icons/blob/master/LICENSE); Hinweise und Bedingungen bei Übernahme prüfen und beilegen. |

Gewählt wurde Lucide über MahApps.Metro.IconPacks.Lucide 6.2.1.

#### Navigations- und Layoutentwurf (Konzept)

![WPF-Entwurf von Project Heimdall mit goldgelben Akzenten](../bilder/project-heimdall-ui-entwurf.png)

Die Abbildung zeigt den separaten WPF-Demonstrator mit Stand 13.12.2026. Seine
Navigation wechselte zwischen Beispielseiten; Werte, Schalter und Aktionen
waren nicht mit der Anwendung, Beam oder dem Spiel verbunden. Der Quelltext
des Demonstrators lag nur im Sitzungsordner.

```text
┌─────────────────────────────────────────────────────────────────────┐
│ Project Heimdall         Beam: Verbunden   Game Bridge: Verbunden    │
│                          Cursor: Pausiert  [Aktivieren / Pausieren] │
├───────────────┬─────────────────────────────────────────────────────┤
│ Übersicht     │  SPIEL                                               │
│ Keybindings   │  Spielprofil  [ Slay the Spire 2              v ]   │
│ Game Bridge   │  Verbindung  [ Starten / Stoppen ]                  │
│ Visual        │                                                     │
│ Developer     │  ZIELAUSWAHL                                        │
│               │  Status / Hinweise                                  │
│               │  [ Auswahltest starten ] [ Zielklicks aktivieren ]   │
│               │  Zielklicks: Aus – nur nach ausdrücklicher Freigabe │
└───────────────┴─────────────────────────────────────────────────────┘
```

Konzipierte Bereiche (die umgesetzte Navigation weicht ab, siehe Status):

| Bereich | Inhalt |
|---|---|
| **Übersicht** | Beam-Verbindung, Trackingzustand, Cursor aktiv/pausiert, Fehler und Pause/Aktivieren; Zugriff auf Kalibrierung. |
| **Keybindings** | Pause, Klick links/rechts und Auswahlrotation mit Konfliktprüfung und verständlichen Hinweisen. |
| **Game Bridge** | Spielprofil, Verbindungsstatus und Start/Stopp; Zugriff auf den Zielauswahltest. Zielklicks separat und ausdrücklich zu aktivieren. |
| **Visual** | Overlay-Vorschau sowie Farbe, Transparenz, Linienbreite und Breite des äußeren Verlaufs. |
| **Developer** | Recorder und Replay-Hinweise, detaillierte Spielereignisse, Diagnose-Overlay, Filterparameter, manuelle Kurven und experimentelle Einstellungen. |

### E. Overlay (erledigter Teil)

- [x] WPF: Overlay-Profile unter „Visual Settings“ mit Farben, Transparenz,
  Rahmenbreite und Eckenradius bearbeiten und mit schematischer Live-Vorschau
  darstellen. Ein eigener Speicherablauf unterscheidet neue Profile von
  Änderungen; das aktive Profil wird in der Game Bridge ausgewählt.

### F. Oberfläche umsetzen und WPF-Migration

- [x] WPF-Anwendung mit Seitenleiste und nativen WPF-Seiten; Startzustand,
  Navigation und geordnetes Schließen automatisiert geprüft.
- [x] Statusseite mit Trackingstatus, Bewegungsmodus und Cursorsteuerung. Das
  Dashboard visualisiert SDK-Verbindung, frische Blickdaten, Cursorstatus,
  Roh- und korrigierten Blickpunkt auf den virtuellen Desktop-Grenzen sowie
  aktive Filter und Recovery. Startzustand, Trackingverlust, Recovery,
  veraltete Daten und Koordinatenabbildung isoliert geprüft.
- [x] Gaze Recorder nativ an Recorder und Sicherheitsprüfungen angebunden;
  Ordner, Optionen, Status und Sperrzustände isoliert getestet. Eingaben,
  Auswahl, Scrollleisten und Fokusrahmen im dunklen Schema; Fokusrahmen
  verändern das Layout nicht (isoliert getestet).
- [x] Game Bridge nativ mit Piktogrammen und Sicherheitsprüfungen; die
  Elementliste ist zunächst ausgeblendet, per Schaltfläche einblendbar und
  wird ohne vollständigen Neuaufbau aktualisiert. Profil-Dropdown mit dem
  vorhandenen Spiel; Hinzufügen/Löschen als gekennzeichnete Klickdummys.
  Listenaktualisierung und Sperren automatisiert geprüft.
- [x] Gaze Correction mit WPF-Bedienelementen und interaktiven Vorschauen;
  Entwürfe, Moduswechsel, Parameter, Navigation, Pausenzustand,
  Vorschaugrößen und Scroll-Beschneidung automatisiert geprüft.
- [x] General Settings nach Eingabe, Tracking, Filtern, Overlay und
  Darstellung gruppiert; Profil-Roundtrip, Validierung, Entwürfe und
  Aufnahmesperre automatisiert geprüft. Dunkler WPF-Farbdialog mit
  Farbfläche, RGB-Reglern und Hex-Eingabe; Abbrechen verwirft die Auswahl.
- [x] Oberfläche vollständig nach WPF migriert, Titelleiste angepasst,
  Windows-Funktionen und Sicherheitsmechanismen beibehalten. Zwischenschritte:
  - [x] Aufnahme- und Game-Bridge-Kern, Sicherheitszustände und
    Einstellungen von WinForms-Bedienelementen getrennt; Auswahl-Hotkeys über
    ein separates Nachrichtenfenster angebunden.
  - [x] Game-Bridge-Aktualisierung, Hotkey-Verarbeitung und
    Overlay-Koordination aus dem WinForms-Control herausgelöst.
  - [x] Game-Bridge-Status und Bedienzustand direkt an WPF angebunden.
  - [x] Game-Bridge-Timer vom WinForms-Timer gelöst und automatisiert geprüft.
  - [x] Game-Bridge-Overlays über Schnittstellen vom Ablauf abgegrenzt.
  - [x] Klickdurchlässige Darstellung und Fokusverhalten der nativen Overlays
    im echten Spiel und bei verschiedenen DPI-Werten am 16.12.2026 geprüft.
  - [x] Beam-Verbindungslebenszyklus und Bildschirmgrenzen in einen
    eigenständigen Dienst ausgelagert; bei Displaywechsel bleibt die
    abgetrennte Verbindung bis zum Ende der Aufnahme erhalten.
  - [x] Tracking-Samples unabhängig vom Hauptfenster eingelesen; Frische,
    Verlust und SDK-Fehler ausgewertet.
  - [x] Tracking-Timer vom WinForms-Timer gelöst.
  - [x] Sicherheitsentscheidungen bei Trackingverlust und Wiederaufnahme
    einschließlich Klickfreigabe in den gemeinsamen Cursor-Zustand verlagert.
  - [x] Cursorbewegung mit Halt-Taste, Filter-Reset und Fehlerweitergabe aus
    dem Hauptfenster gelöst.
  - [x] Tracking-, Blick- und Cursor-Aktionstexte gemeinsam verwaltet.
  - [x] Blickpunkt-Anzeigezustand und Frischeprüfung aus dem Hauptfenster
    gelöst.
  - [x] Prüfung des Bildschirmlayouts in einen eigenen Dienst ausgelagert.
  - [x] Seitenauswahl in einen gemeinsamen Navigationszustand verlagert.
  - [x] SDK-Verbindungsanzeige in einen gemeinsamen Zustand verlagert.
  - [x] Cursor-Eingaben bei Konfigurationsseiten und modalen Dialogen über
    einen gemeinsamen Gate-Zustand gesperrt; verschachtelte Dialoge geben die
    Sperre erst nach dem letzten Schließen frei.
  - [x] Tracking-Verbindung, Polling, Frische, Cursor-Sicherheit und Bewegung
    in einer UI-unabhängigen `TrackingSession` gebündelt.
  - [x] **Bundle 1 – Laufzeit und Tracking-Sicherheit:** `TrackingSession`
    und gemeinsame Cursor-/Klick-/Hotkey-Sicherheitslogik aus `MainForm`
    herausgelöst; Pause-Hotkey mit Registrierungs-Rollback am jeweiligen
    Einstieg; Tracking-Status und Befehle zustands-/ereignisbasiert.
  - [x] **Bundle 2 – WPF als eigenständige Anwendung:** gemeinsamer Bootstrap
    (`ApplicationServices`); WPF-Start ohne verstecktes WinForms-Hauptfenster
    und `WindowsFormsHost`; Lebenszyklus, Fehlerbehandlung und geordnetes
    Schließen vereinheitlicht; Release-Build und Integrationstests.
  - [x] **Bundle 3 – Dialoge und native Fenster:** Kalibrierung und
    Kalibrierungs-Overlay als modale, monitorfüllende WPF-Fenster mit
    Per-Monitor-DPI-Transformation; Game-Bridge-Overlays und
    message-only-Hotkeys als geprüfte Win32-Dienste mit Regressionstests.
  - [x] **Bundle 4 – Integration und Freigabe:** WinForms-UI und
    `--winforms`-Startpfad entfernt, Dokumentation bereinigt, WPF-only- und
    native Overlay-/Hotkey-Regressionen automatisiert getestet. Praxistest mit
    Tracker und Spiel, Kalibrierung, Klickdurchlässigkeit, Hotkeys,
    verschiedenen DPI-Werten und Schließen während einer aktiven Aufnahme am
    16.12.2026 bestanden.

Die Bundles liefen in der Reihenfolge 1 → 2 → 3 → 4 nach der Arbeitsregel, die
jetzt allgemein in der Roadmap steht.

## 2. Erledigte Schritte: Zielerkennung

- [x] **Schritt 0 – GazeRecorder:** Beam-Samples mit SDK- und lokalem
  Zeitstempel sowie Head Pose als JSONL. Aufnahme über 2:39 min geprüft: ca.
  98 Hz, keine verworfenen Einträge, größte Sample-Lücke ca. 23 ms.
- [x] **Schritt 1 – Fixationsdetektor:** I-DT-Detektor mit Tests auf
  synthetischen und aufgezeichneten Daten.
- [x] **Schritt 2 – Mod-Bridge (Teil):** Rechtecke und mehrere Klick-IDs
  manuell geprüft; eine separate 2-Pixel-Messung entfällt. Kurze Klicks sowie
  Drag-/Haltegesten an einem Kampf-Element beobachtet.

## 3. Überholt: Ausgangslage im Repo (Commit `1743a81`)

Befund vor Beginn der Arbeiten. Viele Punkte sind inzwischen geändert (WPF statt
WinForms, `TrackingSession` statt `MainForm.Poll()`, Recorder mit ca. 98 Hz).

| Thema | Stand | Folge für den Plan |
|---|---|---|
| Stack | C#, WinForms, .NET 11, Beam SDK 2.3.0 (`BeamTrackingClient`) | Neue Module ebenfalls C#, kein Python-Daemon nötig |
| Gaze-Polling | `MainForm.Poll()` auf dem UI-Thread, `Timer` mit 20 ms Intervall | Maximal 50 Hz, UI-Thread-Jitter. Recorder bekommt eigenen Thread mit `Stopwatch` und nutzt `state.TimestampInSeconds` des SDK |
| Korrektur | `CalibrationModel`: statisch, 25 Punkte, quadratische Regression (6 Terme je Achse), Fit per QR | Wird die **Basiskorrektur**. Die Drift-Kompensation legt sich als zweite, lernende Schicht darüber |
| Cursor | `CursorController`: Velocity-Deadzone, Kalman (Confidence-adaptiv), setzt Cursor bei jedem Sample | Für die passive Phase bleibt die Cursorsteuerung pausiert; die Pipeline wird später für Snapping wiederverwendet |
| Head Pose | Wird in `GazeVector3DProcessor` benutzt | Kopfhaltung steht als Merkmal für die Drift-Kompensation bereit |
| Klick | `KeyboardClick` (optional), sonst echte Maus | Für Labels zählt der echte Mausklick |
| Accuracy-Test | `accuracytest/gaze_test_*.json`: `filtered_x/y` stehen auf 0, mittlerer Fehler 915 px | Test erfasst die gefilterten Werte offenbar nicht; nicht als Baseline verwenden, der neue Recorder ersetzt ihn |
| Doku | Mehrere ältere Markdown-Dateien im Repo-Root | Neue Doku unter `docs/`, Altes nach `docs/historical/` |
| Bildschirm | Eine Kalibrierung gilt nur für einen Bildschirm, Layoutwechsel schaltet sie ab | Erste Version: ein Monitor, Spiel im Vollbild oder randlos auf diesem Monitor |

## 4. Überholt: ursprünglicher Datenformat-Entwurf

Der erste Entwurf vor der Implementierung; das tatsächliche Schema weicht ab
(siehe Status, Abschnitt 6, und den Recorder-Code).

```jsonc
// gaze
{"k":"gaze","t":123456.2,"sdk_t":98.431,"x":812.3,"y":455.9,"conf":"High","head":[x,y,z,yaw,pitch,roll]}

// ui snapshot (bei Änderung, mindestens 10 Hz)
{"k":"ui","t":123460.0,"screen":"combat","win":{"x":0,"y":0,"w":1920,"h":1080,"scale":1.0},
 "nodes":[{"id":"card_3","cls":"Card","rect":[640,720,180,260],"z":12,"enabled":true,
           "hovered":false,"flags":{"playable":true,"needs_target":true}}]}

// click (von der Mod, mit dem vom Spiel getroffenen Node)
{"k":"click","t":123790.4,"btn":"left","cursor":[705,801],"node_id":"card_3","screen":"combat"}

// mouse (aus der App, 100 Hz, für Bewegungsbeginn)
{"k":"mouse","t":123500.0,"x":690,"y":812}
```

Damals vorgesehene Prüfung der Koordinaten: Die Mod meldet das Rechteck eines
Buttons, die App malt einen Rahmen darüber.
