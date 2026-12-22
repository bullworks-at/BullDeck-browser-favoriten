using System.Security;
using System.Text;
using System.Text.RegularExpressions;

namespace BrowserFavoriten;

/// <summary>
/// Eigenes Tastensymbol (Stern, keine Browser-Logos). Ohne Anzeigetext 98 px wie die anderen Icon-Tasten,
/// mit Anzeigetext kleiner und der Text darunter in der Schriftfarbe aus BullDeck.
/// </summary>
public static class KeyImages
{
    const string Accent = "#F5C542";

    const string Star = "<path d='M12 2.8l2.6 5.6 6.1.7-4.5 4.2 1.2 6-5.4-3-5.4 3 1.2-6-4.5-4.2 6.1-.7z' fill='" + Accent + "' stroke='" + Accent + "' stroke-width='1.3' stroke-linejoin='round'/>";

    public static string Svg(string title = "", string color = "#FFFFFF")
    {
        var sb = new StringBuilder("<svg xmlns='http://www.w3.org/2000/svg' width='144' height='144' viewBox='0 0 144 144'>");
        title = title.Replace("\r", "").Replace('\n', ' ').Trim();
        if (title.Length == 0) sb.Append("<g transform='translate(23 23) scale(4.0833)'>").Append(Star).Append("</g>");
        else
        {
            // wie bei den anderen eigenen Plugins: Symbol oben, Text unten (Schrift wie die Statuszeilen)
            if (!Regex.IsMatch(color, "^#[0-9a-fA-F]{6}$")) color = "#FFFFFF";
            var t = title.Length <= 13 ? title : title[..12].TrimEnd() + "…";
            int size = t.Length <= 6 ? 30 : t.Length <= 9 ? 24 : t.Length <= 11 ? 20 : 18;
            sb.Append("<g transform='translate(45.6 18) scale(2.2)'>").Append(Star).Append("</g>");
            sb.Append($"<text x='72' y='112' font-family='Segoe UI, Arial, sans-serif' font-size='{size}' font-weight='700' fill='{color}' text-anchor='middle'>{SecurityElement.Escape(t)}</text>");
        }
        return sb.Append("</svg>").ToString();
    }

    public static string FavoritesKey(string title = "", string color = "#FFFFFF") =>
        "data:image/svg+xml;base64," + Convert.ToBase64String(Encoding.UTF8.GetBytes(Svg(title, color)));
}
