using System.Text;

namespace BrowserFavoriten;

/// <summary>Eigenes Tastensymbol (Stern, keine Browser-Logos), 98 px wie die anderen Icon-Tasten.</summary>
public static class KeyImages
{
    const string Accent = "#F5C542";

    public static string FavoritesKey() =>
        "data:image/svg+xml;base64," + Convert.ToBase64String(Encoding.UTF8.GetBytes(
            "<svg xmlns='http://www.w3.org/2000/svg' width='144' height='144' viewBox='0 0 144 144'>" +
            $"<g transform='translate(23 23) scale(4.0833)'><path d='M12 2.8l2.6 5.6 6.1.7-4.5 4.2 1.2 6-5.4-3-5.4 3 1.2-6-4.5-4.2 6.1-.7z' fill='{Accent}' stroke='{Accent}' stroke-width='1.3' stroke-linejoin='round'/></g></svg>"));
}
