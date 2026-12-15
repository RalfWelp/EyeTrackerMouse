# Plan: Gaze-Zielerkennung mit lernender Drift-Kompensation

Stand: 2026-12-13 · Recorder, Fixationsdetektor und vorläufige Mod-Bridge implementiert; gemeinsame Runs explorativ ausgewertet, Abnahme offen.

## 0. Roadmap und nächste Schritte

Die folgenden Arbeitspakete für Grundlagen und Oberfläche sind priorisiert.
Die fachliche Roadmap zur Zielerkennung kann unabhängig davon weiterlaufen.
Offene Kästchen kennzeichnen noch nicht abgenommene Arbeiten, nicht zwingend
fehlende Implementierungen.

### 0.1 Grundlagen und Oberfläche – empfohlene Reihenfolge

#### A. Lizenz-Check

- [x] Projektdateien, direkte Abhängigkeiten und versionierte Assets sichten
  und den vorläufigen Befund dokumentieren.
- [x] MIT als Lizenz für den eigenen Projektcode wählen.
- [ ] Offene Rechte und Bedingungen für eine konkrete Veröffentlichung klären.
- [ ] Bedingungen für neue UI-Bibliotheken und Piktogramme vor ihrer Auswahl
  prüfen. Bei unklaren Rechten keine Freigabe zur Veröffentlichung annehmen.

**Ergebnis:** nachvollziehbare Übersicht der verwendeten Komponenten,
Bedingungen und noch zu klärenden Punkte.

Der vorläufige Befund und die offenen Schritte stehen in der
[Lizenzanalyse](./LIZENZ_ANALYSE.md).

#### B. Architektur-Blockdiagramm

Ein erster [Mermaid-Entwurf](./diagramme/ARCHITEKTUR.md) zeigt den Ist-Zustand
und geplante Erweiterungen; er ist kein formales SysML-Modell.

- [ ] Das Gesamtsystem und seine Grenzen darstellen: App, Beam SDK, Spiel,
  Mod, lokale Kommunikation, Aufzeichnung und Replay.
- [ ] Module, Abhängigkeiten und wesentliche Datenflüsse zeigen; vorhandene und
  geplante Komponenten eindeutig unterscheiden.
- [ ] Diagramm gegen den aktuellen Code prüfen und für spätere Änderungen
  auffindbar dokumentieren.

**Ergebnis:** verständliche Übersicht des Ist-Zustands und der geplanten
Erweiterungen als Grundlage für die UI-Aufteilung.

#### C. Projektordnerstruktur aufräumen

- [x] Bestehende Ordner und Dateien sichten und anhand der Systemübersicht
  eine übersichtliche Struktur für Code, Dokumentation, Tests, Werkzeuge und
  Mod vorschlagen.
- [x] Zusammengehörige Dateien behutsam verschieben; Aufzeichnungen,
  Nutzerdaten und generierte Dateien nicht ungeprüft löschen.
- [x] Projektdateien, Skripte und Dokumentationslinks an geänderte Pfade
  anpassen; bestehende Speicherorte und Abläufe berücksichtigen.
- [x] App, Mod und Tests nach der Umstrukturierung bauen beziehungsweise
  ausführen und die Dokumentation aktualisieren.

**Ergebnis:** nachvollziehbare Projektstruktur ohne Verlust von Daten oder
Funktionsfähigkeit.

#### D. UI-Konzept und Technologiewahl

- [x] Wesentliche Nutzeraufgaben und Navigation skizzieren; Debug- und
  experimentelle Funktionen für einen separaten Developer-Bereich vorsehen.
- [x] WinForms und geeignete Alternativen für die bestehende Anwendung
  vergleichen, einschließlich Aufwand, Wartbarkeit, Overlay-Unterstützung
  und Lizenzbedingungen; Entscheidung vor einem größeren Umbau treffen.
- [x] Open-Source-Piktogramm-Sammlungen und ihre Lizenzen prüfen.
- [x] Flat Design im Dark Mode mit Goldgelb als Akzentfarbe für beispielsweise
  Graphen und Piktogramme entwerfen.
- [x] Ansicht für Keybindings von Klick- und Rotationstasten, Game Bridge mit
  Profilauswahl und Visual-Einstellungen mit Overlay-Vorschau skizzieren.
  Aktuell ist Slay the Spire II das einzige Spielprofil.

**Ergebnis:** abgestimmtes UI-Konzept und begründete Technologiewahl, ohne
bereits die gesamte Oberfläche umzubauen.

##### Technologievergleich – Entscheidung: WPF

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

**Entscheidung:** WPF für die neue Oberfläche. Ein separater UI-Entwurf dient
zur Abstimmung. Die WPF-Hülle mit sechs WPF-Seiten und eingebettetem
WinForms-Backend startet standardmäßig; das bisherige Fenster bleibt über
`dotnet run -- --winforms` erreichbar. Windows-Eingabe und Overlays müssen
in der WPF-Hülle mit Tracker und Spiel geprüft werden.

##### Piktogramme

| Sammlung | Stil | Lizenz und Bedingung |
|---|---|---|
| [Lucide](https://lucide.dev/icons/) | Einheitliche Linien-Icons; Empfehlung für den Entwurf | [ISC](https://lucide.dev/license); einige von Feather abgeleitete Icons zusätzlich mit MIT-Hinweis. Copyright- und Lizenztexte bei Übernahme beilegen. |
| [Material Symbols](https://fonts.google.com/icons) | Umfangreiche Symbolsammlung | [Apache 2.0](https://github.com/google/material-design-icons/blob/master/LICENSE); Hinweise und Bedingungen bei Übernahme prüfen und beilegen. |

Im separaten WPF-Entwurf und der optionalen WPF-Hülle werden Lucide-Icons über
[MahApps.Metro.IconPacks.Lucide 6.2.1](https://www.nuget.org/packages/MahApps.Metro.IconPacks.Lucide/6.2.1)
verwendet; das Paket ist MIT-lizenziert. Für die Lucide-Icons gelten die oben
verlinkten Lizenzbedingungen. Die Lizenz- und Copyright-Hinweise stehen in
[`THIRD_PARTY_NOTICES.txt`](../THIRD_PARTY_NOTICES.txt) und werden beim Build
mitkopiert; ein vollständiges Release-Paket ist gesondert zu prüfen.

##### Navigations- und Layoutentwurf

![WPF-Entwurf von Project Heimdall mit goldgelben Akzenten](bilder/project-heimdall-ui-entwurf.png)

Die Abbildung zeigt den separaten WPF-Demonstrator, Stand 13.12.2026.
Seine Navigation wechselt zwischen Beispielseiten; Werte, Schalter und
Aktionen sind nicht mit der Anwendung, Beam oder dem Spiel verbunden. Der
Screenshot liegt im Projekt, der Quelltext des Demonstrators derzeit nur im
Sitzungsordner. Die spätere WPF-Hülle ist funktional mit der Anwendung
verbunden. Status, Gaze Recorder, Game Bridge, General Settings und Visual Settings
sind WPF-Seiten; auch Gaze Correction und seine interaktiven Kurvenvorschauen
verwenden WPF. Backend und einige Dialoge verwenden weiterhin WinForms. Die
vollständige WPF-Migration steht noch aus. Die Berechnung der manuellen
Blickkorrektur, die Einstellungsübernahme mit Hotkey-/Speicher-Rollback,
die Aufnahme-Session mit ihren Datenabonnements, deren Startprüfungen und der
Aufnahme-Controller samt Bedienzustand und Start-/Stopp-Ablauf sowie die
Frischeprüfung und Recovery-Zustandssteuerung für Trackingdaten sind aus der
Oberfläche herausgelöst. Für die Game Bridge liegen Blickauswahl,
Hotkey-Registrierung, Interaktionssperren und geprüfte Zielaktionen in einem
gemeinsamen, vom WinForms-Control unabhängigen Auswahl-Controller. Ein
weiterer Controller verwaltet den Game-Bridge-Listener, dessen Status und
die Aufnahmesperre. Das Hauptfenster erzeugt und verwaltet diesen Controller;
das Game-Bridge-Control erhält ihn von außen und kann abgelöst werden, ohne
den Listener zu beenden. Dabei werden Auswahl und Zielklicks sicher gestoppt.
Aufnahme und Tracking greifen auf die Controller statt auf das
Game-Bridge-Control zu. Listener-, Overlay- und Aufnahmeänderungen werden
vom Controller veröffentlicht, sodass das Control auch bei externen Aktionen
seine Anzeige synchronisiert. Sichtbarkeit und gedrosselte Snapshots der
Diagnoseliste verwaltet ebenfalls der Controller; beide Oberflächen abonnieren
denselben Zustand. Die WPF-Seite startet und
stoppt den Listener, schaltet das Test-Overlay sowie die Auswahl und
Zielklicks direkt über den Controller; Listenerfehler erscheinen in einem
WPF-Dialog. Auswahl-Hotkeys verwenden ein eigenständiges Windows-Nachrichtenfenster
statt des Handles des WinForms-Controls; bei dessen Verlust werden Auswahl
und simulierte Eingaben gestoppt.
Das Fenster bindet weiterhin Aufnahme, Tracking und Game Bridge aneinander.
Ein vom Control unabhängiger Game-Bridge-Ablauf koordiniert Timer, Hotkeys,
Overlays und Diagnoseaktualisierung. WPF und WinForms beziehen Status und
Bedienzustand aus einer gemeinsamen Darstellung des Controllers und Ablaufs;
die WPF-Anzeige benötigt das Game-Bridge-WinForms-Control nicht mehr. Der Ablauf
verwendet einen Dispatcher-Timer und bezieht die weiterhin WinForms-basierten
Windows-Overlays über Schnittstellen. Der Beam-Verbindungslebenszyklus, die
zugehörigen Bildschirmgrenzen sowie das Einlesen und die Frischebewertung der
Tracking-Samples liegen außerhalb des Hauptfensters. Der Tracking-Timer läuft
über einen eigenständigen Dispatcher-Dienst; das Fenster steuert ihn weiterhin.
Entscheidungen für Pause und Wiederaufnahme bei Trackingverlust liegen im
gemeinsamen Cursor-Zustand. Ein separater Dienst steuert die Cursorbewegung
einschließlich Halt-Taste und Filter-Reset; Anzeigen und Fehlertexte verbleiben
teilweise im Fenster. Tracking-, Blick- und Cursor-Aktionstexte beziehen WPF und
WinForms aus einem gemeinsamen Anzeigezustand; die frischeabhängige Bereitstellung
des Blickpunkts für das Dashboard liegt ebenfalls außerhalb des Fensters. Teile der Dialoge,
der Anwendungslebenszyklus und die Navigation liegen noch in der eingebetteten
WinForms-Oberfläche.

Der Entwurf verwendet unter anderem Hintergrund `#11141C`, Seitenleiste
`#191E27`, Karten `#222832`, helle Schrift `#F3F4F7` und den goldgelben
Hauptakzent `#E8B94F`. Der aktive Menüpunkt und Warnhinweise verwenden
abgestimmte hellere Goldtöne. Die Abbildung zeigt die Game-Bridge-Seite;
die Illustrationen der übrigen Seiten folgen derselben Gestaltung.

Das Auge-Cursor-Motiv verwendet den goldgelben Akzent und ist als Logo in der
WPF-Navigation sowie als Symbol für Fenster, Taskleiste und ausführbare Datei
eingebunden. Die ICO-Datei enthält mehrere Größen für unterschiedliche DPI.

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

Der Ausschnitt zeigt exemplarisch die Game-Bridge-Seite; Schaltflächen und
Zustände werden im tatsächlichen UI passend zu Verbindung, Fokus und
Aufnahmezustand aktiviert oder gesperrt. Text ist ein Konzept, keine
Festlegung auf eine neue UI-Sprache.

| Bereich | Inhalt |
|---|---|
| **Übersicht** | Beam-Verbindung, Trackingzustand, Cursor aktiv/pausiert, Fehler und Pause/Aktivieren; Zugriff auf Kalibrierung. |
| **Keybindings** | Pause, Klick links/rechts und Auswahlrotation mit Konfliktprüfung und verständlichen Hinweisen. Die Belegung für Rotation und Zielklicks ist derzeit fest; ihre Konfigurierbarkeit ist neu zu implementieren. |
| **Game Bridge** | Spielprofil, Verbindungsstatus und Start/Stopp; Zugriff auf den Zielauswahltest. Zielklicks bleiben separat und ausdrücklich zu aktivieren. Das Dropdown zeigt vorerst nur Slay the Spire 2; Hinzufügen und Löschen sind klickbare Platzhalter. Eine echte Profilverwaltung und der Wechsel zwischen Spielen sind noch nicht implementiert. |
| **Visual** | Overlay-Vorschau sowie Farbe, Transparenz, Linienbreite und Breite des äußeren Verlaufs; bereits verfügbare Farbe, Deckkraft, Rahmenbreite und Eckenradius erhalten. |
| **Developer** | Recorder und Replay-Hinweise, detaillierte Spielereignisse, Diagnose-Overlay, Filterparameter, manuelle Kurven und experimentelle Einstellungen. Funktionen bleiben erreichbar. |

**Gestaltung:** flache dunkle Flächen, helle Beschriftung, Goldgelb als Akzent
für aktive Navigation, Bedienelemente und Graphen. Eine seitliche Navigation,
gruppierte Einstellungskarten und schlichte Schalter orientieren sich am
gewünschten Stil, mit eigenem Branding. Icons stets mit Text
kombinieren; Status und Fehler nicht allein über Farbe vermitteln. Lesbare
Kontraste, Tastaturbedienung, DPI-Skalierung und ausreichend Platz bei kleinerem
Fenster prüfen. Das bestehende helle Thema und gespeicherte Einstellungen
nicht ohne ausdrückliche Entscheidung entfernen.

**Sicherheit:** Die bestehenden Pausen-, Fokus-, Frische- und
Aufnahmesperren sowie Fehleranzeigen bleiben erhalten. Eine Änderung der
Navigation darf nicht unbeabsichtigt Eingaben aktivieren; Zielklicks bleiben
Opt-in und während passiver Aufnahmen deaktiviert.

**Sprache und Titelleiste:** Die tatsächliche Anwendung erhält eine zum
UI-Schema passende Titelleiste. Englisch ist die Standardsprache; Deutsch,
Spanisch und Französisch sind wählbar. Die Lokalisierung umfasst nicht nur
Navigation und Einstellungen, sondern auch Kalibrierung, Overlays, Status-,
Validierungs- und Fehlermeldungen. Sprache und übrige Einstellungen müssen
beim Umbau erhalten beziehungsweise zuverlässig gespeichert werden.
Fehlende Übersetzungen dürfen nicht unbemerkt als vollständig gelten.

**Quellen:** [WinForms](https://learn.microsoft.com/en-us/dotnet/desktop/winforms/overview/),
[WPF](https://learn.microsoft.com/en-us/dotnet/desktop/wpf/overview/),
[WinUI-Migration](https://learn.microsoft.com/en-us/windows/apps/get-started/line-of-business/migrate-winforms-patterns),
[Avalonia](https://avaloniaui.net/avalonia).

#### E. Overlay gestalten und konfigurieren

- [ ] Zahl oben links am Rahmen entfernen.
- [ ] Transparenzverlauf nach außen um den Rahmen gestalten, zunächst mit
  etwa 10 px Breite.
- [ ] Farbe, Transparenz, Linienbreite und Breite des Verlaufs konfigurierbar
  machen und eine Vorschau im UI-Konzept vorsehen.
- [x] WPF: Overlay-Profile unter „Visual Settings“ mit Farben, Transparenz,
  Rahmenbreite und Eckenradius bearbeiten und mit schematischer Live-Vorschau
  darstellen. Ein eigener Speicherablauf unterscheidet neue Profile von Änderungen
  an vorhandenen Profilen; das aktive Profil wird in der Game Bridge ausgewählt.
  Die Breite des äußeren Verlaufs bleibt offen.
- [ ] Darstellung und Einstellungen am Gaming-PC mit der tatsächlich
  verwendeten Auflösung und Skalierung manuell prüfen.

**Ergebnis:** konfigurierbares Overlay, dessen Darstellung und Vorschau auf
dem Zielsystem geprüft sind.

#### F. Oberfläche umsetzen

- [x] Optionale WPF-Hülle mit Seitenleiste und eingebetteter Bestandsoberfläche
  erstellen; Startzustand, Navigation und geordnetes Schließen automatisiert
  prüfen. Tracker, Spiel, Overlays und Schließen während einer Aufnahme müssen
  zusätzlich manuell geprüft werden.
- [x] Statusseite mit Trackingstatus, Bewegungsmodus und Cursorsteuerung nativ
  in WPF darstellen und an die bestehenden Sicherheitsprüfungen anbinden.
  Das Dashboard visualisiert SDK-Verbindung, frische Blickdaten, Cursorstatus,
  Roh- und korrigierten Blickpunkt auf den virtuellen Desktop-Grenzen sowie
  aktive Filter und Recovery; die vollständigen Einstellungsdetails bleiben
  aufklappbar. Startzustand, Trackingverlust, Recovery, veraltete Daten und
  Koordinatenabbildung sind isoliert geprüft; Bedienung und Live-Aktualisierung
  mit einem aktiven Tracker bleiben zu prüfen.
- [x] Gaze Recorder nativ darstellen und an den bestehenden Recorder samt
  Sicherheitsprüfungen anbinden. Ordner, Optionen, Status und Sperrzustände
  sind isoliert getestet; Aufnahme, Fehlerdialoge und Schließen während einer
  Aufnahme mit Tracker und Spiel müssen noch praktisch geprüft werden.
  Eingaben, Auswahl und Scrollleisten auf Status und Recorder sind im dunklen
  Farbschema gestaltet. Fokusrahmen für Navigation, Buttons und Listeneinträge
  verändern deren Layout nicht; dies ist isoliert getestet. Eine vollständige
  visuelle Abnahme steht noch aus.
- [x] Game Bridge nativ mit Piktogrammen und den bestehenden Sicherheitsprüfungen
  anbinden. Die Elementliste ist zunächst ausgeblendet und per Schaltfläche
  einblendbar; ihre Zeilen werden ohne vollständigen Neuaufbau aktualisiert.
  Das Profil-Dropdown zeigt das vorhandene Spiel; Hinzufügen und Löschen sind
  ausdrücklich gekennzeichnete Klickdummys ohne Profiländerung.
  Liste und Scrollleisten folgen dem dunklen Design mit goldgelber Auswahl.
  Listenaktualisierung und Sperren sind automatisiert geprüft; Darstellung,
  Flackerfreiheit, Hotkeys und Overlays im echten Spiel bleiben zu prüfen.
- [x] Gaze Correction mit WPF-Bedienelementen und interaktiven WPF-Vorschauen
  integrieren. Entwürfe, Moduswechsel, Parameter,
  Navigation, Pausenzustand sowie Vorschaugrößen und Scroll-Beschneidung sind
  automatisiert geprüft. Kalibrierung,
  Dialoge, Kurvenbedienung und Overlay mit Tracker sowie bei verschiedenen
  Bildschirmgrößen und DPI-Skalierungen bleiben praktisch zu prüfen.
- [x] General Settings in WPF nach Eingabe, Tracking, Filtern, Overlay und
  Darstellung gruppieren. Profil-Roundtrip, Validierung, Entwürfe und die
  Aufnahmesperre sind automatisiert geprüft. Die Overlay-Farbwahl verwendet
  einen dunklen WPF-Dialog mit Farbfläche, RGB-Reglern und Hex-Eingabe;
  Abbrechen verwirft die Auswahl. Dateidialoge sowie die
  tatsächliche Übernahme mit Tracker und Hotkeys bleiben praktisch zu prüfen.
- [ ] Bestehende Oberfläche vollständig nach WPF migrieren und die Titelleiste
  an das gewählte Schema anpassen; bestehende Windows-Funktionen und
  Sicherheitsmechanismen beibehalten.
  - [x] Aufnahme- und Game-Bridge-Kern, Sicherheitszustände und
    Einstellungen schrittweise von WinForms-Bedienelementen trennen;
    Auswahl-Hotkeys über ein separates Nachrichtenfenster anbinden.
  - [x] Game-Bridge-Aktualisierung, Hotkey-Verarbeitung und Overlay-Koordination
    aus dem WinForms-Control herauslösen; Diagnosezustand ist gemeinsam.
  - [x] Game-Bridge-Status und Bedienzustand direkt an WPF anbinden; gemeinsame
    Darstellung und Sicherheitszustände bleiben für den WinForms-Fallback erhalten.
  - [x] Game-Bridge-Timer vom WinForms-Timer lösen; Aktualisierung, Start/Stopp
    und Sicherheitsprüfungen in WPF und im WinForms-Fallback automatisiert prüfen.
  - [x] Game-Bridge-Overlays über Schnittstellen vom Ablauf abgrenzen; die
    bestehenden WinForms-/Windows-Fenster zunächst unverändert beibehalten.
  - [ ] Klickdurchlässige Darstellung und Fokusverhalten der Overlays im echten
    Spiel und bei verschiedenen DPI-Werten praktisch prüfen; eine spätere
    WPF-Implementierung muss dieselben Eigenschaften erhalten.
  - [x] Beam-Verbindungslebenszyklus und Bildschirmgrenzen aus dem Hauptfenster
    in einen eigenständigen Dienst auslagern; bei Displaywechsel bleibt die
    abgetrennte Verbindung bis zum Ende der Aufnahme erhalten.
  - [x] Tracking-Samples unabhängig vom Hauptfenster einlesen und deren
    Frische, Verlust und SDK-Fehler auswerten.
  - [x] Tracking-Timer vom WinForms-Timer lösen und seinen Lebenszyklus für
    WPF und den WinForms-Fallback automatisiert prüfen.
  - [x] Sicherheitsentscheidungen bei Trackingverlust und Wiederaufnahme
    einschließlich Klickfreigabe in den gemeinsamen Cursor-Zustand verlagern.
  - [x] Cursorbewegung mit Halt-Taste, Filter-Reset und Fehlerweitergabe
    aus dem Hauptfenster lösen und isoliert prüfen.
  - [x] Tracking-, Blick- und Cursor-Aktionstexte gemeinsam verwalten; WPF
    ist für diese Texte nicht mehr von den WinForms-Bedienelementen abhängig.
  - [x] Blickpunkt-Anzeigezustand und Frischeprüfung für das Dashboard aus dem
    Hauptfenster lösen und Grenzfälle isoliert prüfen.
  - [x] Zeitgesteuerte Prüfung des Bildschirmlayouts in einen eigenen Dienst
    auslagern; Reaktion auf Layoutwechsel (Trennen, Aufnahme stoppen, Pause)
    bleibt vorerst im Hauptfenster.
  - [x] Seitenauswahl in einen gemeinsamen Navigationszustand verlagern; der
    WinForms-Tab folgt ihm und die Konfigurationssperre bleibt erhalten.
    WPF liest die aktuelle Seite weiterhin über das Hauptfenster.
  - [x] SDK-Verbindungsanzeige in einen gemeinsamen Zustand
    (getrennt/verbunden/Fehler) verlagern; WPF und Sicherheitsabläufe nutzen
    denselben Zustand. Die eigentliche Beam-Verbindung bleibt vorerst hier.
  - [ ] Verbleibende Tracking-Anzeigen und
    Sicherheitsprüfungen schrittweise aus dem Hauptfenster in gemeinsame Dienste verlagern.
  - [ ] Navigation, Einstellungen, Aufnahme und geordnetes Schließen direkt
    an gemeinsame Dienste anbinden; WPF ohne verstecktes WinForms-Hauptfenster
    und ohne `WindowsFormsHost` starten. Den WinForms-Fallback erhalten.
  - [ ] Verbleibende Kalibrierungsoberflächen, Dialoge und Overlays nach WPF
    migrieren oder notwendige native Windows-Anteile ausdrücklich abgrenzen;
    klickdurchlässige Overlays und Hotkeys dabei funktional erhalten.
  - [ ] Gezielte automatisierte Tests und abschließende Praxistests mit
    Tracker, Spiel, Hotkeys, verschiedenen DPI-Werten und Schließen während
    aktiver Aufnahme durchführen.
  - Reihenfolge: Game Bridge abschließen, Tracking-Dienste aus dem Hauptfenster
    lösen, WPF-Lebenszyklus und Navigation umstellen, dann Dialoge und Overlays
    bearbeiten. Pro Schritt nur betroffene Tests ausführen; den Fallback und
    die Sicherheitsprüfungen durchgehend erhalten.
- [ ] Die gesamte Benutzeroberfläche einschließlich Dialogen und
  Fehlermeldungen auf Englisch, Deutsch, Spanisch und Französisch anbieten;
  Sprachwahl speichern und in allen vier Sprachen prüfen.
- [ ] Einstellungen für Klick- und Rotationstasten zugänglich machen.
- [ ] Game Bridge mit Profilauswahl und Visual-Einstellungen mit Vorschau
  entsprechend dem abgestimmten Konzept integrieren.
- [ ] Übrige Funktionen in den Developer-Bereich verschieben, ohne sie zu
  entfernen; bestehende Bedienung und Einstellungen erhalten.
- [ ] Piktogramme und Farbkonzept nach Lizenzprüfung einbinden und das Layout
  sowie die Bedienbarkeit manuell prüfen.

**Ergebnis:** reduzierte Hauptoberfläche und erreichbarer Developer-Bereich.

### 0.2 Zielerkennung – fachliche Roadmap

#### 0. GazeRecorder – abgenommen

- [x] Beam-Samples mit SDK- und lokalem Zeitstempel sowie Head Pose als JSONL
  aufzeichnen.
- [x] Aufnahme über 2:39 min geprüft: ca. 98 Hz, keine verworfenen Einträge,
  größte Sample-Lücke ca. 23 ms.

#### 1. Fixationsdetektor – abgenommen

- [x] I-DT-Detektor mit Tests auf synthetischen und aufgezeichneten Daten.
- [ ] Schwellen gegen manuelle Fixationslabels validieren.

#### 2. Mod-Bridge – teilweise geprüft

- [x] Rechtecke und mehrere Klick-IDs manuell geprüft; eine separate
  2-Pixel-Messung entfällt.
- [x] Kurze Klicks sowie Drag-/Haltegesten an einem Kampf-Element beobachtet.
- [ ] Weitere Spielziele, Klicktypen und Randfälle der heuristischen
  Gestenklassifikation prüfen; fehlende Abdeckung kenntlich machen.

**Abnahme:** ausreichende Abdeckung für die vorgesehenen Aufnahmen und
korrekte Zuordnung der dafür verwendeten Ereignisse.

#### 3. Passive Aufnahmen und Replay

- [ ] 3–5 passive Runs als Spielsitzungen mit ausreichend manuellen Klicks
  und unterschiedlichen Situationen aufzeichnen; mindestens eine längere
  Sitzung zur Beobachtung von Drift vorsehen. Ein vollständiger Spieldurchlauf
  ist dafür nicht erforderlich.
- [ ] Gaze, Spielereignisse und für die Auswertung benötigten Kontext
  gemeinsam aufzeichnen und Qualität sowie Ausschlüsse prüfen.
- [ ] Im Replay Rohblick und statische Kalibrierung als Baselines auf denselben
  auswertbaren Klicks vergleichen.
- [ ] Metriken und Ausschlüsse pro Run als CSV ausgeben und prüfen.

**Zwischenstand:** Drei Runs wurden explorativ ausgewertet; die Ergebnisse
stehen in Abschnitt 8. Die vollständige Abnahme bleibt offen.

#### 4. Driftkorrektur

- [ ] Steady Start als Referenz verwenden; danach Drift Compass, Drift Pilot,
  Gaze Map und Head Compass in dieser Reihenfolge vergleichen.
- [ ] Silent Align bei Bedarf als optionalen Ansatz untersuchen.
- [ ] Alle Vergleiche prequential und auf denselben auswertbaren Klicks
  durchführen; Fehler über die Zeit, Top-1/Top-3 und Ausschlüsse pro Run
  berichten.
- [ ] Eine Variante nur als Verbesserung bewerten, wenn die Daten sie
  gegenüber der Referenz stützen.

**Zwischenstand:** Mehrere Varianten wurden explorativ im Replay verglichen;
die bisherigen Resultate sind noch kein belastbarer Wirksamkeitsnachweis.

#### 5. Zielmodell

- [ ] Handgebautes TargetModel v0 mit Kandidaten-Ranking untersuchen.
- [ ] Anschließend lernenden Ranker v1 entwickeln und vergleichen.
- [ ] Lernkurve über die Runs auswerten.

**Abnahme:** Die Lernkurve steigt über die Runs.

#### 6. Closed Loop

- [ ] Zunächst den Favoriten im Overlay anzeigen, ohne die Maus zu steuern.
- [ ] Erst danach optional sanftes Cursor-Snapping mit Hysterese über die
  bestehende Pipeline (`CursorController`) erproben.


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

Der Laufzeitpfad und das Replay-Tool nutzen teilweise **denselben Code** (`src/Targeting/`), nur die Eingabe unterscheidet sich (live vs. Logdatei).

### Repo-Struktur

```
src/                  App-Code, nach Aufgaben gruppiert
  Targeting/          Zielauswahl und Replay-Logik (Namespace EyeTrackerMouse.Targeting)
  Recording/          Gaze- und Spielereignisse aufzeichnen
docs/                 Roadmap, Diagramme und weitere Dokumentation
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

## 9. Risiken und offene Punkte

- **Mod-API ändert sich:** Early Access, Teile der Community-Mods verlangen den Beta-Branch. Details (Node-Klassen, Hooks für Klick-Events) gegen den dekompilierten Code prüfen (GDRETools auf `sts2.pck`).
- **Erfolge:** Laut einer Community-Wiki-Seite werden mit Mods keine Erfolge freigeschaltet. Nicht selbst geprüft.
- **Nur Singleplayer** mit Mod nutzen.
- **Samplerate und Head Pose:** Eine Aufnahme erreichte ca. 98 Hz (siehe Roadmap 0.2, Schritt 0); die Stabilität der Head Pose ist weiter offen.
- **Label-Rauschen:** Klicks ohne vorherigen Blick (Gewohnheit, Hotkeys) verfälschen das Lernen. Qualitäts-Gate und Ranker-Features sollen das abfangen.
- **Mehrere Monitore / Layoutwechsel:** zunächst nicht unterstützt (wie im Bestand).
- **Online-Anti-Cheat:** Für Spiele mit Anti-Cheat ist Bildschirmanalyse mit Eingabe-Injektion riskant. Für den aktuellen Plan (Singleplayer, manueller Klick) nicht relevant.

## 10. Hinweise für Copilot und Mitentwickler

- Stil des Bestands übernehmen: `namespace EyeTrackerMouse;` (file-scoped), `internal sealed class`, `record`/`record struct` für Daten, `Nullable` aktiv, `ImplicitUsings` aktiv.
- Neue Logik **ohne WinForms-Abhängigkeit** in `src/Targeting/` halten, damit Replay-Tool und Tests sie ohne UI nutzen können.
- Nichts Blockierendes auf dem UI-Thread. Gaze-Erfassung und Logging laufen auf eigenen Threads, Übergabe per `Channel<T>`.
- Dateischreiben atomar wie in `CalibrationStore.SaveText` (temporäre Datei, dann `File.Move`).
- Tests im Stil von `tests/Program.cs` (eigene `Check`/`Expect`-Helfer, keine Test-Frameworks).
- Mathe (RLS, Kalman, Bayes) als reine Funktionen/Klassen mit Unit-Tests auf kleinen, festen Beispieldaten.
- Ein Commit pro Roadmap-Schritt; Abnahmekriterien aus Abschnitt 0 in die Commit-Beschreibung übernehmen.
- Keine neuen Abhängigkeiten ohne Absprache. Für das Replay-Tool sind System.Text.Json und eine CSV-Ausgabe ausreichend.

## 11. Quellen

- Slay the Spire II Modding (ModSmith): https://cpimhoff.github.io/Sts2-ModSmith/docs/setup/manual.html
- Dekompilieren des Spiels: https://cpimhoff.github.io/Sts2-ModSmith/docs/setup/decompile.html
- BaseLib: https://github.com/Alchyr/BaseLib-StS2
- Modding-Tutorial: https://github.com/fresh-milkshake/Modding-Tutorial
- BayesGaze (Bayessche Zielwahl): https://dumas.ccsd.cnrs.fr/INRIA/hal-03288767
- Beam Eye Tracker SDK: https://docs.beam.eyeware.tech/api_overview.html
