using System.Diagnostics;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json.Nodes;

namespace BrowserFavoriten;

/// <summary>
/// Plugin im Stream-Deck-Format für BullDeck: Eine Taste öffnet am Bildschirm (an der Mausposition) ein
/// aufklappbares Favoriten-Menü wie in Edge – mit den Favoriten von Edge, Chrome oder Firefox. Ein Klick auf einen
/// Favoriten öffnet die Seite im Standardbrowser.
///
/// Start: BrowserFavoriten.exe -port P -pluginUUID U -registerEvent registerPlugin -info {...}
///        BrowserFavoriten.exe menu [edge|chrome|firefox]   → Menü ohne BullDeck ausprobieren
///        BrowserFavoriten.exe list [edge|chrome|firefox]   → Favoriten in der Konsole ausgeben
/// </summary>
public static class FavoritenPlugin
{
    public const string ActionUuid = "com.github.bullworks-at.browserfavoriten.favorites";

    static readonly Dictionary<string, JsonObject> Settings = new();
    static readonly object Lock = new();
    static ClientWebSocket? _ws;
    static readonly SemaphoreSlim SendLock = new(1, 1);

    public static int Main(string[] args)
    {
        if (!OperatingSystem.IsWindows()) { Console.Error.WriteLine("Nur unter Windows."); return 1; }
        var dataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "bullworks-at", "BrowserFavoriten");
        Log.ToFile(Path.Combine(dataDir, "browser-favoriten.log"));
        if (args.Length > 0 && args[0] == "list") return ListToConsole(args.Length > 1 ? args[1] : "edge");
        if (args.Length > 0 && args[0] == "menu") { var url = ShowMenu(args.Length > 1 ? args[1] : "edge", out _); Console.WriteLine(url ?? "(abgebrochen)"); return 0; }

        string Arg(string n) { int i = Array.IndexOf(args, n); return i >= 0 && i + 1 < args.Length ? args[i + 1] : throw new ArgumentException($"{n} fehlt"); }
        var port = int.Parse(Arg("-port"));
        var uuid = Arg("-pluginUUID");
        var reg = Arg("-registerEvent");

        _ws = new ClientWebSocket();
        _ws.ConnectAsync(new Uri($"ws://127.0.0.1:{port}"), default).GetAwaiter().GetResult();
        Send(new JsonObject { ["event"] = reg, ["uuid"] = uuid });
        Log.Info("Favoriten-Plugin verbunden");

        var buf = new byte[1 << 16];
        while (_ws.State == WebSocketState.Open)
        {
            var ms = new MemoryStream();
            WebSocketReceiveResult r;
            try
            {
                do { r = _ws.ReceiveAsync(buf, default).GetAwaiter().GetResult(); ms.Write(buf, 0, r.Count); }
                while (!r.EndOfMessage && r.MessageType != WebSocketMessageType.Close);
            }
            catch (WebSocketException) { break; }
            if (r.MessageType == WebSocketMessageType.Close) break;
            try { Handle(JsonNode.Parse(Encoding.UTF8.GetString(ms.ToArray()))!.AsObject()); }
            catch (Exception e) { Log.Error("Nachricht: " + e.Message); }
        }
        return 0;
    }

    static void Send(JsonObject m)
    {
        var ws = _ws;
        if (ws?.State != WebSocketState.Open) return;
        SendLock.Wait();
        try { ws.SendAsync(Encoding.UTF8.GetBytes(m.ToJsonString()), WebSocketMessageType.Text, true, default).GetAwaiter().GetResult(); }
        catch (Exception) { }
        finally { SendLock.Release(); }
    }

    static void Handle(JsonObject m)
    {
        var ev = (string?)m["event"]; var ctx = (string?)m["context"]; var action = (string?)m["action"];
        var settings = m["payload"]?["settings"] as JsonObject;
        switch (ev)
        {
            case "willAppear":
                if (action != ActionUuid) return;
                lock (Lock) Settings[ctx!] = (JsonObject?)settings?.DeepClone() ?? new JsonObject();
                Send(new JsonObject { ["event"] = "setImage", ["context"] = ctx, ["payload"] = new JsonObject { ["image"] = KeyImages.FavoritesKey(), ["target"] = 0 } });
                break;
            case "titleParametersDidChange":
                // Anzeigetext und Schriftfarbe aus BullDeck: Text selbst unter den Stern zeichnen
                lock (Lock) if (!Settings.ContainsKey(ctx!)) return;
                var title = (string?)m["payload"]?["title"] ?? "";
                var color = (string?)m["payload"]?["titleParameters"]?["titleColor"] ?? "#FFFFFF";
                Send(new JsonObject { ["event"] = "setImage", ["context"] = ctx, ["payload"] = new JsonObject { ["image"] = KeyImages.FavoritesKey(title, color), ["target"] = 0 } });
                break;
            case "willDisappear":
                lock (Lock) Settings.Remove(ctx!);
                break;
            case "didReceiveSettings":
                lock (Lock) if (Settings.ContainsKey(ctx!)) Settings[ctx!] = (JsonObject?)settings?.DeepClone() ?? new JsonObject();
                break;
            case "keyDown":
                string browser; string? bg, fg;
                lock (Lock)
                {
                    // Einstellungen aus dem Tastendruck selbst (immer aktuell), sonst die gemerkten
                    if (settings != null) Settings[ctx!] = (JsonObject)settings.DeepClone();
                    Settings.TryGetValue(ctx!, out var s);
                    browser = (string?)s?["browser"] ?? "edge";
                    bg = (string?)s?["background"]; fg = (string?)s?["color"];
                }
                // Menü auf eigenem Thread, damit weitere Nachrichten von BullDeck nicht warten müssen
                _ = Task.Run(() =>
                {
                    var url = ShowMenu(browser, out bool found, bg, fg);
                    if (!found) Send(new JsonObject { ["event"] = "showAlert", ["context"] = ctx });
                    if (url != null) OpenUrl(url);
                });
                break;
        }
    }

    /// <summary>Favoriten einlesen und als Menü zeigen; Rückgabe: gewählte Adresse oder null.</summary>
    static string? ShowMenu(string browserName, out bool found, string? bg = null, string? fg = null)
    {
        var b = Bookmarks.ParseBrowser(browserName);
        var root = Bookmarks.Load(b);
        found = root != null && root.Children.Count > 0;
        if (!found) { Log.Error($"Keine Favoriten von {Bookmarks.Name(b)} gefunden"); return null; }
        // Wie in Edge: Inhalt der Favoritenleiste direkt, die anderen Wurzelordner („Weitere Favoriten“ …) als Untermenü
        var top = new Node { Children = [.. root!.Children[0].Children, .. root.Children.Skip(1)] };
        using var icons = new Favicons(b);
        return FavoritesMenu.Show(top, icons.Bytes, bg, fg);
    }

    /// <summary>Im Standardbrowser öffnen – nur echte Web-Adressen (keine „javascript:“-Lesezeichen).</summary>
    static void OpenUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https" or "ftp" or "file"))
        {
            Log.Info("Favorit wird nicht geöffnet (keine Web-Adresse): " + url);
            return;
        }
        try { Process.Start(new ProcessStartInfo(u.AbsoluteUri) { UseShellExecute = true }); }
        catch (Exception e) { Log.Error("Öffnen: " + e.Message); }
    }

    static int ListToConsole(string browserName)
    {
        var b = Bookmarks.ParseBrowser(browserName);
        var root = Bookmarks.Load(b);
        if (root == null) { Console.WriteLine($"Keine Favoriten von {Bookmarks.Name(b)} gefunden."); return 1; }
        using var icons = new Favicons(b);
        void Print(Node n, string indent)
        {
            foreach (var c in n.Children)
            {
                if (c.IsFolder) { Console.WriteLine($"{indent}[{c.Title}]"); Print(c, indent + "  "); }
                else Console.WriteLine($"{indent}{c.Title}  {c.Url}{(icons.Bytes(c.Url!) != null ? "  (Icon)" : "")}");
            }
        }
        Console.WriteLine($"Favoriten von {Bookmarks.Name(b)}:");
        Print(root, "  ");
        return 0;
    }
}
