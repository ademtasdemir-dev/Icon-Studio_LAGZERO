# Icon Studio_LAGZERO

Gibt deinen Windows-Ordnern Icons, an denen du siehst, was drin ist. Läuft komplett auf deinem PC: ohne Konto, ohne Abo, ohne Upload.

![Hauptfenster mit Beispielordnern](docs/hauptfenster.png)

## Herunterladen

[**Icon-Studio_LAGZERO-Setup-1.0.0.exe**](https://github.com/ademtasdemir-dev/Icon-Studio_LAGZERO/releases/latest) laden, starten, fertig. Du brauchst Windows 10 oder 11 (64 Bit), sonst nichts. Administratorrechte sind nicht nötig.

Die Datei ist nicht signiert, weil ein Zertifikat Geld kostet. Windows zeigt deshalb beim ersten Start „Der Computer wurde durch Windows geschützt“. Klick auf **Weitere Informationen** und dann auf **Trotzdem ausführen**.

## So geht's

1. Zieh Ordner ins Fenster oder klick auf **Ordner hinzufügen**. Mit **Mit allen Unterordnern** kommen auch die Ordner darin dazu.
2. Schau dir die Vorschläge an. Stil, Motiv, Beschriftung und Farbe kannst du je Ordner ändern.
3. Klick auf **Anwenden**. Erst dann ändert sich etwas an deinen Ordnern.

## Was das Icon zeigt

| Im Ordner liegt | Auf dem Icon steht |
|---|---|
| nur Bilder | ein Foto aus dem Ordner mit der Beschriftung „Bilder“ |
| nur PDF, Word, Excel, PowerPoint oder Text | ein Blatt mit dem Namen der Dateisorte |
| Verschiedenes | bis zu drei kleine Icons, eins pro Sorte |
| Unterordner | kleine Icons für das, was in den Unterordnern steckt |
| ein Ordner heißt wie ein installiertes Programm | das Logo dieses Programms |
| Heft, Buch oder Band | ein Ringbuch, auf Wunsch mit Bandnummer |

Unten rechts sitzt immer dasselbe gelbe Ordner-Symbol. So erkennst du auf den ersten Blick, dass es ein Ordner ist.

Hat ein Ordner schon ein eigenes Icon, bleibt es, wie es ist, und bekommt nur das Ordner-Symbol dazu.

![Alle Stile im Vergleich](docs/stile.png)

## Explorer-Vorschau

Schalte **Explorer-Vorschau** ein und klick im Windows-Explorer einen Ordner an. Rechts am Fenster erscheint sofort, was drin ist, als Liste oder als Kacheln mit Miniaturbildern. Ein Doppelklick auf einen Unterordner geht weiter hinein, ein Doppelklick auf eine Datei öffnet sie.

![Vorschau neben dem Explorer](docs/explorer-vorschau.png)

Die Vorschau ist ein eigenes Fenster, das am Explorer andockt. Sie greift nicht in den Explorer ein. Schließt du Icon Studio, läuft sie über das Symbol im Infobereich der Taskleiste weiter. Dort kannst du sie auch ausschalten oder das Programm beenden.

## Zurück zum alten Icon

Vor der ersten Änderung sichert Icon Studio das bisherige Icon samt `desktop.ini`. **Zurücksetzen** stellt beides wieder her, auch wenn du den Ordner umbenannt oder verschoben hast.

## Grenzen

- Das Icon ist eine Momentaufnahme. Ändert sich der Inhalt, wendest du es neu an.
- Beschriftungen sind ab mittelgroßen Symbolen lesbar. In Listen lässt das Programm sie weg.
- Laufwerke, Windows-, Programm- und Benutzerstammordner sind gesperrt.
- Dateien, die nur in der Cloud liegen, werden nicht heruntergeladen. Sie zeigen ihr Symbol statt eines Fotos.
- Auf schreibgeschützten Ordnern oder ohne Schreibrechte geht es nicht. Das Programm sagt dir, bei welchem Ordner.

## Selbst bauen

Voraussetzung sind das .NET 10 SDK und Inno Setup 6.

```powershell
.\build.ps1
```

Das Ergebnis liegt in `dist`. Die Prüfungen laufen mit einem leeren Testordner:

```powershell
dotnet run --project tests\IconStudio.Tests -- C:\Testordner
```

| Ordner | Inhalt |
|---|---|
| `src/IconStudio.Core` | Vorschläge, Zeichnen der Icons, Anwenden und Zurücksetzen |
| `src/IconStudio` | Oberfläche und Infobereich |
| `src/IconStudio/ExplorerPreview` | Explorer-Vorschau als eigenes Modul |
| `tests` | Prüfungen |
| `installer` | Installation |

## English summary

Icon Studio gives Windows folders icons that show what is inside. It runs fully offline, backs up the previous icon and can restore it at any time. The interface is in German.

## Lizenz

[MIT](LICENSE)
