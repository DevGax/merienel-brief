using System.Globalization;
using System.Text;

namespace MerienelBrief.Domain.Quality;

/// <summary>Medidas deterministas del texto: legibilidad en español y solapamiento literal con las fuentes.</summary>
public static class TextMetrics
{
    private const string Vowels = "aeiouáéíóúü";
    private const string Strong = "aeoáéíóú";

    /// <summary>
    /// Índice de Fernández-Huerta: 206,84 − 0,60·P − 1,02·F, con P sílabas y F frases por cada 100 palabras.
    /// Las sílabas se cuentan por núcleos vocálicos (diptongo = 1, hiato = 2); es una aproximación suficiente
    /// para comparar textos, no un silabeo ortográfico.
    /// </summary>
    public static double FernandezHuerta(string text)
    {
        var words = Words(text);
        if (words.Count == 0)
        {
            return 0;
        }

        var sentences = Math.Max(1, text.Split(['.', '!', '?', '…', ':', ';'], StringSplitOptions.RemoveEmptyEntries)
            .Count(s => s.Any(char.IsLetter)));
        var syllables = words.Sum(Syllables);
        var p = syllables * 100.0 / words.Count;
        var f = sentences * 100.0 / words.Count;
        return 206.84 - (0.60 * p) - (1.02 * f);
    }

    /// <summary>Legibilidad normalizada a 0–1: 30 o menos (muy difícil) = 0; 70 o más (normal o fácil) = 1.</summary>
    public static double Legibility(string text) => Math.Round(Math.Clamp((FernandezHuerta(text) - 30) / 40, 0, 1), 4);

    public static int Syllables(string word)
    {
        var w = word.ToLowerInvariant();
        var count = 0;
        var previous = '\0';
        foreach (var c in w)
        {
            if (!Vowels.Contains(c, StringComparison.Ordinal))
            {
                previous = '\0';
                continue;
            }

            // Una vocal abre sílaba nueva si no hay vocal antes o si con la anterior forma hiato
            // (dos fuertes, o una débil acentuada).
            if (previous == '\0' || IsHiatus(previous, c))
            {
                count++;
            }

            previous = c;
        }

        return Math.Max(1, count);
    }

    /// <summary>
    /// Mayor tramo de texto copiado literalmente de alguna fuente (en caracteres) y fracción del texto
    /// cubierta por tramos de al menos <paramref name="minWords"/> palabras seguidas.
    /// </summary>
    public static (int LongestRunChars, double Share) LiteralOverlap(string text, IEnumerable<string> sources, int minWords = 8)
    {
        ArgumentNullException.ThrowIfNull(sources);
        var words = Words(text);
        if (words.Count < minWords)
        {
            return (0, 0);
        }

        var shingles = new HashSet<string>(StringComparer.Ordinal);
        foreach (var source in sources)
        {
            var sw = Words(source);
            for (var i = 0; i + minWords <= sw.Count; i++)
            {
                shingles.Add(string.Join(' ', sw.Skip(i).Take(minWords)));
            }
        }

        var covered = new bool[words.Count];
        var longest = 0;
        var runStart = -1;
        for (var i = 0; i + minWords <= words.Count; i++)
        {
            var hit = shingles.Contains(string.Join(' ', words.Skip(i).Take(minWords)));
            if (hit)
            {
                runStart = runStart < 0 ? i : runStart;
                for (var k = i; k < i + minWords; k++)
                {
                    covered[k] = true;
                }

                var runChars = string.Join(' ', words.Skip(runStart).Take(i + minWords - runStart)).Length;
                longest = Math.Max(longest, runChars);
            }
            else
            {
                runStart = -1;
            }
        }

        return (longest, Math.Round(covered.Count(c => c) / (double)words.Count, 4));
    }

    private static bool IsHiatus(char a, char b) =>
        (Strong.Contains(a, StringComparison.Ordinal) && Strong.Contains(b, StringComparison.Ordinal)) || a is 'í' or 'ú' || b is 'í' or 'ú';

    private static List<string> Words(string? text)
    {
        var normalized = (text ?? string.Empty).Normalize(NormalizationForm.FormC).ToLower(CultureInfo.GetCultureInfo("es-ES"));
        var words = new List<string>();
        var current = new StringBuilder();
        foreach (var c in normalized)
        {
            if (char.IsLetterOrDigit(c))
            {
                current.Append(c);
            }
            else if (current.Length > 0)
            {
                words.Add(current.ToString());
                current.Clear();
            }
        }

        if (current.Length > 0)
        {
            words.Add(current.ToString());
        }

        return words;
    }
}
