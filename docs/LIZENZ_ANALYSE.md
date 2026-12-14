# Lizenz-Check

Stand: 13.12.2026 · Vorläufiger technischer Check, keine Rechtsberatung.

| Bestandteil | Befund und Konsequenz |
|---|---|
| Eigenes Projekt | Für den eigenen Code wurde die [MIT-Lizenz](../LICENSE) gewählt. Rechte der Mitwirkenden und Rechte an sonstigen Inhalten bleiben zu klären. |
| Beam SDK 2.3.0 | [Eigene SDK-Lizenz](https://docs.beam.eyeware.tech/2.3.0/info/license), keine pauschale Open-Source-Freigabe. SDK-Code wird eingebunden, die Client-DLL ins Build-Verzeichnis kopiert. Hochladen/Weitergabe von SDK-Bestandteilen oder Ableitungen ist nach § 3.2 ohne vorherige schriftliche Zustimmung eingeschränkt: Release-Paket und Quelltextveröffentlichung mit Eyeware klären. Die Lizenz verlangt außerdem u. a. Information, ausdrückliche Einwilligung und sichtbare Anzeige bei Verarbeitung von Trackingdaten (§ 4.2). |
| SDK-Drittkomponenten | Laut lokalem SDK-Hinweis u. a. MIT, ISC, BSD, Boost und MPL 2.0. Bei einer **zulässigen** Weitergabe die tatsächlich enthaltenen Komponenten, Lizenztexte und jeweiligen Pflichten prüfen; die Liste allein erlaubt keine SDK-Weitergabe. |
| .NET / WinForms | [WinForms: MIT](https://github.com/dotnet/winforms/blob/main/LICENSE.TXT). Für ein Release die tatsächlich mitgelieferten Runtime- und SDK-Komponenten samt Hinweisen und gegebenenfalls Preview-Bedingungen prüfen. |
| WPF-Icons | `MahApps.Metro.IconPacks.Lucide` und Core: MIT; enthaltene Lucide-Icons: ISC, teils zusätzlich Feather-MIT. Hinweise in [`THIRD_PARTY_NOTICES.txt`](../THIRD_PARTY_NOTICES.txt); vollständiges Release-Paket weiterhin prüfen. |
| Spiel-Mod | `sts2.dll`, `GodotSharp.dll` und `0Harmony.dll` werden aus der lokalen Spielinstallation referenziert, nicht ins Mod-Build kopiert. Godot und [Harmony](https://github.com/pardeike/Harmony/blob/master/LICENSE) sind upstream MIT-lizenziert; Hinweise bei eigener Weitergabe der jeweiligen Komponenten beachten. Rechte am Spiel selbst und an der konkreten Mod-Veröffentlichung gesondert klären; Spiel-DLLs nicht einfach mitliefern. |
| Workshop-Banner | Ein Bild ist versioniert; laut Projektverlauf wurde es vom Nutzer bereitgestellt und KI-generiert. Nutzungs- und Veröffentlichungsrechte sowie mögliche Rechte Dritter sind nicht verifiziert. |

Dies ist keine vollständige Prüfung aller transitiven Komponenten oder eines
konkreten Release-Pakets. Für Steam Workshop gelten zusätzlich die
[Mod-Regeln von Mega Crit](https://megacrit.com/sts2-mod-rules/); ihre
Einhaltung wurde hier nicht vollständig geprüft.

## Offene Schritte

- Rechte der Mitwirkenden und an sonstigen Inhalten klären.
- Mit Eyeware klären, was im Quelltext und in Release-Paketen veröffentlicht
  werden darf; Datenschutzanforderungen für die vorgesehene Nutzung prüfen.
- Das konkrete Release-Paket und seine Drittanbieter-Hinweise prüfen.
- Spiel-Mod- und Bannerrechte vor einer Veröffentlichung klären.
- Lizenzen neuer UI-Bibliotheken und Piktogramme vor ihrer Auswahl prüfen.
