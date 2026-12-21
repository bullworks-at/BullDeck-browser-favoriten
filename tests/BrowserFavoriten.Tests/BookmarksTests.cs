using Xunit;

namespace BrowserFavoriten.Tests;

public class BookmarksTests
{
    [Fact]
    public void Chromium_bookmarks_become_a_tree()
    {
        const string json = """
        { "roots": {
            "bookmark_bar": { "type": "folder", "name": "Favoritenleiste", "children": [
              { "type": "url", "name": "BullDeck", "url": "https://github.com/bullworks-at/bulldeck" },
              { "type": "folder", "name": "Arbeit", "children": [ { "type": "url", "name": "Teams", "url": "https://teams.microsoft.com" } ] } ] },
            "other": { "type": "folder", "name": "Weitere Favoriten", "children": [] },
            "synced": { "type": "folder", "name": "Mobile Favoriten", "children": [ { "type": "url", "name": "Wetter", "url": "https://wetter.at" } ] } } }
        """;
        var root = Bookmarks.ParseChromium(json);
        Assert.Equal(new[] { "Favoritenleiste", "Mobile Favoriten" }, root.Children.Select(c => c.Title));   // leere Ordner fehlen
        var bar = root.Children[0];
        Assert.Equal("https://github.com/bullworks-at/bulldeck", bar.Children[0].Url);
        Assert.True(bar.Children[1].IsFolder);
        Assert.Equal("Teams", bar.Children[1].Children[0].Title);
    }

    [Fact]
    public void Firefox_rows_become_a_tree_in_order()
    {
        var rows = new List<(long, long, long, string?, string?, long, string?)>
        {
            (1, 0, 2, "", null, 0, "root________"),
            (3, 1, 2, "toolbar", null, 1, "toolbar_____"),
            (10, 3, 1, "Zweiter", "https://b.example", 1, "x1"),
            (11, 3, 1, "Erster", "https://a.example", 0, "x2"),
            (12, 3, 1, "Abfrage", "place:sort=8", 2, "x3"),
        };
        var root = Bookmarks.BuildFirefox(rows);
        var tb = Assert.Single(root.Children);
        Assert.Equal("Lesezeichen-Symbolleiste", tb.Title);
        Assert.Equal(new[] { "Erster", "Zweiter" }, tb.Children.Select(c => c.Title));   // „place:“ wird ausgelassen
    }

    [Fact]
    public void Svg_icons_are_detected()
    {
        Assert.True(Favicons.IsSvg("<svg xmlns='x'/>"u8.ToArray()));
        Assert.False(Favicons.IsSvg([0x89, (byte)'P', (byte)'N', (byte)'G', 0]));
    }

    [Fact]
    public void Menu_texts_are_shortened_and_escaped()
    {
        Assert.Equal("Tom && Jerry", FavoritesMenu.MenuText("Tom & Jerry"));
        var t = FavoritesMenu.MenuText(new string('a', 80));
        Assert.Equal(45, t.Length);
        Assert.EndsWith("…", t);
    }
}
