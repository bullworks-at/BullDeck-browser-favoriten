using System.Text.Json.Nodes;

namespace BrowserFavoriten;

/// <summary>Ein Favorit (mit <see cref="Url"/>) oder ein Ordner (mit <see cref="Children"/>).</summary>
public sealed class Node
{
    public string Title = "";
    public string? Url;
    public List<Node> Children = [];
    public bool IsFolder => Url == null;
}

public enum Browser { Edge, Chrome, Firefox }

/// <summary>
/// Liest die Favoriten (Lesezeichen) eines Browsers – nur lesend, aus den Dateien im Benutzerprofil:
/// Edge/Chrome „Bookmarks“ (JSON), Firefox „places.sqlite“. Ergebnis ist ein Baum wie im Browser:
/// oben die Wurzelordner (Favoritenleiste, Weitere Favoriten …), darunter Ordner und Favoriten.
/// </summary>
public static class Bookmarks
{
    public static Browser ParseBrowser(string? s) => s?.ToLowerInvariant() switch
    {
        "chrome" => Browser.Chrome,
        "firefox" => Browser.Firefox,
        _ => Browser.Edge,
    };

    public static string Name(Browser b) => b switch { Browser.Chrome => "Chrome", Browser.Firefox => "Firefox", _ => "Edge" };

    /// <summary>Profilordner von Edge bzw. Chrome („Default“, sonst das erste „Profile …“).</summary>
    public static string? ChromiumProfile(Browser b)
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var userData = b == Browser.Chrome ? Path.Combine(local, "Google", "Chrome", "User Data") : Path.Combine(local, "Microsoft", "Edge", "User Data");
        if (!Directory.Exists(userData)) return null;
        var def = Path.Combine(userData, "Default");
        if (File.Exists(Path.Combine(def, "Bookmarks"))) return def;
        return Directory.GetDirectories(userData, "Profile *").OrderBy(d => d).FirstOrDefault(d => File.Exists(Path.Combine(d, "Bookmarks")));
    }

    /// <summary>Standardprofil von Firefox laut profiles.ini (sonst „*.default-release“).</summary>
    public static string? FirefoxProfile()
    {
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Mozilla", "Firefox");
        var ini = Path.Combine(root, "profiles.ini");
        if (File.Exists(ini))
        {
            string? section = null, path = null, installDefault = null, defPath = null; bool rel = true, isDef = false;
            void Flush()
            {
                if (section?.StartsWith("Profile") == true && isDef && path != null) defPath ??= rel ? Path.Combine(root, path) : path;
                path = null; rel = true; isDef = false;
            }
            foreach (var raw in File.ReadAllLines(ini))
            {
                var line = raw.Trim();
                if (line.StartsWith('[')) { Flush(); section = line.Trim('[', ']'); continue; }
                var eq = line.IndexOf('='); if (eq < 0) continue;
                var (k, v) = (line[..eq], line[(eq + 1)..]);
                if (section?.StartsWith("Install") == true && k == "Default") installDefault ??= v;
                else if (k == "Path") path = v.Replace('/', Path.DirectorySeparatorChar);
                else if (k == "IsRelative") rel = v == "1";
                else if (k == "Default" && v == "1") isDef = true;
            }
            Flush();
            // Neuere Firefox-Versionen: [Install…] Default=Profiles/xyz.default-release ist das tatsächlich benutzte Profil
            if (installDefault != null)
            {
                var p = Path.Combine(root, installDefault.Replace('/', Path.DirectorySeparatorChar));
                if (File.Exists(Path.Combine(p, "places.sqlite"))) return p;
            }
            if (defPath != null && File.Exists(Path.Combine(defPath, "places.sqlite"))) return defPath;
        }
        var profiles = Path.Combine(root, "Profiles");
        return Directory.Exists(profiles)
            ? Directory.GetDirectories(profiles).OrderByDescending(d => d.EndsWith(".default-release")).FirstOrDefault(d => File.Exists(Path.Combine(d, "places.sqlite")))
            : null;
    }

    /// <summary>Favoriten-Baum des Browsers (Wurzel ohne Titel), oder null, wenn nichts gefunden wurde.</summary>
    public static Node? Load(Browser b)
    {
        try
        {
            if (b == Browser.Firefox) return FirefoxProfile() is { } fp ? LoadFirefox(Path.Combine(fp, "places.sqlite")) : null;
            var prof = ChromiumProfile(b);
            if (prof == null) return null;
            using var fs = new FileStream(Path.Combine(prof, "Bookmarks"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var sr = new StreamReader(fs);
            return ParseChromium(sr.ReadToEnd());
        }
        catch (Exception e) { Log.Error($"Favoriten von {Name(b)}: {e.Message}"); return null; }
    }

    /// <summary>„Bookmarks“-Datei von Edge/Chrome: roots.bookmark_bar, roots.other, roots.synced.</summary>
    public static Node ParseChromium(string json)
    {
        var root = new Node();
        var roots = JsonNode.Parse(json)?["roots"] as JsonObject;
        foreach (var key in new[] { "bookmark_bar", "other", "synced" })
            if (roots?[key] is JsonObject r && ParseChromiumNode(r) is { } n && n.Children.Count > 0)
                root.Children.Add(n);
        return root;
    }

    static Node? ParseChromiumNode(JsonObject o)
    {
        var type = (string?)o["type"];
        if (type == "url") return (string?)o["url"] is { } u ? new Node { Title = (string?)o["name"] ?? u, Url = u } : null;
        if (type != "folder") return null;
        var n = new Node { Title = (string?)o["name"] ?? "" };
        foreach (var c in (o["children"] as JsonArray ?? []).OfType<JsonObject>())
            if (ParseChromiumNode(c) is { } cn) n.Children.Add(cn);
        return n;
    }

    /// <summary>Firefox: moz_bookmarks (Typ 1 = Lesezeichen, 2 = Ordner) mit moz_places (Adresse).</summary>
    static Node? LoadFirefox(string places)
    {
        using var db = Sqlite.OpenCopy(places);
        if (db == null) return null;
        var rows = new List<(long id, long parent, long type, string? title, string? url, long pos, string? guid)>();
        db.Query("SELECT b.id, b.parent, b.type, b.title, p.url, b.position, b.guid FROM moz_bookmarks b LEFT JOIN moz_places p ON p.id = b.fk",
            r => rows.Add((r.Long(0), r.Long(1), r.Long(2), r.Text(3), r.Text(4), r.Long(5), r.Text(6))));
        return BuildFirefox(rows);
    }

    /// <summary>Baum aus den Zeilen von moz_bookmarks bauen (öffentlich für die Tests).</summary>
    public static Node BuildFirefox(List<(long id, long parent, long type, string? title, string? url, long pos, string? guid)> rows)
    {
        var nodes = new Dictionary<long, Node>();
        foreach (var r in rows)
        {
            if (r.type == 1 && r.url is { } u && !u.StartsWith("place:")) nodes[r.id] = new Node { Title = string.IsNullOrEmpty(r.title) ? u : r.title, Url = u };
            else if (r.type == 2) nodes[r.id] = new Node { Title = r.title ?? "" };
        }
        foreach (var r in rows.OrderBy(r => r.pos))
            if (nodes.TryGetValue(r.id, out var n) && r.id != r.parent && nodes.TryGetValue(r.parent, out var p) && p.IsFolder)
                p.Children.Add(n);
        // Wurzelordner wie im Firefox-Menü: Symbolleiste, Menü, Weitere, Mobil
        var root = new Node();
        var names = new Dictionary<string, string>
        {
            ["toolbar_____"] = "Lesezeichen-Symbolleiste", ["menu________"] = "Lesezeichen-Menü",
            ["unfiled_____"] = "Weitere Lesezeichen", ["mobile______"] = "Mobile Lesezeichen",
        };
        foreach (var (guid, name) in names)
            if (rows.FirstOrDefault(r => r.guid == guid) is { id: > 0 } rr && nodes.TryGetValue(rr.id, out var f) && f.Children.Count > 0)
            {
                if (string.IsNullOrEmpty(f.Title) || f.Title is "toolbar" or "menu" or "unfiled" or "mobile") f.Title = name;
                root.Children.Add(f);
            }
        return root;
    }
}
