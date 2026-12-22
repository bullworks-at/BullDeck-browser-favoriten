# Browser Favorites for BullDeck

*[Deutsche Version](README.md)*

A plugin in the **Stream Deck plugin format** for [BullDeck](https://github.com/bullworks-at/bulldeck). One key opens an on-screen **favorites menu like in Edge** – with the favorites of **Edge, Chrome or Firefox**. Folders open as submenus, every favorite shows its site icon; a click opens the page in the **Windows default browser**.

**Windows only** (10/11).

## Usage

1. Put **Browser-Favoriten → Favoriten** on any deck (hardware, virtual or tablet – the menu always appears on the PC screen).
2. Choose the **browser** in the settings, optionally the menu **background** and **text colour** ("Wie Windows" = light or dark as set in Windows).
3. Press the key: the menu opens at the mouse position. The favorites bar entries come first, the other root folders follow as submenus. Click a favorite to open it; Esc or a click elsewhere closes the menu. Dark when Windows is set to dark.

The key shows a large star. With a key title, the star gets smaller and the title appears below it in the text colour chosen in BullDeck.

Favorites are read again on every press, read-only, from the user profile (Edge/Chrome `Bookmarks` and `Favicons`, Firefox `places.sqlite` and `favicons.sqlite` via the built-in `winsqlite3.dll`; databases are copied to a temp folder first). Nothing is changed and nothing is sent to the internet. No browser logos are used.

Try it without BullDeck: `BrowserFavoriten.exe menu edge|chrome|firefox`; list: `BrowserFavoriten.exe list edge`. Log: `%LOCALAPPDATA%\bullworks-at\BrowserFavoriten\browser-favoriten.log`.

Requirements: Windows 10/11, .NET 10 runtime or newer (included by the BullDeck setup). Build: `pack.ps1`; tests: `test.bat`.

## Privacy

The plugin **collects no data**, contains no statistics or telemetry and **transmits nothing** – neither to me (the developer, bullworks-at) nor to any other web service.

## License

PolyForm Strict 1.0.0 – see [LICENSE](LICENSE), © 2026 bullworks-at. Non-commercial use allowed; no modification or redistribution.
