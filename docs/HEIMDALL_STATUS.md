# Project Heimdall – Status

Stand: 2026-12-22

Dieses Dokument beschreibt den **Ist-Stand**: was vorhanden ist, welche
Entscheidungen gelten und was gemessen wurde. Künftige Arbeit steht in der
[Roadmap](./ROADMAP.md). Erledigte Arbeitspakete und überholte Entwürfe liegen
im [Archiv](./historical/ARCHIV_Plan_GazeTargeting_2026-12.md).

## 1. Zweck und Leitprinzipien

Ich schaue ohne Nachdenken auf das Objekt, das ich klicken will. Das System
erkennt, welches Objekt das ist, und wird darin **über die Zeit besser**. Der
Klick bleibt manuell. Zusätzlich gleicht das System die Drift des
Webcam-Trackers aus. Beobachtet wurde: Ohne Ausgleich halbiert sich die
Genauigkeit im Lauf einer Sitzung.

Erster Anwendungsfall ist **Slay the Spire II** (rundenbasiert, Latenz
unkritisch, Singleplayer). Als zweites Spielprofil ist **Deep Rock Galactic**
mit einem blickgesteuerten Aim-Lock geplant ([Roadmap, Strang 3](./ROADMAP.md#3-spielprofile-und-deep-rock-galactic)).

Leitprinzipien:
- **Erst messen, dann steuern.** Neue Funktionen laufen zuerst passiv: Die
  Maus bleibt in der Hand, das System beobachtet nur.
- **Alles ist reproduzierbar.** Jede Sitzung wird aufgezeichnet und kann gegen
  neue Algorithmen nachgerechnet werden (Replay).
- **Gelernt wird aus den Klicks, die ich ohnehin mache.** Im Alltag entsteht
  kein zusätzlicher Kalibrierungsaufwand.

## 2. Funktionsumfang

| Bereich | Stand | Abnahme |
|---|---|---|
| **Oberfläche** | WPF ist die einzige Oberfläche, mit Seitenleiste und den Seiten Status, Gaze Correction, Gaze Recorder, Game Bridge, Direct Cursor Control, General Settings, Visual Settings und About. Kalibrierungs-, Datei- und Fehlerdialoge sind WPF. | Praxistest mit Tracker und Spiel am 16.12.2026 bestanden. Einzelne Seiten sind noch praktisch zu prüfen ([Roadmap 1.5](./ROADMAP.md#15-offene-praxisprüfungen)). |
| **Tracking und Cursor** | `TrackingSession` (UI-unabhängig) bündelt Beam-Verbindung, Polling, Frische, Recovery, Cursor-Sicherheit und Bewegung. `CursorController` mit Velocity-Deadzone und confidence-adaptivem Kalman-Filter. Pause- und Halt-Taste; optionaler Tastaturklick. | Automatisierte Tests; Praxistest bestanden. |
| **Blickkorrektur** | Statische 25-Punkt-Kalibrierung (`CalibrationModel`, quadratische Regression) oder unabhängige manuelle X/Y-Korrekturkurven. Eine Kalibrierung gilt für einen Bildschirm; ein Layoutwechsel schaltet sie ab. | Praxistest bestanden. |
| **Gaze Recorder** | Beam-Samples mit SDK- und lokalem Zeitstempel sowie Head Pose als JSONL; optional mit Spielereignissen. | Abgenommen: Aufnahme über 2:39 min mit ca. 98 Hz, ohne verworfene Einträge, größte Sample-Lücke ca. 23 ms. |
| **Fixationsdetektor** | I-DT-Detektor (`FixationDetector`) mit Tests auf synthetischen und aufgezeichneten Daten. | Abgenommen; die Schwellen sind noch nicht gegen manuelle Labels validiert. |
| **StS2-Mod-Bridge** | `mod/Sts2GazeBridge` sendet UI-Snapshots (Rechtecke, Zustand, Zielmodus) und Klicks mit heuristischer Klick-/Drag-Erkennung. | Teilweise geprüft: Rechtecke und mehrere Klick-IDs manuell geprüft; kurze Klicks sowie Drag-/Haltegesten an einem Kampf-Element beobachtet. |
| **Game Bridge** | UDP-Empfang mit Validierung, Diagnose-Overlay, experimentelle blickbasierte Zielauswahl mit Rotation per Hotkey; Zielklicks und Aim-Follow nur nach ausdrücklicher Aktivierung und nie während einer passiven Aufnahme. Overlays und Auswahl-Hotkeys sind geprüfte Win32-Dienste (klickdurchlässig, nicht aktivierend). Das Profil-Dropdown zeigt nur StS2; Hinzufügen und Löschen sind Platzhalter. | Overlays, Klickdurchlässigkeit, Hotkeys und DPI am 16.12.2026 praktisch geprüft. |
| **Visual Settings** | Overlay-Profile mit Farben, Transparenz, Rahmenbreite und Eckenradius, schematischer Live-Vorschau und eigenem Speicherablauf; das aktive Profil wird in der Game Bridge gewählt. | Am Gaming-PC noch manuell zu prüfen. |
| **Replay-Tool** | `tools/Replay` spielt Sitzungen ab und vergleicht Baselines und Driftmodelle; Ausgabe als CSV. | Explorativ genutzt (Abschnitt 7). |
| **Deep Rock Galactic** | Nur geplant. `mod/DrgGazeBridge/` enthält eine README. | – |

Die Driftmodelle und das Kandidaten-Ranking laufen bisher **nur im Replay**
bzw. in der experimentellen Auswahl. Eine validierte Live-Driftkorrektur gibt
es noch nicht.

## 3. Architektur

Die Übersicht mit Detailansichten steht im
[Architekturdiagramm](./diagramme/ARCHITEKTUR.md). Datenfluss im Kern:

```
 Beam Eye Tracker ──► GazeRecorder (eigener Thread) ──┐
                                                      ├─► SessionLog (JSONL)
 Slay the Spire II                                    │         │
   └─ Sts2GazeBridge (Mod) ── UDP localhost ──► GameBridge ─────┘         │
        · UI-Snapshots (Rechtecke, Zustand)                                ▼
        · Klick-Events (getroffenes Element)                      Replay-Tool (Konsole)

 Live:    Rohblick → Kalibrierung/Korrektur → CursorController → Windows-Cursor
 Live:    Rohblick → FixationDetector → Kandidatenauswahl → Auswahl-Overlay (opt. Zielklick)
 Replay:  Rohblick → Kalibrierung → Driftmodell → Fixation → Kandidaten-Ranking → Metriken
```

Laufzeitpfad und Replay-Tool nutzen teilweise **denselben Code**
(`src/Targeting/`); nur die Eingabe unterscheidet sich (live oder Logdatei).
`ApplicationServices` bündelt den Bootstrap für Einstellungen, Kalibrierung,
Hotkeys, Tracking, Recorder und Game Bridge.

### Repo-Struktur

```
src/                  App-Code, nach Aufgaben gruppiert
  GameBridge/         Empfang, Laufzeit, Auswahl, Overlays, Hotkeys
  Targeting/          Zielauswahl und Replay-Logik (Namespace EyeTrackerMouse.Targeting)
  Recording/          Gaze- und Spielereignisse aufzeichnen
  Tracking/           Beam-Anbindung, Filter, Cursor
  Calibration/        Kalibrierung und manuelle Korrektur
  Settings/, Input/   Einstellungen, Windows-Eingabe
  UI/                 WPF-Seiten und -Dialoge
docs/                 Roadmap, Status, Diagramme, Untersuchungen, Archiv
mod/Sts2GazeBridge/   Godot/C#-Mod (eigene .csproj, net9.0, gegen die Spiel-DLLs gebaut)
mod/DrgGazeBridge/    geplante UE4SS-C++-Mod für Deep Rock Galactic
tools/Replay/         Konsolenprojekt: Sessions abspielen, Metriken, CSV-Export
tests/                Tests ohne Test-Framework
```

`EyeTrackerMouse.csproj` schließt `tests\**`, `mod\**` und `tools\**` per
`<Compile Remove=... />` aus.

## 4. Geltende Entscheidungen

1. **Slay the Spire II zuerst.** Das Spiel basiert auf Godot (C#) und hat einen
   offiziellen Mod-Loader (Harmony-Hooks, Steam Workshop seit Patch
   0.107/0.108).
2. **Kandidaten und Labels kommen aus einer Mod, nicht aus Bildanalyse.** Die
   Mod liefert die exakten Bildschirm-Rechtecke der klickbaren Elemente samt
   Spielzustand und meldet bei jedem Klick das getroffene Element. Vision (OCR,
   YOLO) kommt erst für Spiele ohne Mod-Zugang.
3. **Lernen passiv (Open Loop).** Kein Cursor-Snapping, solange gelernt wird;
   sonst lernt das System aus Klicks, die seine eigenen Fehler verzerren.
4. **Klick manuell.** Der Klick ist das Label.
5. **Drift-Kompensation von Anfang an mitmessen**, mit und ohne Ausgleich in
   jedem Auswertungslauf.
6. **Auswertung prequential (test-then-train):** Jeder Klick wird mit einem
   Modell vorhergesagt, das nur frühere Klicks kennt.
7. **Spielprofile statt Sonderfälle.** Spielspezifisches (Prozess, Protokoll,
   Zielauswahl, Aktion, Hotkeys) gehört in ein Profil; Empfang,
   Sicherheitszustände, Overlays und Aufzeichnung bleiben gemeinsam.
8. **DRG: Heimdall wählt, die Mod zielt** (Empfehlung, Bestätigung in D0).
   Heimdall bestimmt aus dem Blick das Ziel und sendet nur dessen Id; die Mod
   dreht die Kamera framesynchron. Damit entfallen Maussensitivität,
   Raw-Input-Eigenheiten und der 25-ms-Takt der App.
9. **DRG-Aim-Lock nur im Solo-Spiel bzw. privat mit Modded-Save.** Er ist eine
   spielbeeinflussende Hilfe; die Mod verweigert ihn außerhalb dieses Rahmens.
10. **WPF ist die einzige Oberfläche.** WinForms bleibt nur als Abhängigkeit
    für Windows-APIs (Monitorinformationen, Tastaturtypen, `NativeWindow`),
    native Game-Bridge-Overlays und message-only-Hotkey-Fenster. Begründung
    und Vergleich der Alternativen: Archiv.
11. **Piktogramme: Lucide** über
    [MahApps.Metro.IconPacks.Lucide 6.2.1](https://www.nuget.org/packages/MahApps.Metro.IconPacks.Lucide/6.2.1)
    (MIT; die Lucide-Icons stehen unter ISC). Hinweise in
    [`THIRD_PARTY_NOTICES.txt`](../THIRD_PARTY_NOTICES.txt), die beim Build
    mitkopiert wird; ein Release-Paket ist gesondert zu prüfen.
12. **Eigener Code unter MIT.** Rechte Dritter: [Lizenzanalyse](./LIZENZ_ANALYSE.md).

## 5. Oberfläche: Gestaltung und Regeln

**Farbschema:** dunkles Flat Design mit Hintergrund `#11141C`, Seitenleiste
`#191E27`, Karten `#222832`, heller Schrift `#F3F4F7` und dem goldgelben
Hauptakzent `#E8B94F`. Der aktive Menüpunkt und Warnhinweise verwenden
abgestimmte hellere Goldtöne. Das Auge-Cursor-Logo erscheint in der
Navigation und als Symbol für Fenster, Taskleiste und ausführbare Datei
(ICO-Datei mit mehreren Größen).

**Gestaltungsregeln:**
- Icons stets mit Text kombinieren; Status und Fehler nicht allein über Farbe
  vermitteln.
- Lesbare Kontraste, Tastaturbedienung, DPI-Skalierung und genügend Platz bei
  kleinerem Fenster beachten. Fokusrahmen verändern das Layout nicht.
- Das bestehende helle Thema und gespeicherte Einstellungen nicht ohne
  ausdrückliche Entscheidung entfernen.

**Sicherheitsregeln:** Pausen-, Fokus-, Frische- und Aufnahmesperren sowie
Fehleranzeigen bleiben erhalten. Eine Änderung der Navigation darf nicht
unbeabsichtigt Eingaben aktivieren. Konfigurationsseiten und modale Dialoge
sperren Cursor-Eingaben; Zielklicks bleiben Opt-in und sind während passiver
Aufnahmen deaktiviert.

## 6. Schnittstelle zur StS2-Mod

- UDP an `127.0.0.1:47321`, ein JSON-Objekt pro Datagramm, Art im Feld `"k"`.
- `ui`: `screen`, `win` (x, y, w, h, scale), `nodes` (id, cls, rect
  [x, y, w, h], z, enabled, hovered, optional flags) und optional `aim` (id,
  target_type, targets). Die Mod sendet etwa 30 Snapshots pro Sekunde.
- `click`: `screen`, `btn`, `cursor` [x, y], `node_id`, optional `is_drag`.
- Höchstens 1000 Nodes; ungültige Nachrichten werden gezählt und verworfen.
  Maßgeblich sind [GameBridge.cs](../src/GameBridge/GameBridge.cs) und
  [BridgeMessages.cs](../mod/Sts2GazeBridge/BridgeMessages.cs).
- Koordinaten sind Bildschirm-Pixel (Fensterposition, Skalierung und DPI
  umgerechnet).
- **Zeitstempel:** Gaze-Samples und empfangene Spielereignisse erhalten lokale
  `Stopwatch`-Ticks; die Frequenz steht im Session-Header. Der SDK-Zeitstempel
  wird separat gespeichert und nicht mit der lokalen Uhr gleichgesetzt. Bei
  der Mod ist die lokale Empfangszeit nur eine Näherung der Ereigniszeit;
  UDP-Verzögerungen und -Verluste bleiben möglich.

## 7. Messstand

**09.12.2026, explorativ:** Ausgewertet wurden drei Runs mit denselben 159
auswertbaren Klicks bei 150 ms Vorlauf. Top-1-Treffer:

| Variante | Top-1 |
|---|---|
| Rohblick | 116/159 |
| Steady Start (statische Kalibrierung) | 95/159 |
| Gaze Map | 112/159 |
| Head Compass | 112/159 |
| Raw Drift Compass (Driftmodell direkt auf dem Rohblick) | 122/159 |
| Raw Drift Pilot (Driftmodell direkt auf dem Rohblick) | 121/159 |

- Roh- und kalibrierte Fixationen werden getrennt erkannt; gewertet wird nur
  ihre Schnittmenge.
- Gaze Map trifft bei 12 Klicks allein, der Rohblick bei 16.
- Raw Drift Compass trifft bei 10 Klicks allein, der unveränderte Rohblick
  bei 4. Pro Run ergibt das +1, +6 und −1 Treffer.
- Die Modelle laufen nur im Replay und verwenden ausschließlich frühere Klicks.
- Das ist ein explorativer Hinweis, **kein belastbarer Wirksamkeitsnachweis**.
  Die Abnahme folgt in [Roadmap Strang 2](./ROADMAP.md#2-zielerkennung-slay-the-spire-2).

Weitere Untersuchungen: [Gaze-Drift](./UNTERSUCHUNGEN_Gaze_Drift.md).

## 8. Konventionen für Mitentwickler

- Stil des Bestands: `namespace EyeTrackerMouse;` (file-scoped),
  `internal sealed class`, `record`/`record struct` für Daten, `Nullable` und
  `ImplicitUsings` aktiv.
- Neue Logik **ohne WinForms-/WPF-Abhängigkeit** in `src/Targeting/`, damit
  Replay-Tool und Tests sie ohne UI nutzen können.
- Nichts Blockierendes auf dem UI-Thread. Gaze-Erfassung und Logging laufen
  auf eigenen Threads, Übergabe per `Channel<T>`.
- Dateien atomar schreiben (temporäre Datei, dann `File.Move`).
- Tests im Stil von `tests/Program.cs` (eigene `Check`/`Expect`-Helfer, keine
  Test-Frameworks).
- Mathe (RLS, Kalman, Bayes) als reine Funktionen/Klassen mit Unit-Tests auf
  kleinen, festen Beispieldaten.
- Ein Commit pro Roadmap-Schritt; Abnahmekriterien in die Commit-Beschreibung.
- Keine neuen Abhängigkeiten ohne Absprache.
- Dokumentation: Künftiges in die [Roadmap](./ROADMAP.md), Ist-Stand hierher,
  Erledigtes und Überholtes nach [`historical/`](./historical/).

## 9. Quellen

- Beam Eye Tracker SDK: https://docs.beam.eyeware.tech/api_overview.html
- Slay the Spire II Modding (ModSmith): https://cpimhoff.github.io/Sts2-ModSmith/docs/setup/manual.html
- BaseLib: https://github.com/Alchyr/BaseLib-StS2
- Modding-Tutorial: https://github.com/fresh-milkshake/Modding-Tutorial
