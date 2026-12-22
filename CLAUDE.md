# Browser-Favoriten (BullDeck-Plugin)

Favoriten von Edge/Chrome/Firefox als aufklappbares Windows-Menü (wie das Favoriten-Menü von Edge). Kennung `com.github.bullworks-at.browserfavoriten`, Aktion `…browserfavoriten.favorites`. Allgemeine Regeln: siehe `..\..\CLAUDE.md`.

## Strenge Regeln

- Browser-Dateien **nur lesend** (Datenbanken vorher in einen Temp-Ordner kopieren), nichts ins Internet schicken.
- **Keine Browser-Logos** auf Tasten oder im Repo; eigene Symbole (Stern, Ordner, Weltkugel).
- Favoriten öffnen sich immer im **Standardbrowser** (ShellExecute), nur http/https/ftp/file.

## Funktion

- Taste drücken → Favoriten neu einlesen (`Bookmarks.Load`) → `FavoritesMenu.Show`: Popup-Menü (TrackPopupMenuEx) an der Mausposition auf eigenem STA-Thread, Untermenüs für Ordner, Einträge selbst gezeichnet (Owner-Draw) mit den Maßen des Edge-Menüs: Zeile 32 px, Segoe UI 14 px, Icon 16 px, 12 px Abstand, runde Markierung (skaliert mit der DPI des Bildschirms); Icons als 32-Bit-PARGB-DIB (GDI+), dunkel über uxtheme #135/#136 und die Windows-Einstellung „AppsUseLightTheme“. Oben der Inhalt der Favoritenleiste, danach die übrigen Wurzelordner.
- Funktioniert auf allen Deck-Arten; das Menü erscheint immer am PC-Bildschirm. Nur ein Menü gleichzeitig.
- Tastenbild (`KeyImages.Svg`): ohne Anzeigetext Stern 98 px, mit Anzeigetext (titleParametersDidChange) Stern klein + Text in `titleColor` darunter.
- Einstellungen: `browser` (edge|chrome|firefox), `background` und `color` (#RRGGBB, fehlt = wie Windows hell/dunkel); Markierung = Hintergrund 12 % Richtung Schriftfarbe.

## Aufbau

- `src/FavoritenPlugin.cs` – Protokoll; `src/FavoritesMenu.cs` – Menü.
- `src/Bookmarks.cs` – Edge/Chrome `Bookmarks` (JSON), Firefox `places.sqlite`; `src/Favicons.cs` – Icons; `src/Sqlite.cs` – winsqlite3.dll per P/Invoke (kein NuGet-Paket).
- Tests: `tests/BrowserFavoriten.Tests` (`test.bat`). Ausprobieren: `BrowserFavoriten.exe menu edge` bzw. `list edge`. Protokoll: `%LOCALAPPDATA%\bullworks-at\BrowserFavoriten\browser-favoriten.log`.
- Hochladen und Release: `push.bat` eine Ebene höher in `BullDeck-Projekte`. `.github\workflows\release.yml` wie bei Dictation.
