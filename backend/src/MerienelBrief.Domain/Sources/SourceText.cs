using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace MerienelBrief.Domain.Sources;

/// <summary>Normalización de lo que llega de las fuentes: URL canónica, texto plano y huella de contenido.</summary>
public static partial class SourceText
{
    private static readonly string[] TrackingPrefixes = ["utm_", "mc_", "fbclid", "gclid", "at_"];

    /// <summary>
    /// URL canónica para deduplicar: https, host en minúsculas, sin fragmento ni parámetros de
    /// seguimiento. Devuelve <c>null</c> si no es una URL http(s) absoluta.
    /// </summary>
    public static string? CanonicalUrl(string? url)
    {
        if (!Uri.TryCreate(url?.Trim(), UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
        {
            return null;
        }

        var query = string.Join('&', uri.Query.TrimStart('?')
            .Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Where(p => !TrackingPrefixes.Any(t => p.StartsWith(t, StringComparison.OrdinalIgnoreCase))));
        var builder = new UriBuilder(uri)
        {
            Scheme = Uri.UriSchemeHttps,
            Port = -1,
            Host = uri.Host.ToLowerInvariant(),
            Fragment = string.Empty,
            Query = query,
        };
        return builder.Uri.AbsoluteUri;
    }

    /// <summary>Texto plano a partir del HTML de un feed: sin etiquetas, entidades resueltas, espacios colapsados.</summary>
    public static string PlainText(string? html, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return string.Empty;
        }

        var withoutBlocks = ScriptOrStyle().Replace(html, " ");
        var text = WebUtility.HtmlDecode(Tag().Replace(withoutBlocks, " "));
        text = Whitespace().Replace(text, " ").Trim();
        return text.Length <= maxLength ? text : text[..maxLength].TrimEnd() + "…";
    }

    /// <summary>
    /// Huella para detectar el mismo contenido con otra URL: SHA-256 del titular normalizado
    /// (minúsculas, sin tildes ni signos).
    /// </summary>
    public static string ContentHash(string title)
    {
        var normalized = Normalize(title);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)));
    }

    /// <summary>
    /// Parecido entre dos titulares: índice de Jaccard sobre sus palabras significativas (normalizadas,
    /// de tres letras o más y sin palabras vacías). 1 = mismas palabras, 0 = ninguna en común.
    /// </summary>
    public static double TitleSimilarity(string a, string b)
    {
        var x = Words(a);
        var y = Words(b);
        if (x.Count == 0 || y.Count == 0)
        {
            return 0;
        }

        var common = x.Count(y.Contains);
        return (double)common / (x.Count + y.Count - common);
    }

    public static string Normalize(string text)
    {
        var decomposed = text.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
        {
            var category = CharUnicodeInfo.GetUnicodeCategory(c);
            if (category == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            builder.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : ' ');
        }

        return Whitespace().Replace(builder.ToString(), " ").Trim();
    }

    private static readonly HashSet<string> StopWords = new(
        [
            "los", "las", "del", "que", "con", "por", "para", "una", "uno", "unos", "unas", "sus", "como", "mas", "sobre", "entre", "tras", "ante", "segun", "este", "esta", "estos", "estas",
            "the", "and", "for", "with", "from", "into", "that", "this", "its", "are", "was", "has", "have", "new", "over",
        ],
        StringComparer.Ordinal);

    private static HashSet<string> Words(string text) =>
        Normalize(text)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(w => w.Length >= 3 && !StopWords.Contains(w))
            .ToHashSet(StringComparer.Ordinal);

    [GeneratedRegex(@"<(script|style)[^>]*>.*?</\1>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex ScriptOrStyle();

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex Tag();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
