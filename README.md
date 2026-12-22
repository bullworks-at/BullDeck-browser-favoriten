# Browser-Favoriten für BullDeck

*[English version](README.en.md)*

Ein Plugin im **Stream-Deck-Plugin-Format** für [BullDeck](https://github.com/bullworks-at/bulldeck). Eine Taste öffnet am Bildschirm ein **Favoriten-Menü wie in Edge** – mit den Favoriten von **Edge, Chrome oder Firefox**. Ordner klappen als Untermenü auf, jeder Favorit zeigt sein Webseiten-Icon; ein Klick öffnet die Seite im **Standardbrowser von Windows**.

**Läuft nur unter Windows** (10/11).

| Aktion | Was sie tut |
|---|---|
| **Favoriten** | Drücken öffnet das Favoriten-Menü an der Mausposition. |

## Bedienung

1. Taste **Browser-Favoriten → Favoriten** auf ein Deck legen (Hardware-Deck, virtuelles Deck oder Tablet – das Menü erscheint immer am PC-Bildschirm).
2. In den Einstellungen den **Browser** wählen (Edge, Chrome oder Firefox), optional **Hintergrund-** und **Schriftfarbe** des Menüs („Wie Windows“ = hell oder dunkel nach der Windows-Einstellung).
3. Taste drücken: An der Mausposition öffnet sich das Menü.
   - Oben stehen die Einträge der **Favoritenleiste** bzw. Lesezeichen-Symbolleiste, darunter die anderen Wurzelordner (z. B. *Weitere Favoriten*) als Untermenü.
   - **Ordner** klappen mit der Maus oder den Pfeiltasten auf.
   - **Klick auf einen Favoriten** öffnet die Seite im Standardbrowser. **Esc** oder ein Klick daneben schließt das Menü.
   - Lange Titel werden wie im Browser gekürzt; sehr lange Menüs lassen sich scrollen.
4. Ist Windows auf dunkel eingestellt, ist auch das Menü dunkel.

**Tastenbild:** ein großer Stern. Ist in der Haupt Konfiguration ein Anzeigetext eingetragen, wird der Stern kleiner und der Text steht darunter, in der dort gewählten Schriftfarbe. Mit „Entfernen“ beim Icon zeigt die Taste nur Hintergrund und Anzeigetext.

Die Favoriten werden bei jedem Drücken neu eingelesen – Änderungen im Browser sind also sofort da.

## Woher die Favoriten kommen

Nur lesend, direkt aus dem Benutzerprofil; nichts wird verändert, nichts ins Internet geschickt:

| Browser | Favoriten | Icons |
|---|---|---|
| Edge | `%LOCALAPPDATA%\Microsoft\Edge\User Data\Default\Bookmarks` | `…\Default\Favicons` |
| Chrome | `%LOCALAPPDATA%\Google\Chrome\User Data\Default\Bookmarks` | `…\Default\Favicons` |
| Firefox | `places.sqlite` im Standardprofil (laut `profiles.ini`) | `favicons.sqlite` |

- Gibt es kein Profil „Default“, wird das erste „Profile …“ genommen.
- Die Datenbanken (Firefox, Icons) werden vor dem Lesen in einen Temp-Ordner kopiert, weil der laufende Browser sie sperrt. Gelesen wird mit der in Windows enthaltenen `winsqlite3.dll`.
- Seiten ohne gespeichertes Icon (oder mit SVG-Icon) bekommen eine Weltkugel, Ordner ein Ordner-Symbol. Es werden keine Browser-Logos verwendet.

## Ausprobieren und Fehlersuche

- `BrowserFavoriten.exe menu edge` (bzw. `chrome`, `firefox`) öffnet das Menü ohne BullDeck und gibt die gewählte Adresse aus.
- `BrowserFavoriten.exe list edge` gibt alle Favoriten in der Konsole aus, mit „(Icon)“, wenn ein Icon gefunden wurde.
- Protokoll: `%LOCALAPPDATA%\bullworks-at\BrowserFavoriten\browser-favoriten.log`
- Rotes Ausrufezeichen auf der Taste: keine Favoriten des gewählten Browsers gefunden.

## Installieren

- **Mit dem BullDeck-Setup:** [BullDeck-Setup.exe](https://github.com/bullworks-at/bulldeck/releases/latest/download/BullDeck-Setup.exe) ausführen und „Browser-Favoriten“ in der Plugin-Liste anhaken.
- **Von Hand:** `BrowserFavoriten-<version>.streamDeckPlugin` unter [Releases](https://github.com/bullworks-at/BullDeck-browser-favoriten/releases) herunterladen und ins BullDeck-Fenster ziehen.

Voraussetzungen: Windows 10/11, .NET 10 Runtime oder neuer (bringt das BullDeck-Setup mit).

## Bauen und testen

```
dotnet publish BrowserFavoriten.csproj -c Release -o out/com.github.bullworks-at.browserfavoriten.sdPlugin
dotnet test tests/BrowserFavoriten.Tests/BrowserFavoriten.Tests.csproj
```

- `pack.ps1` baut und verpackt das Plugin als `.streamDeckPlugin`, `test.bat` führt die Tests aus.
- Liegt dieses Repository neben BullDeck (`..\BullDeck-browser-favoriten`), baut `build.bat` von BullDeck das Plugin gleich mit.

Die Tests prüfen das Einlesen der Favoriten von Edge/Chrome und Firefox, das Kürzen der Menütexte und die Erkennung von SVG-Icons. Das Menü selbst ist nicht automatisch getestet (dafür `BrowserFavoriten.exe menu`).

## Datenschutz

Das Plugin **sammelt keine Daten**, enthält keine Statistik oder Telemetrie und **überträgt nichts** – weder an mich (den Entwickler, bullworks-at) noch an irgendeinen anderen Web-Dienst.

## Lizenz

PolyForm Strict 1.0.0 – siehe [LICENSE](LICENSE), © 2026 bullworks-at. Nutzung für nicht-kommerzielle Zwecke erlaubt; Verändern und Weitergeben nicht.
