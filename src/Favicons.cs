namespace BrowserFavoriten;

/// <summary>
/// Webseiten-Icons aus der lokalen Icon-Datenbank des Browsers (Edge/Chrome „Favicons“, Firefox „favicons.sqlite“).
/// Nur lesend, aus einer Kopie; es wird nichts aus dem Internet geladen.
/// </summary>
public sealed class Favicons : IDisposable
{
    readonly Sqlite? _db;
    readonly bool _firefox;
    readonly Dictionary<string, byte[]?> _cache = new();

    public Favicons(Browser b)
    {
        _firefox = b == Browser.Firefox;
        var file = _firefox
            ? Bookmarks.FirefoxProfile() is { } fp ? Path.Combine(fp, "favicons.sqlite") : null
            : Bookmarks.ChromiumProfile(b) is { } cp ? Path.Combine(cp, "Favicons") : null;
        _db = file != null ? Sqlite.OpenCopy(file) : null;
    }

    /// <summary>Icon der Seite als Bilddaten (größte vorhandene Auflösung), sonst null.</summary>
    public byte[]? Bytes(string pageUrl)
    {
        if (_db == null) return null;
        if (_cache.TryGetValue(pageUrl, out var c)) return c;
        byte[]? data = null;
        var sql = _firefox
            ? "SELECT i.data FROM moz_pages_w_icons p JOIN moz_icons_to_pages ip ON ip.page_id = p.id JOIN moz_icons i ON i.id = ip.icon_id WHERE p.page_url = ? ORDER BY i.width DESC LIMIT 1"
            : "SELECT b.image_data FROM icon_mapping m JOIN favicon_bitmaps b ON b.icon_id = m.icon_id WHERE m.page_url = ? ORDER BY b.width DESC LIMIT 1";
        try { _db.Query(sql, r => data ??= r.Blob(0), pageUrl); }
        catch (Exception e) { Log.Error("Favicon: " + e.Message); }
        // SVG kann GDI+ nicht lesen → Weltkugel
        if (data != null && IsSvg(data)) data = null;
        return _cache[pageUrl] = data;
    }

    public static bool IsSvg(byte[] d) => System.Text.Encoding.UTF8.GetString(d, 0, Math.Min(d.Length, 200)).Contains("<svg");

    public void Dispose() => _db?.Dispose();
}
