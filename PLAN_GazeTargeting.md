# Plan: Gaze-Zielerkennung mit lernender Drift-Kompensation

Stand: 2026-12-06 · Recorder, Fixationsdetektor und vorläufige Mod-Bridge implementiert; gemeinsame Runs stehen aus.
Ablageort im Repo (Vorschlag): `docs/PLAN_GazeTargeting.md`

## 0. mögliche nächste Schritte = Ideensammlung

1. SysML Blockdiagramm des kompletten Systems zum besseren Verständnis welche Module welche Abhängigkeiten haben.
2. Overlay Rahmen mit transparentem Verlauf nach außen über ca. 10 px und entfernen der Zahl oben Links am Rahmen
3. Benutzeroberfläche aufs Wesentliche reduzieren und etwas hübsch machen. hier wäre spannend welche unterschiedlichen Möglichkeiten es gibt das UI zu bauen. 
 - hinzufügen von Piktogrammen (gibt's da vielleicht open source Piktogramm Datenbanken?)
 - Gesamte Oberfläche im Flat Design dark mode mit Orange als Akzentfarbe z.B. für Graphen oder Piktogramme
wesentliche Features:
 - Keybindings: Einstellen der Click  und Rotation tasten.
 - GamenBridge mit Profilauswahl (derzeit nur Slay the Spire II
 - Visual: Overlay konfigurieren (Farbe Transparenz, Linienbreite, dicke des transparenten Verlaufs nach außen mit Vorschau 
 - Alle anderen Features können in den Developer Bereich verschoben werden
Developer Bereich mit Debug und experimentellen Features

4.Lizenz-Check des Projektes.
 - welche haben wir benutzt? 
 - welche Auswirkungen hat das?


## 1. Ziel

Ich schaue ohne Nachdenken auf das Objekt, das ich klicken will. Das System erkennt, welches Objekt das ist, und wird darin **über Zeit besser**. Der Klick bleibt manuell. Zusätzlich kompensiert das System den Drift des Webcam-Trackers automatisch (beobachtet: ohne Kompensation halbiert sich die Genauigkeit über die Sitzung).

Erster Anwendungsfall: **Slay the Spire II** (rundenbasiert, Latenz unkritisch, Singleplayer). Später andere Spiele und Desktop.

Leitprinzipien:
- Erst messen, dann steuern. Phase 1 läuft passiv: die Maus bleibt in der Hand, das System beobachtet nur.
- Alles ist reproduzierbar: jede Sitzung wird aufgezeichnet und kann gegen neue Algorithmen nachgerechnet werden (Replay).
- Gelernt wird aus den Klicks, die ich ohnehin mache. Kein zusätzlicher Kalibrierungsaufwand im Alltag.

## 2. Ausgangslage im Repo

Befunde aus dem aktuellen Stand (Commit `1743a81`):

| Thema | Stand | Folge für den Plan |
|---|---|---|
| Stack | C#, WinForms, .NET 11, Beam SDK 2.3.0 (`BeamTrackingClient`) | Neue Module ebenfalls C#, kein Python-Daemon nötig |
| Gaze-Polling | `MainForm.Poll()` auf dem UI-Thread, `Timer` mit 20 ms Intervall | Maximal 50 Hz, UI-Thread-Jitter. Recorder bekommt eigenen Thread mit `Stopwatch` und nutzt `state.TimestampInSeconds` des SDK |
| Korrektur | `CalibrationModel`: statisch, 25 Punkte, quadratische Regression (6 Terme je Achse), Fit per QR | Wird die **Basiskorrektur**. Die Drift-Kompensation legt sich als zweite, lernende Schicht darüber und nutzt dieselbe Idee (Klick als Label) |
| Cursor | `CursorController`: Velocity-Deadzone, Kalman (Confidence-adaptiv), setzt Cursor bei jedem Sample | Für Phase 1 (passiv) bleibt Cursorsteuerung pausiert. Die Pipeline wird später für Snapping wiederverwendet |
| Head Pose | Wird in `GazeVector3DProcessor` benutzt | Kopfhaltung steht als Feature für die Drift-Kompensation bereit |
| Klick | `KeyboardClick` (optional), sonst echte Maus | Für Labels zählt der echte Mausklick |
| Accuracy-Test | `accuracytest/gaze_test_*.json`: `filtered_x/y` stehen auf 0, mittlerer Fehler 915 px | Der Test scheint die gefilterten Werte nicht zu erfassen. Nicht als Baseline verwenden, der neue Recorder ersetzt ihn |
| Doku | Mehrere ältere Markdown-Dateien im Repo-Root (`ACCURACY_IMPROVEMENTS.md` ist als "Historical document" markiert) | Neue Doku unter `docs/`, Altes bei Gelegenheit dorthin verschieben |
| Bildschirm | Eine Kalibrierung gilt nur für einen Bildschirm, Layoutwechsel schaltet sie ab | Erste Version: ein Monitor, Spiel im Vollbild oder randlos auf diesem Monitor |

## 3. Entscheidungen

1. **Slay the Spire II zuerst.** Das Spiel basiert auf Godot (C#) und hat einen offiziellen Mod-Loader (Harmony-Hooks, Steam Workshop seit Patch 0.107/0.108).
2. **Kandidaten und Labels kommen aus einer Mod, nicht aus Bildanalyse.** Die Mod liefert die exakten Bildschirm-Rechtecke aller klickbaren Elemente samt Spielzustand und meldet bei jedem Klick, welches Element getroffen wurde. Vision (OCR, YOLO) kommt erst für Spiele ohne Mod-Zugang.
3. **Phase 1 ist passiv (Open Loop).** Kein Cursor-Snapping. Sonst würde das System aus Klicks lernen, die von seinen eigenen Fehlern verzerrt sind.
4. **Klick manuell.** Der Klick ist das Label.
5. **Drift-Kompensation von Anfang an**, mit Messung (mit/ohne) in jedem Auswertungslauf.
6. **Auswertung "prequential"**: Jeder Klick wird mit einem Modell vorhergesagt, das nur frühere Klicks kennt (test-then-train). Das ergibt ehrliche Lernkurven.

## 4. Architektur und Datenfluss

```
 Beam Eye Tracker ──► GazeRecorder (eigener Thread) ──┐
                                                      ├─► SessionLog (JSONL)
 Slay the Spire II                                    │         │
   └─ Sts2GazeBridge (Mod) ── UDP localhost ──► SnapshotReceiver ┘         │
        · UI-Snapshots (Rechtecke, Zustand)                                ▼
        · Klick-Events (getroffenes Element)                      Replay-Tool (Konsole)
                                                                           │
 Laufzeit:  raw gaze → CalibrationModel.Correct → DriftCompensator ──► FixationDetector
                                         ▲                                  │
                                         └──── Klick-Residuum ◄──── TargetModel (Kandidaten-Ranking)
```

Der Laufzeitpfad und das Replay-Tool nutzen **denselben Code** (`Targeting/`), nur die Eingabe unterscheidet sich (live vs. Logdatei).

### Vorschlag Repo-Struktur

```
docs/PLAN_GazeTargeting.md
Targeting/            neuer Code der App (Namespace EyeTrackerMouse.Targeting)
  GazeSample.cs, UiSnapshot.cs, ClickEvent.cs      Datenmodelle (records)
  GazeRecorder.cs, SessionLog.cs, SnapshotReceiver.cs
  FixationDetector.cs
  DriftCompensator.cs                              RLS + Kalman, siehe Abschnitt 6
  TargetModel.cs                                   Kandidaten-Ranking, siehe Abschnitt 7
mod/Sts2GazeBridge/   Godot/C#-Mod (eigene .csproj, eigenes Target Framework)
tools/Replay/         Konsolenprojekt: Sessions abspielen, Metriken, CSV-Export
tests/                bestehende Tests, erweitert
```

Wichtig für `EyeTrackerMouse.csproj`: `mod\**` und `tools\**` per `<Compile Remove=... />` ausschließen (so wie `tests\**` bereits ausgeschlossen ist). Die Mod ist ein eigenes Projekt, weil sie gegen die DLLs des Spiels gebaut wird (laut ModSmith-Doku .NET 9 und die Godot-4.5.1-Variante "MegaDot").

## 5. Datenformate (Entwurf, JSON Lines)

Gaze-Samples und empfangene Spielereignisse erhalten lokale `Stopwatch`-Ticks; die Frequenz steht im Session-Header. Der SDK-Zeitstempel wird separat gespeichert und nicht mit der lokalen Uhr gleichgesetzt. Bei der Mod ist die lokale Empfangszeit eine Näherung für die Ereigniszeit; UDP-Verzögerungen und Verluste bleiben möglich. Die Beispiele unten zeigen den ursprünglichen Entwurf, nicht das tatsächliche JSONL-Schema.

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

Koordinaten der Mod immer in **Bildschirm-Pixel** umrechnen (Fensterposition, Stretch/Skalierung, DPI). Prüfen mit einem Testbild: Mod meldet Rechteck eines Buttons, App malt einen Rahmen darüber.

## 6. Drift-Kompensation

Im passiven Prototyp ergibt ein als Klick bestätigtes Ereignis ein Label: Fixation `g` (korrigierter Blickpunkt) gegen die tatsächliche Klickposition `t`, sofern sie im zugeordneten Rechteck liegt. Residuum `r = t - g`. Die Position ist ein Näherungswert für die Blickabsicht und nicht zwingend die Rechteckmitte.

**Label-Zuordnung:** Die letzte stabile Fixation, die höchstens ca. 600 ms vor dem Klick endet. Der Blick geht der Hand voraus, deshalb nicht den Blick im Moment des Klicks nehmen.

**Qualitäts-Gate** (Update nur wenn alles zutrifft):
- Fixation ≥ ca. 100 ms und Streuung unter Schwelle (Start: 40 px, später in Grad umrechnen),
- Beam-Confidence nicht `Low`/`LostTracking`,
- Klick war ein Mausklick auf ein Node (kein Hotkey, kein Controller),
- Residuum nicht extrem (Huber-Gewichtung statt hartem Abschneiden).

**Gewicht nach Zielgröße:** `R = σ_Tracker² + σ_Ziel²` mit `σ_Ziel ≈ Größe/4`. Ein Klick auf einen kleinen Button sagt mehr über den Versatz als ein Klick auf eine große Karte.

**Ansätze in Umsetzungs- und Vergleichsreihenfolge:**
1. **Steady Start:** Statische 25-Punkt-Kalibrierung ohne Driftkorrektur als Referenz.
2. **Drift Compass:** Einfacher gleitender 2D-Offset aus zuverlässigen Klick-Residuen als adaptive Vergleichsbasis.
3. **Drift Pilot:** Adaptiver 2D-Offset mit Random-Walk-Kalman-Filter. Unsichere Labels erhalten weniger Gewicht; optionale Sprungerkennung erhöht bei abruptem Drift die Unsicherheit.
4. **Gaze Map:** Positionsabhängiger Offset `b = W · [1, x, y]`, z. B. per Recursive Least Squares mit Vergessensfaktor. Mehr Freiheitsgrade erst nach ausreichend zuverlässigen Klicks.
5. **Head Compass:** Gaze Map um Kopfposition und -rotation erweitern; nur bei ausreichend stabilen Head-Pose-Daten und mit Schutz vor Überanpassung. Die SDK-Rotationsmatrix gegebenenfalls geeignet als Feature aufbereiten.
6. **Silent Align (optional):** Fixationen ohne Klick als schwache Hinweise für die Ausrichtung an bekannten Elementen verwenden. Höheres Fehlerrisiko, weil das tatsächliche Ziel unbekannt ist.

Alle Varianten zunächst passiv im Replay und **test-then-train** prüfen: Ein Klick wird vorhergesagt, bevor er zur Anpassung verwendet werden darf. Vergleiche auf denselben auswertbaren Klicks durchführen und Ausschlüsse ausweisen; die Anfangswerte und das Qualitäts-Gate sind vorläufig. Maus-Drags und unbekannte Gesten nicht als Klick-Labels verwenden. Die Mod erkennt kurze Klicks und Drag-/Haltegesten heuristisch; an einem Kampf-Element wurden beide Klassifikationen im Spiel beobachtet, weitere Elemente und Randfälle sind nicht validiert.

**Zusammenspiel mit dem Bestand:**
`final = CalibrationModel.Correct(raw) + DriftCompensator.Offset(φ)`. Die 25-Punkt-Kalibrierung bleibt die Startbasis. Bei Neukalibrierung wird der Drift-Zustand zurückgesetzt. Die Residuen-Kovarianz des Kompensators liefert zugleich das `σ` für das Zielmodell.

## 7. Zielmodell

Kandidaten: alle sichtbaren, aktivierten Nodes aus dem letzten UI-Snapshot.

- **v0 (handgebaut, Bayes über die Fixation):**
  `P(i) ∝ Prior(i) · exp(-d_i² / 2σ²)`, `d_i` = Abstand des korrigierten Blicks zum Rechteck i (0 innen), `σ` anfangs ca. 50 px (≈ 1,5° Trackerfehler), später aus den Residuen. Über die Fixationsdauer akkumulieren (Idee aus BayesGaze).
  Prior aus Elementtyp, Größe und Spielzustand (nicht spielbare Karten niedrig; bei aktiver Zielauswahl nur Gegner).
- **v1 (lernend):** Softmax-Ranker (Conditional Logit) mit Features: Abstand, innen/außen, Typ, Größe, Z-Order, Spielzustand, Fixationsdauer auf dem Element, bisherige Klickhäufigkeit je Typ, letzter Klick. Online per SGD nach jedem Klick, optional nachts neu trainiert (z. B. LightGBM im Replay-Tool).

## 8. Messung

Metriken (pro Sitzung und über Zeit):
- Top-1- und Top-3-Trefferquote, Log-Loss,
- Fehler in px und Grad über die Sitzungszeit seit Kalibrierung,
- Vorhersagequalität 300 / 150 / 0 ms **vor** dem Klick (entscheidend für späteres Snapping),
- Lernkurve: Trefferquote über Anzahl bisheriger Klicks.

Vergleichsstufen (jede im Replay gegen dieselbe Sitzung):
1. Nächstes Element zum **Rohblick**.
2. Plus `CalibrationModel` (Ist-Zustand).
3. Plus Drift Compass, Drift Pilot, Gaze Map und Head Compass in dieser Reihenfolge; Silent Align optional.
4. Plus Spielzustand als Prior.
5. Plus gelernter Ranker.

Der Drift-Plot (Fehler über Zeit, mit und ohne Kompensation) ist das erste vorzeigbare Ergebnis.

**Zwischenstand 09.12.2026:** Auf drei neuen Runs mit denselben 159 auswertbaren Klicks bei 150 ms Vorlauf erreicht der Rohblick Top-1 116/159, Steady Start 95/159 und Gaze Map sowie Head Compass je 112/159. Roh- und kalibrierte Fixationen werden getrennt erkannt; gewertet wird nur ihre Schnittmenge. Gaze Map trifft bei 12 Klicks allein, der Rohblick bei 16.

Die Driftmodelle wurden zusätzlich direkt auf dem Rohblick getestet. Raw Drift Compass erreicht 122/159: Bei 10 Klicks trifft nur das Modell, bei 4 nur der unveränderte Rohblick; die drei Runs ergeben +1, +6 und −1 Treffer. Raw Drift Pilot erreicht 121/159. Das ist ein explorativer Hinweis, noch kein belastbarer Wirksamkeitsnachweis. Die Modelle laufen ausschließlich im Replay und verwenden frühere Klicks, keine zukünftigen Ereignisse.

## 9. Roadmap mit Abnahmekriterien

- [x] **0. GazeRecorder:** Beam-Samples mit SDK- und lokalem Zeitstempel, Head Pose, JSONL-Log. Aufnahme über 2:39 min geprüft: ca. 98 Hz, keine verworfenen Einträge, größte Sample-Lücke ca. 23 ms.
- [x] **1. Fixationsdetektor** (I-DT) mit Tests auf synthetischen und aufgezeichneten Daten. Die Schwellen sind noch nicht gegen manuelle Fixationslabels validiert.
- [ ] **2. Mod-Bridge:** Snapshot und Klick-Events. Rechtecke und mehrere Klick-IDs wurden manuell geprüft; eine separate 2-Pixel-Messung entfällt. Weitere Spielziele und Klicktypen sind noch nicht vollständig abgedeckt.
- [ ] **3. Aufnahme von 3–5 Runs** passiv, Replay-Tool mit Baselines 1–2. *Abnahme:* Metriken pro Run als CSV.
- [ ] **4. Driftkorrektur:** Steady Start als Referenz; danach Drift Compass, Drift Pilot, Gaze Map, Head Compass und optional Silent Align in dieser Reihenfolge. *Abnahme:* prequential auf denselben auswertbaren Klicks vergleichen; Fehler über die Zeit und Top-1/Top-3 pro Run einschließlich Ausschlüssen berichten. Eine Variante nur als Verbesserung bewerten, wenn die Daten sie gegenüber der Referenz stützen.
- [ ] **5. TargetModel v0, dann v1.** *Abnahme:* Lernkurve steigt über die Runs.
- [ ] **6. Closed Loop:** Overlay mit Favorit (ohne Cursorsteuerung), danach optional sanftes Snapping mit Hysterese über die bestehende Pipeline (`CursorController`).

## 10. Risiken und offene Punkte

- **Mod-API ändert sich:** Early Access, Teile der Community-Mods verlangen den Beta-Branch. Details (Node-Klassen, Hooks für Klick-Events) gegen den dekompilierten Code prüfen (GDRETools auf `sts2.pck`).
- **Erfolge:** Laut einer Community-Wiki-Seite werden mit Mods keine Erfolge freigeschaltet. Nicht selbst geprüft.
- **Nur Singleplayer** mit Mod nutzen.
- **Samplerate:** Ob Beam in der Praxis 100 Hz liefert und wie stabil die Head Pose ist, ist offen. Schritt 0 klärt das.
- **Label-Rauschen:** Klicks ohne vorherigen Blick (Gewohnheit, Hotkeys) verfälschen das Lernen. Qualitäts-Gate und Ranker-Features sollen das abfangen.
- **Mehrere Monitore / Layoutwechsel:** zunächst nicht unterstützt (wie im Bestand).
- **Online-Anti-Cheat:** Für Spiele mit Anti-Cheat ist Bildschirmanalyse mit Eingabe-Injektion riskant. Für den aktuellen Plan (Singleplayer, manueller Klick) nicht relevant.

## 11. Hinweise für Copilot und Mitentwickler

- Stil des Bestands übernehmen: `namespace EyeTrackerMouse;` (file-scoped), `internal sealed class`, `record`/`record struct` für Daten, `Nullable` aktiv, `ImplicitUsings` aktiv.
- Neue Logik **ohne WinForms-Abhängigkeit** in `Targeting/` halten, damit Replay-Tool und Tests sie ohne UI nutzen können.
- Nichts Blockierendes auf dem UI-Thread. Gaze-Erfassung und Logging laufen auf eigenen Threads, Übergabe per `Channel<T>`.
- Dateischreiben atomar wie in `CalibrationStore.SaveText` (temporäre Datei, dann `File.Move`).
- Tests im Stil von `tests/Program.cs` (eigene `Check`/`Expect`-Helfer, keine Test-Frameworks).
- Mathe (RLS, Kalman, Bayes) als reine Funktionen/Klassen mit Unit-Tests auf kleinen, festen Beispieldaten.
- Ein Commit pro Roadmap-Schritt; Abnahmekriterien aus Abschnitt 9 in die Commit-Beschreibung übernehmen.
- Keine neuen Abhängigkeiten ohne Absprache. Für das Replay-Tool sind System.Text.Json und eine CSV-Ausgabe ausreichend.

## 12. Quellen

- Slay the Spire II Modding (ModSmith): https://cpimhoff.github.io/Sts2-ModSmith/docs/setup/manual.html
- Dekompilieren des Spiels: https://cpimhoff.github.io/Sts2-ModSmith/docs/setup/decompile.html
- BaseLib: https://github.com/Alchyr/BaseLib-StS2
- Modding-Tutorial: https://github.com/fresh-milkshake/Modding-Tutorial
- BayesGaze (Bayessche Zielwahl): https://dumas.ccsd.cnrs.fr/INRIA/hal-03288767
- Beam Eye Tracker SDK: https://docs.beam.eyeware.tech/api_overview.html
