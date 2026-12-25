# Project Heimdall – Roadmap

Stand: 2026-12-25

Dieses Dokument enthält **nur künftige und noch nicht abgenommene Arbeit**.
Was heute vorhanden ist, steht in [HEIMDALL_STATUS.md](./HEIMDALL_STATUS.md).
Erledigte Arbeitspakete und überholte Entwürfe liegen im
[Archiv](./historical/ARCHIV_Plan_GazeTargeting_2026-12.md).

Ein offenes Kästchen kennzeichnet nicht abgenommene Arbeit. Die
Implementierung kann trotzdem schon ganz oder teilweise vorhanden sein.
Abgeschlossene Punkte wandern in den Status bzw. ins Archiv. Die Roadmap
bleibt dadurch kurz.

## Arbeitsregel

- Immer nur die nächste offene Etappe bzw. das nächste Paket eines Strangs
  bearbeiten und darin ohne Zwischenstopp bis zum Abschluss aller Unterpunkte
  arbeiten.
- Abgeschlossen ist ein Paket erst, wenn Implementierung, Dokumentation,
  betroffene Tests und Abschlussprüfung erfolgreich sind. Dann wird es hier
  entfernt und im Status vermerkt.
- Bei einem echten Blocker oder einer Sitzungsgrenze werden Zwischenstand,
  offene Punkte und der nächste konkrete Schritt hier festgehalten. Beim
  Fortsetzen wird zuerst dieses Paket beendet.
- Leitprinzip: **erst messen, dann steuern.**

## Überblick

| Strang | Nächster Schritt |
|---|---|
| [1. Grundlagen und Oberfläche](#1-grundlagen-und-oberfläche) | Lokalisierung, Tastenbelegung, Developer-Bereich |
| [2. Zielerkennung (Slay the Spire 2)](#2-zielerkennung-slay-the-spire-2) | Passive Aufnahmen und Replay abnehmen |
| [3. Spielprofile und Deep Rock Galactic](#3-spielprofile-und-deep-rock-galactic) | D0 (Machbarkeit) und P1 (Profil-Architektur), parallel möglich |

Die drei Stränge sind weitgehend unabhängig. Nur P1 berührt Strang 1, weil
dort die Profilauswahl der Game-Bridge-Seite entsteht.

## 1. Grundlagen und Oberfläche

### 1.1 Lizenz

- [ ] Offene Rechte und Bedingungen für eine konkrete Veröffentlichung klären.
- [ ] Bedingungen für neue UI-Bibliotheken und Piktogramme vor ihrer Auswahl
  prüfen. Bei unklaren Rechten keine Freigabe zur Veröffentlichung annehmen.

Befund und offene Schritte: [Lizenzanalyse](./LIZENZ_ANALYSE.md).

### 1.2 Architektur-Blockdiagramm

Der [Mermaid-Entwurf](./diagramme/ARCHITEKTUR.md) ist kein formales
SysML-Modell.

- [ ] Gesamtsystem und Grenzen darstellen: App, Beam SDK, Spiel, Mod, lokale
  Kommunikation, Aufzeichnung und Replay.
- [ ] Module, Abhängigkeiten und wesentliche Datenflüsse zeigen; vorhandene und
  geplante Komponenten eindeutig unterscheiden.
- [ ] Diagramm gegen den aktuellen Code prüfen und für spätere Änderungen
  auffindbar dokumentieren.

### 1.3 Overlay gestalten und konfigurieren

- [ ] Zahl oben links am Rahmen entfernen.
- [ ] Transparenzverlauf nach außen um den Rahmen gestalten, zunächst mit
  etwa 10 px Breite.
- [ ] Breite des äußeren Verlaufs in den Overlay-Profilen (Visual Settings)
  konfigurierbar machen und in der Vorschau zeigen.
- [ ] Darstellung und Einstellungen am Gaming-PC mit der tatsächlich
  verwendeten Auflösung und Skalierung manuell prüfen.

### 1.4 Oberfläche

- [ ] **Lokalisierung:** Englisch ist die Standardsprache; Deutsch, Spanisch
  und Französisch sind wählbar. Die Übersetzung umfasst Navigation,
  Einstellungen, Kalibrierung, Overlays sowie Status-, Validierungs- und
  Fehlermeldungen. Die Sprachwahl wird gespeichert und in allen vier Sprachen
  geprüft. Fehlende Übersetzungen dürfen nicht unbemerkt als vollständig gelten.
- [ ] Klick- und Rotationstasten der Game Bridge in der Oberfläche
  konfigurierbar machen, mit Konfliktprüfung.
- [ ] Game Bridge mit echter Profilauswahl. Sie entsteht in Etappe
  [P1](#p1-profil-architektur-in-der-game-bridge).
- [ ] Übrige Funktionen in einen Developer-Bereich verschieben, ohne sie zu
  entfernen; bestehende Bedienung und Einstellungen erhalten. Das
  ursprüngliche Navigationskonzept steht im Archiv.
- [ ] Layout und Bedienbarkeit von Piktogrammen und Farbkonzept vollständig
  manuell prüfen (visuelle Abnahme).

### 1.5 Offene Praxisprüfungen

Diese Seiten sind implementiert und automatisiert getestet. Mit Tracker und
Spiel fehlt noch die praktische Abnahme:

- [ ] Status: Bedienung und Live-Aktualisierung mit aktivem Tracker.
- [ ] Gaze Recorder: Aufnahme, Fehlerdialoge und Schließen während einer
  Aufnahme mit Tracker und Spiel.
- [ ] Game Bridge: Darstellung, Flackerfreiheit der Elementliste, Hotkeys und
  Overlays im echten Spiel.
- [ ] Gaze Correction: Kalibrierung, Dialoge, Kurvenbedienung und Overlay bei
  verschiedenen Bildschirmgrößen und DPI-Skalierungen.
- [ ] General Settings: Dateidialoge und tatsächliche Übernahme mit Tracker und
  Hotkeys.

## 2. Zielerkennung (Slay the Spire 2)

Ziel: Das System erkennt, welches Element ich anschaue, und wird darin über
die Zeit besser. Zwischenergebnisse stehen im
[Status, Abschnitt Messstand](./HEIMDALL_STATUS.md#7-messstand).

#### Schritt 1. Fixationsdetektor

- [ ] Schwellen gegen manuelle Fixationslabels validieren.

#### Schritt 2. Mod-Bridge

- [ ] Weitere Spielziele, Klicktypen und Randfälle der heuristischen
  Gestenklassifikation prüfen; fehlende Abdeckung kenntlich machen.

**Abnahme:** ausreichende Abdeckung für die vorgesehenen Aufnahmen und
korrekte Zuordnung der dafür verwendeten Ereignisse.

#### Schritt 3. Passive Aufnahmen und Replay

- [ ] 3–5 passive Runs mit ausreichend manuellen Klicks und unterschiedlichen
  Situationen aufzeichnen; mindestens eine längere Sitzung zur Beobachtung
  von Drift. Ein vollständiger Spieldurchlauf ist nicht nötig.
- [ ] Gaze, Spielereignisse und den für die Auswertung nötigen Kontext
  gemeinsam aufzeichnen; Qualität und Ausschlüsse prüfen.
- [ ] Im Replay Rohblick und statische Kalibrierung als Baselines auf denselben
  auswertbaren Klicks vergleichen.
- [ ] Metriken und Ausschlüsse pro Run als CSV ausgeben und prüfen.

#### Schritt 4. Driftkorrektur

- [ ] Steady Start als Referenz; danach Drift Compass, Drift Pilot, Gaze Map
  und Head Compass in dieser Reihenfolge vergleichen (Ansätze: 2.1).
- [ ] Silent Align bei Bedarf als optionalen Ansatz untersuchen.
- [ ] Alle Vergleiche prequential und auf denselben auswertbaren Klicks;
  Fehler über die Zeit, Top-1/Top-3 und Ausschlüsse pro Run berichten.
- [ ] Eine Variante nur als Verbesserung bewerten, wenn die Daten sie
  gegenüber der Referenz stützen.

#### Schritt 5. Zielmodell

- [ ] Handgebautes TargetModel v0 mit Kandidaten-Ranking untersuchen (2.2).
- [ ] Anschließend lernenden Ranker v1 entwickeln und vergleichen.
- [ ] Lernkurve über die Runs auswerten.

**Abnahme:** Die Lernkurve steigt über die Runs.

#### Schritt 6. Closed Loop

- [ ] Zunächst den Favoriten im Overlay anzeigen, ohne die Maus zu steuern.
- [ ] Erst danach optional sanftes Cursor-Snapping mit Hysterese über die
  bestehende Pipeline (`CursorController`) erproben.

### 2.1 Konzept Drift-Kompensation

Im passiven Prototyp ergibt ein als Klick bestätigtes Ereignis ein Label:
Fixation `g` (korrigierter Blickpunkt) gegen die tatsächliche Klickposition
`t`, sofern sie im zugeordneten Rechteck liegt. Residuum `r = t − g`. Die
Position ist ein Näherungswert für die Blickabsicht und nicht zwingend die
Rechteckmitte.

**Label-Zuordnung:** die letzte stabile Fixation, die höchstens ca. 600 ms vor
dem Klick endet. Der Blick geht der Hand voraus, deshalb nicht den Blick im
Moment des Klicks nehmen.

**Qualitäts-Gate** (Update nur, wenn alles zutrifft):
- Fixation ≥ ca. 100 ms und Streuung unter Schwelle (Start: 40 px, später in
  Grad),
- Beam-Confidence nicht `Low`/`LostTracking`,
- Klick war ein Mausklick auf ein Node (kein Hotkey, kein Controller),
- Residuum nicht extrem (Huber-Gewichtung statt hartem Abschneiden).

**Gewicht nach Zielgröße:** `R = σ_Tracker² + σ_Ziel²` mit `σ_Ziel ≈ Größe/4`.
Ein Klick auf einen kleinen Button sagt mehr über den Versatz als ein Klick
auf eine große Karte.

**Ansätze in Umsetzungs- und Vergleichsreihenfolge:**
1. **Steady Start:** statische 25-Punkt-Kalibrierung ohne Driftkorrektur als
   Referenz.
2. **Drift Compass:** einfacher gleitender 2D-Offset aus zuverlässigen
   Klick-Residuen.
3. **Drift Pilot:** adaptiver 2D-Offset mit Random-Walk-Kalman-Filter;
   unsichere Labels erhalten weniger Gewicht, optionale Sprungerkennung.
4. **Gaze Map:** positionsabhängiger Offset `b = W · [1, x, y]`, z. B. per
   Recursive Least Squares mit Vergessensfaktor.
5. **Head Compass:** Gaze Map um Kopfposition und -rotation erweitert; nur bei
   stabilen Head-Pose-Daten und mit Schutz vor Überanpassung.
6. **Silent Align (optional):** Fixationen ohne Klick als schwache Hinweise;
   höheres Fehlerrisiko, weil das tatsächliche Ziel unbekannt ist.

Alle Varianten zuerst passiv im Replay und **test-then-train** prüfen.
Maus-Drags und unbekannte Gesten sind keine Klick-Labels. Anfangswerte und
Qualitäts-Gate sind vorläufig.

**Zusammenspiel mit dem Bestand:**
`final = CalibrationModel.Correct(raw) + DriftCompensator.Offset(φ)`. Die
25-Punkt-Kalibrierung bleibt die Startbasis; bei Neukalibrierung wird der
Drift-Zustand zurückgesetzt. Die Residuen-Kovarianz liefert zugleich das `σ`
für das Zielmodell.

### 2.2 Konzept Zielmodell

Kandidaten: alle sichtbaren, aktivierten Nodes aus dem letzten UI-Snapshot.

- **v0 (handgebaut, Bayes über die Fixation):**
  `P(i) ∝ Prior(i) · exp(−d_i² / 2σ²)`, `d_i` = Abstand des korrigierten
  Blicks zum Rechteck i (0 innen), `σ` anfangs ca. 50 px (≈ 1,5°), später aus
  den Residuen. Über die Fixationsdauer akkumulieren (Idee aus BayesGaze).
  Prior aus Elementtyp, Größe und Spielzustand.
- **v1 (lernend):** Softmax-Ranker (Conditional Logit) mit den Merkmalen
  Abstand, innen/außen, Typ, Größe, Z-Order, Spielzustand, Fixationsdauer,
  bisherige Klickhäufigkeit je Typ und letzter Klick. Online per SGD nach
  jedem Klick, optional offline neu trainiert.

### 2.3 Messung

Metriken pro Sitzung und über die Zeit:
- Top-1- und Top-3-Trefferquote, Log-Loss,
- Fehler in px und Grad über die Sitzungszeit seit Kalibrierung,
- Vorhersagequalität 300 / 150 / 0 ms **vor** dem Klick,
- Lernkurve: Trefferquote über die Anzahl bisheriger Klicks.

Vergleichsstufen, jede im Replay gegen dieselbe Sitzung:
1. nächstes Element zum **Rohblick**,
2. plus `CalibrationModel`,
3. plus Drift Compass, Drift Pilot, Gaze Map und Head Compass; Silent Align
   optional,
4. plus Spielzustand als Prior,
5. plus gelernter Ranker.

Der Drift-Plot (Fehler über Zeit, mit und ohne Kompensation) ist das erste
vorzeigbare Ergebnis.

## 3. Spielprofile und Deep Rock Galactic

Ziel: Die Game Bridge erhält echte **Spielprofile**. Slay the Spire 2 bleibt
das erste Profil, ohne Verhaltensänderung. **Deep Rock Galactic (DRG)** wird
das zweite. Im DRG-Profil schaltet eine Taste einen **Aim-Lock-Modus** ein:
Schaut man in die Nähe eines Gegners, übernimmt das System den restlichen Weg
des Fadenkreuzes bis auf den Gegner.

**Reihenfolge:** D0 und P1 sind unabhängig und dürfen parallel laufen, danach
D1 → D2 → D3 → D4. D1 und D2 sind passiv; erst D3 bewegt das Fadenkreuz.
Klassennamen und Engine-Details zu DRG sind seit dem Header-Dump in D0
(2026-12-22) **geprüft** (Tabelle in 3.7); Funktionsverhalten wie Rotation und
Sitzungserkennung ist noch zu testen.

### 3.1 Etappen

#### D0. Machbarkeit und Rahmen (Spike)

- [x] Fairness- und Nutzungsrahmen festlegen (2026-12-22): Aim-Lock im
  Solo-Spiel **und in Multiplayer-Lobbys mit Freunden** (als Host oder
  Client); nicht in öffentlichen Lobbys mit Fremden. Begründung: gespielt wird
  nur mit Freunden, die Bescheid wissen. Festgehalten in 3.8.
  - [x] Ergebnis in der [Lizenzanalyse](./LIZENZ_ANALYSE.md) nachgetragen,
    zusammen mit den Lizenzen von UE4SS und `UEPseudo`.
- [x] UE4SS für DRG installieren; Engine-Version und UE4SS-Kompatibilität
  am aktuellen Spielstand prüfen (2026-12-22).
  - [x] UE4SS v4.0.0 (stabil, 2026-11-12) installiert nach
    `FSD/Binaries/Win64/` (`dwmapi.dll` + `ue4ss/`). Für den Spike:
    GUI-Konsole an, `CheatManagerEnablerMod` aus.
  - [x] Erster Spielstart: UE4SS lädt, erkennt **UE 4.27** (Shipping),
    findet alle Kern-Hooks (`ProcessEvent`, `GameEngine::Tick`,
    `AActor::Tick`/`BeginPlay`); HashTables-Selbsttest bestanden. Solo-Mission
    läuft stabil. Einzige Warnung: `ConsoleManagerSingleton` nicht eindeutig
    (betrifft nur UE4SS-Konsolenbefehle, nicht die Mod). Der Fehler
    `[OVRPlugin] LibOVRRT` stammt vom VR-Plugin des Spiels und ist harmlos.
  - [x] Gegenprobe in einer Lobby mit Freunden: UE4SS und Mod laufen dort
    (2026-12-22).
- [x] Mit dem UE4SS-Header-/Objekt-Dump die tatsächlichen Klassen für
  Gegner, Lebenszustand/Health, Spielercharakter, `PlayerController`,
  Kamera (`PlayerCameraManager`, FOV) und Sitzungsstatus (Solo/Host/Client,
  Lobby-Sichtbarkeit öffentlich/Freunde/privat) ermitteln. Annahmen in 3.7
  durch geprüfte Namen ersetzen (2026-12-22, Ergebnis in 3.7; offen bleibt
  die Lobby-Sichtbarkeit als Client).
- [x] Minimal-Mod in `mod/DrgGazeBridge/`: Heartbeat per UDP an Heimdall;
  Heimdall zeigt „DRG verbunden“ (ein Testempfänger genügt). Erledigt
  2026-12-22: C++-Mod gegen RE-UE4SS v4.0.0 (CMake/Ninja, MSVC 14.44),
  sendet `drg_heartbeat` alle 500 ms an 127.0.0.1:47322; nach ca. 6 s meldet
  sie `"unreal":true`. Empfang mit `tools/listen-heartbeat.ps1` geprüft.
  Build und Installation: `mod/DrgGazeBridge/README.md`.
- [x] Spike Aim-Pfad: im Solo-Spiel testweise die Control Rotation aus der
  Mod um einen festen Winkel drehen **und** alternativ relative
  `SendInput`-Mausbewegung messen. Zusätzlich als Client in einer
  Freundes-Lobby prüfen, ob die Mod-Rotation dort sauber repliziert (kein
  Zurückspringen durch den Server). Entscheidung (Empfehlung: Mod-seitige
  Rotation, siehe 3.6) mit Messwerten festhalten.
  - [x] Solo-Messung im Space Rig (2026-12-22, Mod 0.2.0,
    `tools/aim-spike.ps1`):
    - **SendInput:** linear, **0,18505 °/Count** bei der aktuellen
      Spiel-Sensitivität (16 saubere Messungen mit 100–400 Counts, Streuung
      < 0,001 %); Reaktion nach 3,6–11,3 ms (Mittel 7,6 ms, etwa ein
      Frame). Die Messungen mit 25/50 Counts am Anfang waren durch
      Mausbewegung beim Fokuswechsel verfälscht und sind verworfen.
    - **Mod-Rotation** (`SetControlRotation` per `ProcessEvent` im
      Engine-Tick): F7-Sprünge um 10° sitzen exakt und halten (das nächste
      Ereignis startet genau beim Zielwinkel, kein Zurückspringen). F8 dreht
      45° mit max. 180°/s und Abbremsen in **361–417 ms** (typisch 392 ms),
      Restfehler ca. 0,01°.
    - Subjektiv (Spieler): die weiche Drehung (F8) fühlt sich besser an als
      der Sprung (F7). D3 setzt deshalb auf begrenzte Winkelgeschwindigkeit
      mit Abbremsen, nicht auf Sprünge.
    - `ControlRotation.Yaw` ist nicht normiert (Werte über 180° kommen
      vor); die Mod rechnet Winkel immer normiert.
  - **Entscheidung:** Mod-seitige Rotation ist der Aim-Pfad. Sie ist
    unabhängig von Sensitivität und Mausbeschleunigung, kennt Kamera und
    Ziel im selben Frame und hat sich solo als exakt erwiesen. SendInput
    bleibt als belegter Fallback (linear, eine Frame Latenz, braucht aber
    die gemessene °/Count-Kalibrierung, die sich mit der Sensitivität
    ändert).
  - [x] Gegenprobe in einer Lobby mit Freunden (2026-12-22): F8 funktioniert
    dort laut Spieler wie solo, ohne Zurückspringen. Rückmeldung aus dem
    Spiel, keine Messung mit `aim-spike.ps1`.

**Ergebnis:** begründete Entscheidung für Mod-Technik und Aim-Pfad, geprüfte
Klassenliste, Heartbeat-Verbindung, dokumentierter Nutzungsrahmen.

#### P1. Profil-Architektur in der Game Bridge

Reiner Umbau in Heimdall, **ohne Verhaltensänderung für StS2**.

- [x] `IGameProfile` einführen (Id, Anzeigename, Prozessname, Ports,
  Nachrichtenparser/-validierung, Interaktionsmodus, Hotkey-Satz,
  Overlay-Fabrik). Registry mit `Sts2Profile` und vorerst leerem
  `DrgProfile`. Erledigt 2026-12-22 in `src/GameBridge/Profiles/`.
  **Abweichung:** Hotkey-Satz und Overlay-Fabrik sind noch nicht Teil des
  Interfaces; sie kommen mit dem ersten zweiten Nutzer (D2/D3), statt jetzt
  eine Abstraktion ohne Aufrufer zu bauen.
- [x] StS2-Spezifisches aus dem allgemeinen Code lösen: den hart codierten
  Prozessnamen `SlayTheSpire2` in `GameBridgeRuntime.GetGameForeground`, die
  `GameAim.IsSupported`-Zieltypen sowie `GameSnapshot`/`GameClick`-Parsing und
  Auswahl-Logik nach `src/GameBridge/Profiles/Sts2/` verschieben. Records,
  Parser, Validierung und Zieltypen liegen in `Sts2Profile.cs`,
  `GameGazeSelection.cs` liegt daneben. `GameBridgeSelectionController`
  bleibt vorerst allgemein (Steuerung der UI-Klick-Auswahl).
- [x] `GameBridge` (UDP-Empfang, Zustand, Zähler, Fehler) generisch machen;
  das Profil liefert Parser und Zustandstyp. Ein optionales Protokollfeld
  `"v"` einführen, ohne alte StS2-Nachrichten abzulehnen. Empfang, Zähler und
  Versionsprüfung (`"v"` fehlt oder ist 1) sind allgemein, das Profil parst.
  **Abweichung:** `GameBridgeState` bleibt ein gemeinsamer Datensatz; D1
  ergänzt optionale DRG-Felder (Frame, letztes Event, Heartbeat) statt eines
  eigenen Zustandstyps je Profil.
- [x] `AppSettings`: aktives Spielprofil und profilspezifische Einstellungen
  (eigener Unterknoten je Profil) mit Validierung und Roundtrip-Test; alte
  Einstellungsdateien laden unverändert als StS2. `GameProfile` (Standard
  `sts2`) mit Validierung, Roundtrip- und Altdatei-Test. **Abweichung:** Die
  StS2-Tasten bleiben aus Kompatibilitätsgründen auf oberster Ebene; ein
  DRG-Unterknoten entsteht mit den DRG-Einstellungen (D4).
- [x] WPF Game-Bridge-Seite: Profil-Dropdown echt anbinden; Wechsel nur bei
  gestoppter Bridge und ohne aktive Aufnahme. Hinzufügen/Löschen bleiben
  Platzhalter (Profile sind Code, keine Nutzerdaten). Für DRG ist „Start
  listening“ gesperrt, bis D1 den Empfänger liefert.
- [x] Recorder: Profil-Id im Session-Header; Replay ignoriert fremde Profile
  mit klarer Meldung (`UnsupportedGameProfileException`; das Replay-Tool
  überspringt solche Dateien mit Hinweis, Altdateien ohne Profil gelten als
  StS2).
- [x] Alle bestehenden Game-Bridge-, Hotkey- und Recorder-Tests grün;
  Praxistest StS2 unverändert. [Architekturdiagramm](./diagramme/ARCHITEKTUR.md)
  um Profile ergänzen.
  - [x] Testlauf 2026-12-22: 276 Tests grün (vorher 249, 27 neu in
    `tests/GameProfileTests.cs` und `tests/Program.cs`), WPF-Integrationstest
    grün, App und Replay-Tool bauen. Architekturdiagramm ergänzt.
  - [x] UI-Smoke-Test `tests/wpf_shell_smoke.ps1` grün (2026-12-23). Der
    Test prüft jetzt die Profilliste und liest die Auswahl nur (sie ist
    Nutzerzustand). Dabei gefunden und behoben: Absturz beim Beenden ohne
    aktive Aufnahme (`Close()` innerhalb des Closing-Events; seit der
    WPF-Migration, nicht durch P1).
  - [x] Praxistest StS2 (2026-12-23): Listener, Test-Overlay und
    Blickauswahl funktionieren mit dem StS2-Profil wie vorher.
  - [x] Testlauf nach D1-Heimdall-Teil 2026-12-22: 298 Tests grün (22 neu für
    DRG-Parser, Bridge-Zustand, Aim-Lock-Sperre und Aufnahme), WPF-Integration
    grün, App und Replay-Tool bauen.

**Ergebnis:** auswählbare Spielprofile; StS2 funktioniert wie vorher; DRG ist
als leeres Profil wählbar.

#### D1. Passive DRG-Bridge

- [x] Mod sendet `drg_frame` mit ca. 60 Hz (3.5): Fenster/Viewport, Kamera
  (Position, Rotation, FOV), Sitzungsstatus und alle relevanten Gegner mit
  Id, Klasse, Lebend-Flag, Distanz, Sichtlinie, projiziertem Zielpunkt und
  projizierter Bounding-Box in Bildschirm-Pixeln. Mod 0.3.0 ist gebaut
  (`FrameSource.hpp`: feindliche, lebende `AFSDPawn` bis 150 m vor der
  Kamera, höchstens 64 nächste, Sichtlinie über `LineOfSightTo`). Test
  2026-12-23 (2560×1440, randlos): Space Rig 59,7 Frames/s, ~305 B; Mission
  60,0 Frames/s, Ø 873 B, max. 1783 B bei 9 Gegnern, 106 Events, 0 Verluste
  bei über 11 000 Paketen. Das Overlay zeigte die 8 projizierten Ecken der
  `GetActorBounds`-Box bei nahen Gegnern viel zu groß (Ecken nahe der
  Kameraebene); 0.3.1 projiziert stattdessen vier blickausgerichtete Punkte
  (Breite entlang Kamera-Rechts, Höhe entlang Welt-Z) und begrenzt auf den
  Viewport. Test 0.3.1 (2026-12-23, Industrial-Sabotage-Mission mit
  „Ebonite Outbreak“): nahe Gegner sind nicht mehr aufgebläht; die
  verbliebenen großen Rahmen gehören zu echten Gegnern, nämlich
  `ENE_Spider_Grunt_Rock_C` (mit Kristall überzogene Glyphiden, aus 1,7 m
  bildschirmfüllend) und `ENE_FacilityCaretaker_C` (Caretaker-Boss, aus
  10 m etwa 1470×1080 px, hinter Wänden ohne Sichtlinie). Weitere Klassen:
  `ENE_FacilityTurret_Burst_C`, `_Sniper_C`, `_Barrier_C`, `BP_Nisse_C`.
  `tools/monitor-frames.ps1` zeigt dafür eine Tabelle je Gegnerklasse.
  Fenstermodus 1600×900 (Fenster verschoben auf dem 2560er-Monitor) und FOV
  80 statt Standard: Rahmen folgen dem Fenster, werden an der Client-Kante
  abgeschnitten und liegen auf Glyph Grunts, Praetorian und Bha-Barnakeln.
  Nahe Gegner bekommen etwa 1,5- bis 2-fach zu große Rahmen (horizontale
  Halbbreite als Diagonale √(x²+y²) der Weltbox, Beine in der Kollisionsbox);
  für D2 enger fassen (größere Seite statt Diagonale oder Mesh-Bounds).
  Beim schnellen Drehen hängt das Overlay
  sichtbar nach (Heimdall-Timer 25 ms plus Übertragung); für die Anzeige
  unkritisch, für D2 zu messen. Sichtlinie, enge Rahmen und Verzögerung
  sind als eigene Aufgaben in D2 übernommen.
- [x] Mod sendet `drg_event` für Schuss, Treffer, Kill, Missionsstart und
  -ende (Treffer und Kill dienen später als Labels). `damage` und `death`
  kommen aus der Lebenspunkt-Abfrage je Gegner, `mission_start` und
  `mission_end` aus dem Kartenwechsel. `shot` (0.4.0) kommt aus dem
  Magazinzähler (`ClipCount`) der Waffen des eigenen Zwergs (`Owner` ist
  Pawn oder Controller), mit Frame-Rate abgefragt; Dauerfeuer meldet den
  Verbrauch je Abfrage. Test 2026-12-23: Pistole ein Event je Schuss,
  Cryo-Kanone etwa 9 Events/s mit lückenlosem Zähler; Nachladen nicht im
  Mitschnitt. Auffällig: Sichtlinie in diesem Lauf fast immer falsch
  (Swarmer aus 3,8 m nur 2 %), in D2 zuerst prüfen. Absturz 2026-12-25
  (Zugriffsverletzung in `update_shots`): `FindAllOf` lieferte eine schon
  beendete Waffe, die ohne weiteres EndPlay freigegeben wurde. 0.4.1 hält
  Gegner, Lebenspunkt-Komponenten und Waffen zusätzlich als
  `FWeakObjectPtr` und verwirft vor jedem Frame alles, was nicht mehr lebt.
- [x] Heimdall: DRG-Parser mit Validierung und Grenzwerten wie bei StS2;
  Prozessprüfung auf das DRG-Fenster; Statusanzeige auf der
  Game-Bridge-Seite. `DrgMessages.cs` (`drg_frame`, `drg_event`,
  `drg_heartbeat`; `drg_rot`/`drg_spike` werden still akzeptiert), höchstens
  1000 Gegner, endliche Werte, Fenster > 0. Status zeigt Karte, Modus,
  Mission, FOV und Gegner mit Sichtlinie. Blickauswahl und Zielklicks sind
  für Aim-Lock-Profile gesperrt.
- [x] Debug-Overlay zeichnet Gegner-Markierungen und Sichtlinien-Status
  über das Spiel (klickdurchlässig wie das StS2-Overlay). Der Frame wird in
  einen Debug-Snapshot umgesetzt (Gegner = Knoten, grün mit, grau ohne
  Sichtlinie); Overlay und Elementliste bleiben unverändert.
- [x] Recorder schreibt DRG-Frames und -Events mit lokalem Empfangszeitstempel
  (`drgFrame`, `drgEvent`; Zähler in der Zusammenfassung). Debug-Snapshots
  werden nicht aufgezeichnet.
- [x] Abnahme: Markierungen liegen bei verschiedenen Auflösungen, FOV-Werten
  und Fenstermodi sichtbar auf den Gegnern; Frame-Rate, Paketgröße und
  Verluste sind gemessen und dokumentiert. Exklusives Vollbild
  (2026-12-25): Das Heimdall-Overlay ist nicht sichtbar, nur kurz beim
  Alt-Tab-Wechsel, weil das Spiel die Bildausgabe exklusiv hält. Das
  Overlay setzt „Randloses Fenster“ oder Fenstermodus voraus; die Daten der
  Mod und der spätere Aim-Lock hängen nicht davon ab. Falls eine Anzeige im
  Vollbild nötig wird: Markierung von der Mod über das Unreal-HUD zeichnen
  lassen (D4). Im Vollbild laufen Frames und Events weiter; Waffenwechsel
  mit 0.4.1 ohne Absturz.

**Ergebnis:** Heimdall „sieht“ die Gegner von DRG passiv und kann sie
aufzeichnen; das Spiel wird nicht beeinflusst.

#### D2. Blickbasierte Zielwahl (nur Anzeige)

- [x] Sichtlinie verlässlich machen (zuerst): `LineOfSightTo` meldete im
  Test 2026-12-23 fast nie Sichtlinie (Swarmer aus 3,8 m nur 2 %) und
  gilt schon bei teilweiser Verdeckung als unterbrochen. Prüfen, was die
  Funktion tatsächlich testet; dann mehrere Prüfstrahlen (Mitte, Kopf,
  Seiten) und einen Sichtbarkeitsanteil 0–1 statt ja/nein senden. Heimdall
  überbrückt kurze Unterbrechungen durch Bewegung (Haltezeit, Startwert
  etwa 150–250 ms, aus Aufnahmen abstimmen). Gegenprobe über Screenshots
  mit Overlay.
  Stand 2026-12-25, Mod 0.5.0: fünf eigene `LineTraceSingle`-Strahlen
  (Visibility-Kanal, eigener Zwerg und Waffen ignoriert) für die 8 nächsten
  Gegner im Bild; Frame-Felder `vis`, `rays`, `block`, `block_m`, `los_ue`
  (Engine-Ergebnis zum Vergleich), `ray_us`. Das Debug-Overlay zeichnet die
  Zielpunkte der 3 nächsten Gegner grün (frei) oder rot (blockiert) mit
  Textzeile. Screenshot-Prüfung: Praetorian hinter einem Geländerücken
  unten rot, sonst grün (`vis 0.6`); Gegner nur durch eine Tunnelöffnung
  sichtbar: genau der sichtbare Punkt grün (`vis 0.2`), während
  `LineOfSightTo` „nein“ meldet; Gegner hinter Fels alle Punkte rot.
  Messlauf 120 s: Strahlen kosten im Mittel 171 µs, höchstens 672 µs je
  Frame (etwa 1 % bzw. 4 % eines 60-Hz-Frames); Hindernis fast immer
  Gelände (`DeepCSGSection:DeepMesh`, 21 358 von 21 485 Frames), selten
  Pflanzen, Geröll und Mineralbrocken, nie eigene Waffe oder Arme. Anteil
  mit Sichtlinie Strahlen gegenüber Engine: Swarmer 30 % / 13 %, Grunt
  22 % / 20 %, Hoarder 65 % / 50 %, Spitter 19 % / 5 %. Die 2 % aus D1 waren
  also echte Verdeckung durch Gelände, keine Fehlmessung. Offen: Die
  Punkte am Rand zu großer Rahmen landen neben dem Körper
  (engere Rahmen, nächste Aufgabe). Nachladen erzeugt kein `shot`-Event
  (Pistole: Magazin 0, danach 15, kein Event dazwischen).
  Haltezeit: `src/Targeting/VisibilityHold.cs` (sichtbar sofort, verdeckt
  erst nach 200 ms ohne Sicht; jede Sichtung startet die Zeit neu; Gegner,
  die kurz aus dem Frame fallen, behalten ihre letzte Sichtung). Die Bridge
  wendet sie auf jeden Frame an (`GameBridgeState.DrgVisibility`); Debug-
  Snapshot und Overlay nutzen den gehaltenen Wert, die Textzeile zeigt
  `held … ms`. Aufnahmen behalten die Rohdaten, damit die Haltezeit im
  Replay abgestimmt werden kann.
  Aufnahme 2026-12-25 (320 s, 11 Gegner, Kiten an Kanten): Lücken zwischen
  zwei Sichtungen desselben Gegners verteilen sich zweigeteilt, 11 kurze
  (34–150 ms, Flackern durch Bewegung) und 23 lange (ab 250 ms, davon 22 ab
  500 ms, echte Deckung); zwischen 150 und 250 ms keine. 200 ms überbrückt
  alle kurzen und keine langen, der Startwert bleibt. Strahlen 60 %
  Sichtlinie gegenüber 46 % Engine (15 % nur Strahlen, 1 % nur Engine);
  Strahlen im Mittel 66 µs je Frame (p95 163 µs, max. 1504 µs). Kleine
  Stichprobe; in den Aufnahmen für die Zielwahl erneut prüfen.
- [x] Engere Rahmen für nahe Gegner (D1: etwa 1,5- bis 2-fach zu groß):
  größere Seite statt Diagonale der Weltbox oder Mesh-Bounds.
  Ergebnis (Mod 0.5.3): Halbbreite jetzt als Ausdehnung der Weltbox
  entlang der Kamera-Rechtsachse statt Diagonale (bis 41 % schmaler).
  Weiter wurde bewusst nicht optimiert: Die Weltbox ist die
  achsenparallele Hülle der gedrehten Komponenten-Boxen (Diagnose 0.5.1:
  Kugel r = 60 cm ergibt Box ±80 cm), und die lokalen Mesh-Bounds aus dem
  Asset sind noch größer (Grunt etwa 1,5 × 2 m, Versuch 0.5.2 verworfen).
  Wirklich eng wären nur Knochenpositionen pro Frame. Das lohnt nicht,
  weil die Box zum Zielen nicht gebraucht wird: Zielpunkt ist die
  Boxmitte, die in den Screenshots gut auf dem Körper sitzt, und die
  Kandidatenauswahl nimmt den Winkel zur Mitte statt zur Box (siehe
  unten). Zu große Overlay-Rahmen sind nur ein Schönheitsfehler.
- [ ] Zielpunkt bei Teilsicht (Idee aus dem Strahlentest): Ist nur ein
  Teil des Gegners sichtbar, auf den sichtbaren Teil zielen statt auf
  die Mitte, zumindest als Option. Grundlage sind die fünf Strahlen.
  Vorbedingung: „frei“ unterscheiden in „Gegner getroffen“ und „nichts
  getroffen“. Ein Randpunkt neben dem Körper gilt heute als frei, weil
  der Strahl am Gegner vorbei ins Leere geht; als Zielpunkt taugen nur
  Strahlen, die den Gegner selbst treffen.
- [x] Verzögerung des Overlays beim Drehen messen (Hinweis: Heimdall
  zeichnet das Debug-Overlay nur alle 100 ms neu, `GameBridgeRuntime`; Timer 25 ms
  plus Übertragung) und bewerten, ob sie die Zielwahl stört.
  Ergebnis: Die Übertragung Mod → Heimdall ist vernachlässigbar (beide
  Seiten nutzen den Performance Counter; Aufnahme 14:25, 19 093 Frames:
  Median 70 µs, p99 164 µs; Frame-Abstand 16,7 ms, p99 18,2 ms). Der
  Nachlauf kam allein aus Heimdall (bis etwa 130 ms). Jetzt zeichnet das
  Overlay bei jedem neuen Frame neu, der Timer läuft bei sichtbarem
  Overlay mit 10 ms (Windows-Takt etwa 15,6 ms), sonst 25 ms. Eine
  Messzeile oben links zeigt Bildrate, Datenalter und Zeichendauer.
  Im Spiel (2560 × 1440, 23 Stichproben): 54–60 Bilder/s, Datenalter
  beim Zeichnen im Mittel 12–14 ms (max. 25 ms), Zeichnen 0,0–0,4 ms
  (max. 1,1 ms); subjektiv läuft das Overlay gut mit. Die Zielwahl
  liest die Daten direkt und hängt nicht am Overlay.
- [x] Kandidatenauswahl in **Winkeln statt Pixeln**: Blickstrahl aus
  Blickpunkt, Viewport und FOV berechnen; Winkelabstand zu jedem
  Gegner-Zielpunkt (Boxmitte, nicht die Box selbst, siehe „Engere
  Rahmen“) (3.6).
  Umsetzung: `ViewProjection` und `AngularTargets` (`src/Targeting/ViewAngles.cs`);
  der DRG-Snapshot trägt Projektion (Viewport, horizontales FOV) und
  Zielpunkte. Abstand = Winkel zur Boxmitte minus die Hälfte des
  Winkelradius der Box in Blickrichtung (Ellipse durch die Boxkanten),
  mindestens 0; so bleibt ein naher Gegner Kandidat, solange der Blick
  auf seinem Körper liegt, und die zu breiten Boxen stehlen kaum. Radius
  5°, bei Gleichstand gewinnt die nähere Mitte. Die Zielauswahl ist für
  DRG als Vorschau freigeschaltet, Zielklicks bleiben gesperrt. Im Spiel
  bestätigt: funktioniert gut, auch bei nahen Gegnern.
- [x] Zielbindung für Bewegtziele: statt I-DT-Fixation ein
  zielverankertes Verweilen (der Blick folgt dem Gegner, Smooth Pursuit);
  Hysterese und Mindestverweildauer. Neue Logik in `src/Targeting/` ohne
  UI-Abhängigkeit, mit Unit-Tests auf synthetischen Bahnen.
  Umsetzung: `GazeDwell` (`src/Targeting/GazeDwell.cs`). Bei jeder
  Aktualisierung (etwa 60 Hz) wird der nächste Kandidat zum über 40 ms
  gemittelten Rohblick bestimmt. Gebunden wird ein Gegner, der in den
  letzten 150 ms in mindestens 60 % der Beobachtungen und seit mindestens
  90 ms der nächste war; ein Wechsel braucht dieselbe Mehrheit
  (Hysterese), Freigabe nach 300 ms ohne Treffer oder sofort, wenn der
  Gegner verschwindet. Im Spiel bestätigt: flüssiger als die Fixation.
  Offen: Blinzeln und Blickproben geringer Konfidenz setzen die Auswahl
  noch sofort zurück (wie bei StS2); Startwerte in den Aufnahmen prüfen.
- [x] Priorität: Sichtlinie, Distanz, Winkel; das aktuelle Ziel wird
  bevorzugt (Hysterese). Gegner ohne Sichtlinie und tote Gegner sind
  ausgeschlossen. (Beobachtung: die Sichtlinie gilt im Game als unterbrochen, wenn der Gegner auch teilweise verdeckt ist. Ein Spieler würde den Gegner aber vielleicht trotzdem identifizieren. Das führt vielleicht zu Frust, wenn der Autosnap dann nicht funktioniert. Dafür brauchen wir noch ne Lösung, Mir ist aufgefallen, dass Durch Bewegung des Spielers und der Gegner die Sichtlinie manchmal nur ganz kurz unterbrochen wird, das ist auch ein Edge-Case den wir berücksichtigen sollten)
  Stand: weitgehend durch die vorigen Punkte abgedeckt. Tote Gegner
  sendet die Mod nicht; ohne Sichtlinie ist ein Gegner kein Kandidat, ein
  einziger freier Strahl genügt aber (Teilverdeckung bleibt wählbar), und
  kurze Unterbrechungen überbrückt die Haltezeit von 200 ms; das aktuelle
  Ziel ist über die Mehrheitsregel von `GazeDwell` bevorzugt. Eine
  Gewichtung nach Distanz entfällt vorerst; ob sie nötig ist, zeigen die
  Aufnahmen.
- [x] Modus-Taste (Profil-Hotkey) schaltet den Aim-Lock-Modus an und aus;
  im Modus zeigt das Overlay den Favoriten, **ohne** zu zielen.
  Umsetzung: Einstellung „Aim mode on/off (DRG)“, Standard F18 (darf sich
  mit dem Ziel-Rechtsklick überschneiden, den Aim-Lock-Profile nicht
  nutzen). Die Taste ist nur registriert, solange ein Aim-Lock-Profil
  lauscht und das Spiel im Vordergrund ist, und schaltet die
  Auswahl-Vorschau an und aus.
- [x] Mehrere passive Runs aufzeichnen; im Replay messen, wie oft der
  Favorit der Gegner ist, den man anschließend trifft (`drg_event` Treffer als
  Label), und bei welchem Radius und Verweilwert.
  Werkzeug: `Replay --drg-select --output <neu.csv> <sitzung.jsonl> …`
  (`src/Targeting/DrgSelectionReplay.cs`). Es spielt Blick und Frames durch
  die Live-Kette (Sichtlinien-Haltezeit, Winkel-Ranking, `GazeDwell`) für
  einen Parameter-Sweep (Radius 3/5/8°, Fenster 100/150/250 ms, mit und ohne
  Blinzel-Toleranz, nur nächster Kandidat als Basis). Label sind
  Spielertreffer: `damage` mit eigenem `shot` in den 300 ms davor (sonstiger
  Schaden kommt von Bosco, Mitspielern oder Kälte). Gemessen wird, ob der
  getroffene Gegner 0/150/300/500 ms vor dem Treffer Favorit war, für alle
  Treffer und für Ersttreffer (nach 1 s ohne Treffer auf ihn). Dazu kommt
  als Prüfwert der Median-Versatz des Rohblicks zum Fadenkreuz beim Treffen.
  Erste Auswertung (Aufnahme 14:25, 145 Treffer, 9 Ersttreffer): Favorit
  nur 13 % (5°). Ursache ist der Blick: Er lag beim Treffen stabil 425 px
  (15,6°) über dem Fadenkreuz, der Gegner nur 3,4° daneben. Der Tracker saß
  in dieser Sitzung also verschoben; die Aufnahme taugt nicht zum Abstimmen.
  Erkenntnis: Treffer sind ein gutes Label für eine laufende
  Versatzkorrektur des Blicks.
  Aufnahmen 21:58 und 22:09 (13 min, 698 Treffer, 92 Ersttreffer, Tracker
  frisch): Der Rohblick lag beim Treffen im Median 150–300 px über dem
  Gegner und wanderte in 8 Minuten von −41 auf −307 px; der Kopf bewegte
  sich dabei kaum (±1 cm seitlich, 60–67 cm Abstand, Korrelation zum
  Versatz höchstens 0,26). Vermutete Ursache: Tracker (Pupillengröße bei
  hell/dunkel, Kalibrierung), nicht die Sitzhaltung. Ergebnisse (Favorit
  beim Treffer, alle Treffer / Ersttreffer 300 ms vorher):
  nur nächster Gegner 5° 51 % / 33 %; 5° 150 ms 58 % / 24 %;
  5° 50 ms 60 % / 32 %; mit Versatzkorrektur 5° 50 ms 73 % / 37 %,
  3° 50 ms 70 % / 28 %. Blinzel-Toleranz ändert nichts. Bei Ersttreffern
  liegt der Blick in 68 von 92 Fällen auch korrigiert nicht innerhalb 5°
  um die Gegnermitte; das begrenzt die Ersttreffer, nicht die Parameter.
- [x] Startwerte für Radius, Verweildauer und Hysterese aus den Daten ableiten.
  Stand: Verweilfenster 50 ms (statt 150), Freigabe 300 ms, Radius 5°
  bleibt; dazu die Versatzkorrektur aus Treffern (`HitOffset`, Median der
  letzten 10 Treffer, ab 5 Treffern; lernt auch bei ausgeschalteter
  Vorschau; Anzeige in der Statuszeile des DRG-Overlays und im
  Verbindungsbereich von Heimdall). Im Spiel bestätigt: „sehr viel
  responsiver, passt viel besser“. Aufnahme 22:29 mit diesem Stand
  (164 Treffer, 29 Ersttreffer, Versatz 238 px = 10°): 5° 50 ms ohne
  Korrektur 35 % / 21 %, mit Korrektur 69 % / 45 %.

**Ergebnis:** belastbar gemessene Zielwahl; die Parameter sind aus Aufnahmen
begründet, nicht geraten.

#### D3. Aim-Lock (Closed Loop)

Stand 2026-12-25 (Mod 0.6.0, ungetestet im Spiel): Rückkanal, Drehung in
der Mod, Zustandsautomat und Sperren sind gebaut. Die Modus-Taste (F18)
schaltet Aus → Halten → Tippen → Automatisch → Aus; die Lock-Taste (F17,
abgefragt, nicht registriert) löst in Halten und Tippen aus. Halten: Lock,
solange die Taste gedrückt ist. Tippen: Druck lockt, nächster Druck oder ein
anderer gebundener Favorit gibt frei. Automatisch: jeder gebundene Favorit
wird gelockt. Gibt die Mod frei (eigene Maus, Ziel weg, Lobby), wartet der
Lock bis zum nächsten Tastendruck bzw. einem anderen Favoriten. `lock` wird
bei jeder Aktualisierung wiederholt und ist zugleich der Heartbeat (ohne
`lock` für 250 ms gibt die Mod frei); jede neue Lock-Generation ersetzt die
alte. Startwerte: 360°/s, Abbremsen unter 6°, Toleranz 0,3°, Freigabe bei
2° eigener Drehung (abklingende Summe, 0,2 s). Overlay: zweite Statuszeile
mit Modus und Lock-Zustand. Die D0-Spike-Tasten F7/F8 sind entfernt (F8 ist
Heimdalls Pause-Taste). Offen: als Client in Freundes-Lobbys ist
`FSDPrivateServer` vermutlich nicht gesetzt, dann verweigert die Mod den Lock.
Erster Spieltest (Auto-Modus): Drehgeschwindigkeit gut, Lock hält beim
Schießen, Übersteuern aber zu leicht und die Pause nach eigener Mausbewegung
zu lang (der Auto-Modus wartete auf einen anderen Favoriten). Geändert:
Freigabe erst ab 5° eigener Drehung, Auto lockt denselben Gegner nach 300 ms
wieder. Halten und Tippen noch nicht getestet.

- [x] Rückkanal App → Mod (`lock`, `release`; der wiederholte `lock` ist der
  Heartbeat; 3.5).
- [ ] Mod führt die Drehung pro Frame aus: begrenzte Winkelgeschwindigkeit,
  weiches Abbremsen, Ende bei Toleranz; optionales Nachführen, solange die
  Lock-Taste gehalten wird (Profil-Einstellung).
- [ ] Zustandsautomat in Heimdall (3.6): Idle → Kandidat → Lock → Halten →
  Freigabe. Freigabe bei eigener Mausbewegung über Schwellwert, Ziel
  tot oder ohne Sichtlinie, Blick verlässt das Ziel, Modus aus, Fokusverlust,
  veralteten Daten, Timeout oder fehlendem Heartbeat. (Hinweis: Hier müssen wir ein bisschen ausprobieren, wie sich das anfühlt und iterieren)
- [ ] Sicherheitssperren auf beiden Seiten: Die Mod verweigert den Lock
  in öffentlichen Lobbys (erlaubt: solo, Freundes- oder private Lobby) und stoppt ohne Heartbeat
  sofort. Heimdall sperrt den Lock während einer passiven Aufnahme (wie
  Zielklicks bei StS2) und bei pausiertem Tracking.
- [ ] Schwachstellen-Modus (nach dem normalen Lock): Bei Gegnern, bei
  denen die Boxmitte nicht reicht, auf einen bestimmten Teilbereich des
  Modells zielen (Schwachstelle, z. B. über Socket oder Knochen je
  Gegnerklasse). Quelle für die Schwachstellen je Gegner: Tabelle im
  DRG-Wiki, https://deeprockgalactic.fandom.com/wiki/Creatures
- [ ] Optionaler Fallback, falls die Mod-Rotation in D0 scheitert:
  relative `SendInput`-Bewegung im geschlossenen Regelkreis mit
  gemessener Sensitivität.
- [ ] Praxistest im Solo-Spiel: Lock-Erfolgsquote, Zeit bis zum Lock,
  Fehl-Locks und Abbrüche durch Nutzereingabe messen und dokumentieren.
  Danach Gegenprobe in einer Lobby mit Freunden (als Host und als Client).

**Ergebnis:** funktionsfähiger, jederzeit übersteuerbarer Aim-Lock im
Solo-Spiel und in Lobbys mit Freunden.

#### D4. Integration, Einstellungen und Abnahme

- [ ] WPF: DRG-Einstellungen (Modus- und Lock-Taste, Radius, Verweildauer,
  maximale Drehgeschwindigkeit, Nachführen an/aus) mit Validierung und
  Konfliktprüfung gegen bestehende Hotkeys.
- [ ] Mod-Build und Installation in `mod/DrgGazeBridge/README.md`
  dokumentieren; Root-README um das Profil ergänzen.
- [ ] Architekturdiagramm und Abschnitt 3 auf den Ist-Stand bringen; Erledigtes
  in den Status übernehmen.
- [ ] Optional: Treffer-Labels aus DRG im Replay für die Driftmodelle aus
  Strang 2, Schritt 4 nutzen (Lock-bestätigte Treffer als Residuum-Quelle).
- [ ] Gesamt-Praxistest beider Profile nacheinander: StS2 unverändert, DRG
  mit Modus, Lock und Freigaben.

**Ergebnis:** zwei abgenommene Spielprofile; der DRG-Aim-Lock ist bedienbar,
dokumentiert und reproduzierbar baubar.

### 3.2 Bedienkonzept

1. Game Bridge mit dem Profil „Deep Rock Galactic“ starten; DRG solo oder in
   einer Lobby mit Freunden.
2. Die **Modus-Taste** (Profil-Hotkey) schaltet den Aim-Lock-Modus ein; das
   Overlay zeigt den Modus dezent an.
3. Im Modus wird der Gegner hervorgehoben, auf den der Blick zielt
   (Winkelradius und kurzes Verweilen).
4. Lock-Auslösung (Profil-Einstellung, Standard aus D2 ableiten):
   **automatisch** nach dem Verweilen oder **auf Tastendruck** (Lock-Taste).
5. Die Mod dreht das Fadenkreuz den restlichen Weg bis auf den Zielpunkt und
   führt optional nach, solange die Lock-Taste gehalten wird.
6. Eigene Mausbewegung, erneute Modus-Taste oder Fokusverlust geben sofort frei.

### 3.3 Architektur

```mermaid
flowchart TD
    Beam["Beam SDK"] --> Session["TrackingSession<br/>Rohblick"]
    DRG["Deep Rock Galactic<br/>+ DrgGazeBridge (UE4SS)"] -->|"UDP 47322: drg_frame, drg_event"| Bridge["GameBridge<br/>(generisch)"]
    Bridge --> Profile["DrgProfile<br/>Parser, Prozess, Hotkeys"]
    Session --> Select["DrgTargetSelector<br/>Winkelabstand, Verweilen"]
    Profile --> Select
    Select --> Lock["AimLockController<br/>Zustandsautomat, Sperren"]
    Lock -->|"UDP 47323: lock, release, heartbeat"| DRG
    Lock --> Overlay["Overlay<br/>Favorit, Modus"]
    Bridge --> Recorder["GazeRecorder"]
```

Geplante Dateien in Heimdall (Namen vorläufig):

| Bereich | Dateien |
|---|---|
| Profil-Abstraktion | `src/GameBridge/Profiles/IGameProfile.cs`, `GameProfileRegistry.cs` |
| StS2 (verschoben, unverändert) | `src/GameBridge/Profiles/Sts2/` – Snapshot/Click-Records, `GameAim`, Prozessname |
| DRG | `src/GameBridge/Profiles/Drg/DrgMessages.cs`, `DrgProfile.cs`, `DrgCommandSender.cs` |
| Logik ohne UI | `src/Targeting/AngularTargeting.cs`, `PursuitDwell.cs`, `AimLockStateMachine.cs` |
| Tests | `tests/DrgMessageTests.cs`, `AngularTargetingTests.cs`, `AimLockStateMachineTests.cs` |

### 3.4 Profil-Abstraktion

`IGameProfile` bündelt, was heute verstreut fest verdrahtet ist: den
Prozessnamen für die Vordergrundprüfung (`GameBridgeRuntime`), Empfangsport
und optional Rückkanal-Port, Parser/Validierung je Nachrichtenart, die Art der
Interaktion (`UiClickSelection` für StS2, `AimLock` für DRG), den Hotkey-Satz
mit Konfliktprüfung und die Overlay-Fabrik. Gemeinsam bleiben UDP-Empfang mit
Zählern und Fehlern, Frische-, Fokus- und Aufnahmesperren, native Overlays,
message-only-Hotkey-Fenster und Recorder. Ein Profilwechsel ist nur bei
gestoppter Bridge erlaubt.

### 3.5 Protokoll (Entwurf, JSON über UDP localhost)

Getrennte Ports vermeiden Kollisionen, falls beide Mods installiert sind:
StS2 47321 (bestehend), DRG Mod → App **47322**, App → Mod **47323**.
Alle DRG-Nachrichten tragen `"v":1`. Koordinaten sind Bildschirm-Pixel
(Fensterposition und DPI wie bei StS2 umgerechnet), Winkel sind Grad.

```jsonc
// Mod → App, ca. 60 Hz
{"k":"drg_frame","v":1,"seq":1234,
 "win":{"x":0,"y":0,"w":2560,"h":1440,"scale":1.0},
 "cam":{"pos":[x,y,z],"rot":[pitch,yaw,roll],"fov":90.0},
 "session":{"mode":"solo","in_mission":true},
 "enemies":[{"id":"e_4711","cls":"ENE_Spider_Grunt_Normal_C","alive":true,"los":true,"dist":1830.0,
             "aim":[1402.5,688.1],"rect":[1360,640,90,110]}]}

// Mod → App, bei Ereignis
{"k":"drg_event","v":1,"seq":1240,"type":"hit","target_id":"e_4711"}   // shot | hit | kill | mission_start | mission_end

// App → Mod
{"k":"lock","v":1,"seq":88,"target_id":"e_4711","max_deg_s":360,"tol_deg":0.5,"follow":true}
{"k":"release","v":1,"seq":89,"reason":"user_mouse"}
{"k":"heartbeat","v":1,"seq":90}   // ca. 10 Hz; ohne Heartbeat > 250 ms gibt die Mod frei
```

Grenzen wie bei StS2: höchstens 1000 Gegner pro Frame (praktisch nur die
nächsten N mit Sichtlinie), Paket ≤ 64 KiB; ungültige Nachrichten werden
gezählt und verworfen. `aim` ist der projizierte Zielpunkt (z. B. Körpermitte,
Kopf als spätere Option), `rect` die projizierte Bounding-Box.

### 3.6 Zielwahl und Aim-Lock

**Winkelabstand:** Aus Blickpunkt `g`, Viewport-Mitte `c`, Breite `w` und
horizontalem FOV ergibt sich die Blickrichtung
`θx = atan((gx − cx) / (w/2) · tan(FOV/2))` (vertikal analog mit dem
Seitenverhältnis). Der Abstand zu einem Gegner ist der Winkel zwischen
Blickstrahl und Richtung zum Zielpunkt, abzüglich der halben Winkelgröße
der Bounding-Box. Startradius ca. 3–5°; der endgültige Wert kommt aus D2.

**Verweilen statt Fixation:** Ein Kandidat gilt als gewählt, wenn der Blick
über ein Fenster (Start ca. 120–200 ms) überwiegend innerhalb des Radius
dieses Gegners liegt, unabhängig davon, ob Gegner oder Kamera sich bewegen.
Hysterese: Das aktuelle Ziel wird erst gewechselt, wenn ein anderer
Kandidat deutlich näher ist.

**Zustandsautomat** (`AimLockStateMachine`, rein und testbar):
`Aus → Bereit → Kandidat → Lock (Drehen) → Halten (Nachführen) → Freigabe → Bereit`.
Übergänge in die Freigabe: Mausbewegung des Nutzers über Schwelle (aus dem
Raw-Delta der Mod oder einer `GetCursorPos`-Differenz), Ziel tot oder ohne
Sichtlinie, Blick länger als ca. 300 ms außerhalb des Radius, Modus aus,
Fokusverlust, `drg_frame` älter als ca. 150 ms, maximale Lock-Dauer
überschritten, Aufnahme aktiv.

**Drehung in der Mod:** pro Frame die Soll-Rotation zum Zielpunkt aus Kamera-
und Gegnerposition berechnen, den Schritt auf `max_deg_s · dt` begrenzen, nahe
dem Ziel weich abbremsen und bei `tol_deg` in „Halten“ wechseln. Das ist
präziser als eine Mausinjektion durch Heimdall, weil die Mod Kamera und Ziel
im selben Frame kennt. Fallback (nur falls D0 dagegen spricht): relative
`SendInput`-Bewegung mit gemessener Sensitivität und Regelkreis über die
`aim`-Positionen aus `drg_frame`.

### 3.7 Mod `mod/DrgGazeBridge/` (UE4SS, C++)

- **Technik:** UE4SS-C++-Mod (DLL im UE4SS-Mods-Ordner), gebaut mit MSVC
  gegen die UE4SS-Header; nicht Teil von `dotnet build`. Lua-Mods von UE4SS
  bieten ohne Zusatzbibliothek keine Sockets und scheiden für die Bridge aus.
- **Geprüfte Klassen (D0, Header-Dump 2026-12-22, UE 4.27, `FSD.hpp`):**

  | Zweck | Klasse / Member | Bemerkung |
  |---|---|---|
  | Gegner, laufend | `AEnemyDeepPathfinderCharacter` (→ `ADeepPathfinderCharacter` → `AFSDPawn`) | Glyphiden: `ASpiderEnemy`, Blueprints `ENE_Spider_*_C` (z. B. `ENE_Spider_Grunt_Normal_C`, `_Swarmer`/`_Spawn`, `_Tank_Normal`, `_Spitter`, `_Exploding`); Health in `HealthComponent` |
  | Gegner, stationär/sonstige | `AEnemyPawn` (→ `AFSDPawn`) | z. B. `ACaveLeech`, `AShootingPlant`, `AFacilityTurret`; Health in `Health`, `CenterMassSocketName` als Zielpunkt |
  | Gemeinsame Basis | `AFSDPawn` | `GetHealthComponent()`, `GetAttitude()` → `EPawnAttitude` (Friendly 0, Neutral 1, **Hostile 2**). Auch Bosco und MULE sind `AFSDPawn` – deshalb nach Attitude filtern, nicht nur nach Klasse |
  | Health | `UEnemyHealthComponent` → `UHealthComponent` → `UHealthComponentBase` | `IsAlive()`, `IsDead()`, `GetHealth()`, `GetHealthPct()`; Delegates für Schaden/Treffer (`HitSig`, `DamageSig`) als Quelle für `hit`/`kill` |
  | Spielercharakter | `APlayerCharacter` (Blueprint `BP_PlayerCharacter_C`) | |
  | Controller | `AFSDPlayerController` (Blueprint `BP_NetworkPlayerController_C`) | Engine: `GetControlRotation()`, `SetControlRotation()`, `ProjectWorldLocationToScreen()`, `LineOfSightTo()` |
  | Kamera | `AFSDPlayerCameraManager` (Blueprint `BP_FSDCameraManager_C`) | Engine: `GetCameraLocation()`, `GetCameraRotation()`, `GetFOVAngle()` |
  | Sitzung | `UFSDGameInstance` | `SoloSession`, `FSDPrivateServer`, `FSDPassword`; `FSDCreateSession(..., bFriendsOnly)`; `IsSingleplayer()` in `UActorFunctionLibrary` |
  | Spielzustand | `AFSDGameState` (Blueprint `BP_GameState_C`) | |

  **Offen:** Ob sich die Lobby-Sichtbarkeit (Freunde/öffentlich) auch **als
  Client** zuverlässig lesen lässt; `bFriendsOnly` ist nur Parameter beim
  Erstellen. Bis dahin sperrt die Mod hart nur, was sicher erkennbar ist.
- **Hooks:** Tick des lokalen `AFSDPlayerController` bzw.
  `AFSDPlayerCameraManager` für Kamera und Rotation; Gegner als `AFSDPawn`
  mit `GetAttitude() == Hostile` und `IsAlive()` sammeln; Sichtlinie per Line
  Trace bzw. `LineOfSightTo`; Projektion mit `ProjectWorldLocationToScreen`;
  Treffer und Kill über die Delegates der Health-Komponente.
- **Threading:** Spieldaten auf dem Game-Thread erfassen; Senden und
  Empfangen in einem eigenen Thread mit begrenzter Queue (wie die
  StS2-Mod mit `Channel`). Lock-Befehle werden im nächsten Tick angewandt.
- **Selbstschutz:** Beim Start die Klassen prüfen; bei Abweichung nur einen
  Heartbeat mit Fehlerstatus senden. Lock nur solo oder in einer Freundes-
  bzw. privaten Lobby (Host oder Client); in öffentlichen Lobbys `lock`
  ablehnen und als Fehler melden.

### 3.8 Sicherheit und Fairness

- Der Aim-Lock ist Opt-in: Profil wählen, Bridge starten, Modus einschalten.
- **Nutzungsrahmen (entschieden 2026-12-22):** erlaubt solo und in
  Multiplayer-Lobbys mit Freunden, als Host oder Client. Gespielt wird nur mit
  Freunden, die vom Aim-Lock wissen; damit ist niemand unfreiwillig betroffen.
- Nicht in öffentlichen Lobbys mit Fremden; die Mod erzwingt das zusätzlich,
  sofern sich die Lobby-Sichtbarkeit auslesen lässt (D0).
- Bestehende Sperren gelten weiter: Tracking-Frische, Fokus, Pause,
  passive Aufnahme. Ein Fehler beendet den Lock, nie umgekehrt.
- Physische Maus und Tastatur haben immer Vorrang.

### 3.9 Offene Entscheidungen

- Lock-Auslösung standardmäßig automatisch oder per Taste (Daten aus D2).
- Zielpunkt Körpermitte oder Kopf, gegebenenfalls pro Gegnerklasse.
- Ob Treffer-Labels aus DRG in die Driftmodelle aus Strang 2 einfließen.

## 4. Risiken

- **StS2-Mod-API ändert sich:** Early Access; Teile der Community-Mods
  verlangen den Beta-Branch. Details (Node-Klassen, Hooks für Klick-Events)
  gegen den dekompilierten Code prüfen (GDRETools auf `sts2.pck`).
- **Erfolge:** Laut einer Community-Wiki-Seite werden in StS2 mit Mods keine
  Erfolge freigeschaltet. Nicht selbst geprüft.
- **Head Pose:** Die Stabilität der Head-Pose-Daten ist offen; davon hängt
  Head Compass ab.
- **Label-Rauschen:** Klicks ohne vorherigen Blick (Gewohnheit, Hotkeys)
  verfälschen das Lernen. Qualitäts-Gate und Ranker-Merkmale sollen das
  abfangen.
- **Mehrere Monitore / Layoutwechsel:** zunächst nicht unterstützt.
- **Online-Anti-Cheat:** Für Spiele mit Anti-Cheat ist Bildschirmanalyse mit
  Eingabe-Injektion riskant. Für StS2 (Singleplayer, manueller Klick) nicht
  relevant; für DRG siehe die nächsten Punkte.
- **DRG – Fairness und Mod-Regeln:** Offizielle DRG-Mods sind in
  Sandbox/Approved/Verified eingeteilt. Sandbox-Mods laufen nur mit
  Modded-Save und nicht auf Vanilla-Servern. Eine UE4SS-Mod läuft außerhalb
  dieses Systems und ist für andere Spieler unsichtbar. Rahmen: solo und mit
  Freunden, nicht öffentlich (3.8). Ob DRG UE4SS-Mods technisch erkennt, ist
  nicht geprüft.
- **DRG – Spiel-Updates:** Klassen-, Funktions- und Offset-Namen können sich
  mit Updates ändern. Die Mod prüft beim Start die erwarteten Klassen und
  meldet sich andernfalls ab, statt fehlerhafte Daten zu senden.
- **DRG – Blick bei Bewegtzielen:** Webcam-Gaze ist auf Distanz ungenauer als
  die Gegnergröße, und der I-DT-Detektor erkennt Smooth Pursuit nicht als
  Fixation. Deshalb Winkelradius und zielverankertes Verweilen (D2) statt
  Pixel-Fixationen.
- **DRG – Kontrollverlust:** Ein Lock darf den Spieler nie gegen seinen Willen
  festhalten. Jede eigene Mausbewegung über Schwellwert, Modus aus,
  Fokusverlust oder fehlender Heartbeat beendet ihn sofort.

## 5. Quellen

- Slay the Spire II Modding (ModSmith): https://cpimhoff.github.io/Sts2-ModSmith/docs/setup/manual.html
- Dekompilieren von StS2: https://cpimhoff.github.io/Sts2-ModSmith/docs/setup/decompile.html
- BayesGaze (Bayessche Zielwahl): https://dumas.ccsd.cnrs.fr/INRIA/hal-03288767
- RE-UE4SS (Unreal-Scripting-System, C++- und Lua-Mods): https://github.com/UE4SS-RE/RE-UE4SS
- DRG-Modding-Dokumentation der Community: https://drg-modding.github.io/docs/guides/basic-modding-guide.html
- DRG Modding Support FAQ (Sandbox/Approved/Verified): https://www.deeprockgalactic.com/modding-support-faq
