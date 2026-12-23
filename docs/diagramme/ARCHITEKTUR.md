# Systemübersicht – Entwurf

Stand: 13.12.2026. Vereinfachtes Architektur- und Datenflussdiagramm des
aktuellen Prototyps; es ist **kein formales SysML-Modell**. Die Übersicht und
die Detailansichten sind bewusst getrennt, damit sie lesbar bleiben.

## 1. Gesamtsystem

```mermaid
flowchart TD
    Beam["Beam Eye Tracker<br/>und SDK"] -->|Blickdaten| App["Project Heimdall<br/>WPF-App"]
    Game["Slay the Spire 2<br/>mit Bridge-Mod"] -->|Spieldaten| App
    App -->|optional| Mouse["Windows-Maus<br/>und Overlays"]
    App -->|Aufnahme| Session[("Sitzung<br/>JSONL")]
    Session --> Replay["Replay-Tool"]
    Replay --> Report[("Ergebnisse<br/>CSV")]
```

Der Nutzer bedient die App und das Spiel; die Maussteuerung der App ist
optional. Die folgenden Diagramme zeigen die einzelnen Pfade genauer.

## 2. Blickdaten und Cursor

```mermaid
flowchart TD
    Beam["Beam SDK"] -->|Callbacks| Tracking["BeamTrackingClient"]
    Tracking -->|Samples| Session["TrackingSession"]
    Session --> Main["MainWindow<br/>WPF-Status und UI-Timer"]
    Main --> Correction["Kalibrierung oder<br/>manuelle Korrektur"]
    Correction --> Cursor["CursorController<br/>Deadzone und Glättung"]
    Cursor -->|wenn aktiviert| Windows["Windows-Cursor"]
```

## 3. Spielanbindung und Zielauswahl

```mermaid
flowchart TD
    Settings["Einstellungen<br/>aktives Spielprofil"] --> Registry["GameProfileRegistry"]
    Registry --> Sts2Profile["Sts2Profile<br/>Prozess, Port 47321, Parser"]
    Registry --> DrgProfile["DrgProfile<br/>Port 47322, passiv: drg_frame/drg_event<br/>Aim-Lock (geplant)"]
    Game["Slay the Spire 2"] --> Mod["Sts2GazeBridge-Mod"]
    Mod -->|UDP localhost| Bridge["GameBridge<br/>UDP, Zähler, Version v"]
    Sts2Profile -->|Parser und Validierung| Bridge
    Bridge --> View["Game Bridge-Ansicht<br/>und Diagnose-Overlay"]
    Bridge --> Selection["Experimentelle Zielauswahl<br/>Fixation und Kandidaten"]
    Gaze["Rohblick<br/>vom UI-Timer"] --> Selection
    Selection --> Overlay["Auswahl-Overlay"]
    Selection -->|nur bei Aktivierung| Click["Zielklick und Aim-Follow"]
    Click --> Windows["Windows-Maus"]
```

## 4. Aufzeichnung und Replay

```mermaid
flowchart TD
    Tracking["BeamTrackingClient"] -->|Samples und Status| Recorder["GazeRecorder"]
    Bridge["GameBridge"] -->|optional: Spielereignisse und Profil-Id| Recorder
    Recorder -->|asynchron| Session[("Sitzung und Metadaten<br/>JSONL")]
    Session --> Replay["Replay-Tool<br/>Baselines und Driftmodelle<br/>nur Profil sts2"]
    Replay --> Report[("Metriken<br/>CSV")]
```

Ein lernender Ranker und eine validierte Live-Driftkorrektur sind **geplant**;
sie sind nicht Bestandteil des dargestellten Live-Pfads.

## Einordnung

- **Aufzeichnung:** Gaze-Samples stammen aus SDK-Callbacks. Spielereignisse
  werden nur bei aktivierter Game Bridge und gewählter Aufnahmeoption
  mitgespeichert; ihre lokale UDP-Empfangszeit ist eine Näherung.
- **Live-Betrieb:** Reguläre Cursorsteuerung und experimentelle Zielauswahl sind
  getrennte Betriebsarten. Die Zielauswahl nutzt den Rohblick vom UI-Timer;
  Zielklicks und Aim-Follow sind zusätzlich aktivierungsbedürftig.
- **Replay:** Das separate Konsolenprogramm liest JSONL-Dateien und schreibt
  CSV-Ergebnisse. Driftmodelle sind experimentell und werden hier ausgewertet;
  ein lernender Ranker und eine validierte Live-Driftkorrektur sind geplant.
- **Spielprofile:** Ein Profil bündelt Prozessname, Ports, Nachrichtenparser
  und Interaktionsart. Gewechselt wird nur bei gestoppter Bridge und ohne
  Aufnahme. Deep Rock Galactic ist wählbar, empfängt aber erst ab Etappe D1
  der [Roadmap](../ROADMAP.md).
- **Grenzen:** UDP-Zustellung, Zielabdeckung und Koordinaten hängen von der
  konkreten Spielsituation und Umgebung ab. Die Pfeile fassen Datenflüsse
  zusammen und sind keine vollständige Klassen- oder Thread-Darstellung.

## Wichtige Einstiegspunkte

| Bereich | Dateien |
|---|---|
| App und Tracking | [MainWindow.xaml.cs](../../src/UI/MainWindow.xaml.cs), [ApplicationServices.cs](../../src/ApplicationServices.cs), [BeamTrackingClient.cs](../../src/Tracking/BeamTrackingClient.cs), [CursorController.cs](../../src/Tracking/CursorController.cs) |
| Spielanbindung | [GameBridge.cs](../../src/GameBridge/GameBridge.cs), [GameBridgeRuntime.cs](../../src/GameBridge/GameBridgeRuntime.cs), [Mod-Bridge](../../mod/Sts2GazeBridge/Bridge.cs) |
| Spielprofile | [IGameProfile.cs](../../src/GameBridge/Profiles/IGameProfile.cs), [Sts2Profile.cs](../../src/GameBridge/Profiles/Sts2/Sts2Profile.cs), [DrgProfile.cs](../../src/GameBridge/Profiles/Drg/DrgProfile.cs), [DrgMessages.cs](../../src/GameBridge/Profiles/Drg/DrgMessages.cs), [DRG-Mod](../../mod/DrgGazeBridge/README.md) |
| Aufzeichnung | [GazeRecorder.cs](../../src/Recording/GazeRecorder.cs) |
| Auswahl und Replay | [Targeting](../../src/Targeting/), [Replay-Programm](../../tools/Replay/Program.cs) |
