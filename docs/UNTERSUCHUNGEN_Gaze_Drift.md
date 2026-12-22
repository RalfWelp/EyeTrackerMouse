# Untersuchungen: Blickziel und Driftkorrektur

Stand: 9. Dezember 2026. Dieser Bericht hält die bisherigen passiven
Untersuchungen für Slay the Spire II fest. Die Ergebnisse sind explorativ:
Weder eine Verbesserung der tatsächlichen Bedienung noch ein Vorteil für
andere Personen oder Spiele ist damit nachgewiesen.

## Kurzfassung

- Drei neue Spielaufnahmen enthalten zusammen 170 empfangene Klickereignisse.
  Sie wurden mit denselben Daten durch alle Modelle ausgewertet.
- Bei 150 ms Vorlauf waren 159 Klicks für den gepaarten Vergleich geeignet.
  Rohblick traf bei 116, Rohblick mit Drift Compass bei 122 und Rohblick mit
  Drift Pilot bei 121 Klicks das richtige Element als Top-1.
- Drift Compass verbesserte zehn Vorhersagen gegenüber Rohblick, verschlechterte
  aber vier. Die drei Runs lieferten einzeln +1, +6 und −1 Top-1-Treffer.
  Der Hinweis auf einen Vorteil ist interessant, aber noch nicht belastbar.
- Die statische Kalibrierung allein erreichte 95/159 Top-1-Treffer. Die
  untersuchten Driftmodelle auf kalibriertem Blick übertrafen den Rohblick
  insgesamt nicht.
- Alle Varianten bleiben passiv. Die Auswahl im Recorder kennzeichnet nur den
  Run; sie verändert weder die Maus noch die aufgezeichneten Daten.

## Untersuchungsaufbau

Der Recorder speichert Blick, Kopfpose, Spiel-Snapshots und empfangene
Klickereignisse gemeinsam als JSONL. Die Spiel-Mod sendet sichtbare unterstützte
Elemente mit Bildschirmrechtecken und deren IDs; die Auswertung ordnet
Vorhersagen dem vom Spiel gemeldeten Klickziel zu.

Vorhandene Rechtecke und mehrere Klick-IDs wurden mit dem durchklickbaren
Overlay manuell geprüft. Eine separate 2-Pixel-Messung wurde bewusst nicht
durchgeführt. Das verschiebbare Kartenpapier ist eine Drag-Fläche und kein
Klick-Trainingsziel.

Die Mod klassifiziert kurze Klicks sowie Bewegungs- und lange Haltegesten
heuristisch. Ein Klick und ein Drag wurden an einem Kampf-Element im Spiel
beobachtet; weitere Elemente und Randfälle sind nicht vollständig validiert.
Klassifizierte Drags und unbekannte Gesten werden weder als Klick-Label noch
für die Klick-Trefferquote verwendet.

### Fixationen und Vorhersage

Der I-DT-Detektor verwendet als vorläufige Schwellen mindestens 100 ms Dauer,
höchstens 40 px Dispersion und höchstens 100 ms Abstand zwischen Samples.
Niedrige Confidence oder Trackingverlust beendet ein Fixationsfenster. In einer
früheren Aufnahme wurden bei 15.598 Samples 419 mögliche Fixationen gefunden;
die Schwellen wurden noch nicht anhand manuell markierter Fixationen validiert.

Das Replay wertet 300, 150 und 0 ms vor der **lokalen Empfangszeit** eines
Klicks aus. Es verwendet den zu diesem Zeitpunkt aktuell etablierten oder
zuletzt abgeschlossenen Fixationsmittelpunkt, sofern dessen letztes Sample
höchstens 600 ms alt ist. Kandidaten sind aktivierte Elemente des letzten
Snapshots desselben Screens, der höchstens 500 ms alt ist. Sortiert wird nach
Abstand zum Rechteck; bei gleichem Abstand entscheidet die ID.

- **Top-1:** Das angeklickte Element steht an erster Stelle.
- **Top-3:** Das angeklickte Element steht unter den ersten drei.

Rohblick und kalibrierter Blick werden unabhängig voneinander auf Fixationen
untersucht. Für den gepaarten Vergleich muss für beide eine Fixation verfügbar
sein: Alle Varianten werden so auf **denselben Klicks**, aber nicht zwingend
auf denselben Fixationsintervallen bewertet. Die Nenner können sich zwischen
den Vorlaufzeiten unterscheiden.

### Lernen ohne Zukunftsdaten

Jedes Modell beginnt pro Run und Vorlaufzeit neu. Klickbasierte Updates nutzen
nur bereits empfangene frühere Klicks, eine zu diesem Zeitpunkt verfügbare
Fixation und einen passenden frischen Snapshot. Der vorherzusagende Klick wird
nicht für seine eigene Vorhersage verwendet. Für ein Update muss die
Klickposition innerhalb des zugeordneten Rechtecks liegen. Sie ist nur ein
Näherungswert für die Blickabsicht, nicht automatisch die sichtbare Zielmitte.
Trainingsupdates können deshalb von der Zahl der ausgewerteten Klicks abweichen.

Silent Align verwendet statt Klick-Labels schwache Pseudo-Labels aus
abgeschlossenen Fixationen nahe einem kleinen, eindeutig liegenden Element.
Diese Annahme kann falsch sein; solche Fixationen sind nicht durch Klick- oder
Drag-Labels abgesichert.

## Frühere Baseline: vier Runs

Vier ältere gemeinsame Aufnahmen enthalten 343 Klickereignisse. Bei 150 ms
Vorlauf ergab die damalige Baseline:

| Variante | Top-1 | Quote |
|---|---:|---:|
| Rohblick | 188/320 | 58,8 % |
| Statisch kalibriert | 178/305 | 58,4 % |

Die Nenner sind verschieden; das ist **kein gepaarter Vergleich**. Die älteren
Aufnahmen enthalten außerdem kein zuverlässiges Drag-Merkmal. Sie können daher
im aktuellen Drift-Replay nicht für klickbasiertes Training oder die
Klick-Trefferquote verwendet werden. Die frühere Auswertung zeigte keinen
eindeutigen Vorteil der statischen Kalibrierung.

## Neue Aufnahmen: drei Runs

| Run | Startdatei | Dauer | Samples | Klickereignisse | Recorder-Drops |
|---|---|---:|---:|---:|---:|
| 1 | `2026_12_09_20_44_39.jsonl` | 3:46 min | 21.444 | 26 | 0 |
| 2 | `2026_12_09_20_48_28.jsonl` | 17:50 min | 103.058 | 97 | 0 |
| 3 | `2026_12_09_21_06_19.jsonl` | 10:32 min | 60.450 | 47 | 0 |

Die durchschnittliche Sample-Rate lag je Run bei etwa 95–96 Hz. Keine
Recorder-Drops bedeutet nicht, dass die UDP-Übertragung garantiert verlustfrei
war. Alle drei Runs waren im Recorder mit Steady Start gekennzeichnet; die
Auswahl beeinflusst den nachträglichen Vergleich nicht.

Bei 150 ms wurden von 170 Klickereignissen ein Drag und zehn Fälle ohne eine
der beiden benötigten Fixationen ausgeschlossen. Es blieben 159 gemeinsame
Klicks: 24, 91 und 44 pro Run. Unbekannte Gesten gab es in diesen drei
Aufnahmen nicht.

## Ergebnisse des gepaarten Replay-Vergleichs

Alle Zahlen in der Tabelle sind **Top-1-Treffer** auf den gemeinsamen Klicks.
`Raw` bedeutet: Das Modell startet direkt bei der Rohblick-Fixation. Varianten
ohne `Raw` starten bei der statisch kalibrierten Fixation. Die Modellzustände
und Trainingsbeobachtungen sind getrennt.

| Variante | 300 ms (von 155) | 150 ms (von 159) | 0 ms (von 162) | Top-3 bei 150 ms |
|---|---:|---:|---:|---:|
| Rohblick | 101 | 116 | 122 | 145 |
| Steady Start, kalibriert | 83 | 95 | 98 | 138 |
| Drift Compass, kalibriert | 89 | 100 | 103 | 140 |
| Raw Drift Compass | 105 | 122 | 127 | 143 |
| Drift Pilot, kalibriert | 92 | 100 | 103 | 141 |
| Raw Drift Pilot | 107 | 121 | 128 | 145 |
| Gaze Map, kalibriert | 96 | 112 | 115 | 140 |
| Raw Gaze Map | 103 | 112 | 117 | 145 |
| Head Compass, kalibriert | 97 | 112 | 115 | 140 |
| Raw Head Compass | 103 | 113 | 118 | 145 |
| Silent Align, kalibriert | 82 | 95 | 98 | 138 |
| Raw Silent Align | 101 | 116 | 122 | 145 |

Bei 150 ms entspricht dies für Rohblick 73,0 %, für Raw Drift Compass 76,7 %
und für Raw Drift Pilot 76,1 % Top-1. Top-3 von Raw Drift Compass lag mit
143/159 etwas unter Rohblick mit 145/159.

### Rohblick gegen Raw Drift Compass, 150 ms

| Run | Rohblick | Raw Drift Compass | Differenz |
|---|---:|---:|---:|
| 1 | 18/24 | 19/24 | +1 |
| 2 | 63/91 | 69/91 | +6 |
| 3 | 35/44 | 34/44 | −1 |
| Gesamt | 116/159 | 122/159 | +6 |

Paarweise betrachtet trafen beide bei 112 Klicks; bei zehn traf nur Compass,
bei vier nur Rohblick und bei 33 keines der beiden. Der längere zweite Run
prägt das Gesamtergebnis besonders stark.

### Weitere Beobachtungen

- Gaze Map auf kalibriertem Blick traf bei 150 ms zwölfmal allein, Rohblick
  sechzehnmal allein. Die ursprünglich höhere Quote gegenüber Steady Start
  belegt daher keinen Vorteil gegenüber Rohblick.
- Head Compass und Gaze Map erzielten bei 150 ms auf kalibriertem Blick
  dieselbe Top-1-Zahl. Ein zusätzlicher Nutzen der Kopfpose ist anhand dieser
  Ergebnisse nicht erkennbar. Kopfpose-Skalierung und Modellparameter sind
  experimentell.
- Raw Silent Align hatte bei 150 ms dieselben Top-1- und Top-3-Trefferzahlen
  wie Rohblick; alle gepaarten Top-1-Trefferentscheidungen stimmten überein.
  Das bedeutet nicht, dass die zugrunde liegenden Blickpositionen identisch
  waren.

## Aussagegrenzen und nächste Schritte

Die drei Runs stammen aus einem einzelnen bisherigen Untersuchungsablauf und
sind unterschiedlich lang. Klicks innerhalb eines Runs sind nicht unabhängig;
mehrere Varianten wurden auf denselben Daten ausprobiert. Die Ergebnisse
beweisen weder statistische Signifikanz noch einen kausalen Vorteil oder
Langzeitstabilität.

Zusätzliche Einschränkungen:

- Spielereignisse verwenden lokale UDP-Empfangszeiten, nicht exakt die
  Ereigniszeit im Spiel. UDP-Verluste sind nicht zuverlässig erkennbar.
- Nicht jedes Spielziel oder jede Geste wird von der Mod erfasst. Ein Klick ist
  nur ein Näherungslabel für die tatsächliche Blickabsicht.
- Fixationsschwellen, Gestenerkennung, Modellannahmen und Kopfpose-Features
  sind noch nicht umfassend validiert. Auch Pseudo-Labels können falsch sein.
- Es gibt bisher keinen validierten Fehlerverlauf über Zeit, keine Lernkurven
  und keine unabhängige Messung des tatsächlichen Bedienkomforts.

Empfohlene Fortsetzung:

1. Weitere unabhängige passive Runs sammeln und Raw Drift Compass sowie Raw
   Drift Pilot gegen Rohblick auf denselben Klicks vorab festgelegt vergleichen.
2. Ergebnisse pro Run und über die Zeit, einschließlich Top-1, Top-3,
   Ausschlüssen und gepaarten Verbesserungen/Verschlechterungen, untersuchen.
3. Fixationen, unterstützte Spielziele und Drag-Erkennung weiter validieren.
4. Erst bei belastbaren Ergebnissen ein rein visuelles Live-Overlay erwägen;
   Cursorsteuerung oder Snapping bleiben ein späterer separater Schritt.

## Dateien und Reproduzierbarkeit

- Roadmap: [ROADMAP.md](./ROADMAP.md), Ist-Stand: [HEIMDALL_STATUS.md](./HEIMDALL_STATUS.md)
- Replay: [tools/Replay](../tools/Replay), Modelle und Auswertung:
  [Targeting](../src/Targeting)
- Lokale Ergebnisse im Ordner `Documents\EyeTrackerMouse\GazeRecordings`:
  - `replay_2026_12_09.csv`: frühere Baseline der vier Runs.
  - `paired_replay_2026_12_09.csv`: gepaarter Vergleich vor Raw-Drift.
  - `raw_drift_replay_2026_12_09.csv`: vollständiger Vergleich dieses Berichts.

Beispiel für einen erneuten Vergleich der drei neuen Aufnahmen; die
Ausgabedatei darf noch nicht existieren:

```powershell
$d = "$env:USERPROFILE\Documents\EyeTrackerMouse\GazeRecordings"
dotnet run --project .\tools\Replay\Replay.csproj -- --drift --output "$d\raw_drift_replay_neu.csv" "$d\2026_12_09_20_44_39.jsonl" "$d\2026_12_09_20_48_28.jsonl" "$d\2026_12_09_21_06_19.jsonl"
```

Die JSONL-Aufnahmen enthalten sensible Blick- und Kopfpose-Daten und bleiben
lokal; sie gehören nicht ins Repository. Der Bericht enthält nur aggregierte
Ergebnisse.
