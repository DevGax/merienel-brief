using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using MerienelBrief.Domain.Common;

namespace MerienelBrief.Domain.Catalog;

/// <summary>Identificador legible en URL: minúsculas ASCII, dígitos y guiones simples.</summary>
public static partial class Slug
{
    public const int MaxLength = 80;

    public static string Validate(string value)
    {
        ArgumentNullException.ThrowIfNull(value);

        if (value.Length is 0 or > MaxLength || !SlugPattern().IsMatch(value))
        {
            throw new DomainException(
                "invalid_slug",
                $"El slug '{value}' no es válido: usa minúsculas, dígitos y guiones (máx. {MaxLength}).");
        }

        return value;
    }

    /// <summary>Slug a partir de un titular: sin tildes, minúsculas y guiones, cortado en una palabra entera.</summary>
    public static string FromText(string text, string suffix)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(suffix);
        var builder = new StringBuilder();
        foreach (var c in text.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            var lower = char.ToLowerInvariant(c);
            builder.Append(lower is >= 'a' and <= 'z' or >= '0' and <= '9' ? lower : '-');
        }

        var words = builder.ToString().Split('-', StringSplitOptions.RemoveEmptyEntries);
        var room = MaxLength - suffix.Length - 1;
        var slug = new StringBuilder();
        foreach (var word in words)
        {
            if (slug.Length + word.Length + 1 > room)
            {
                break;
            }

            slug.Append(slug.Length == 0 ? string.Empty : "-").Append(word);
        }

        var result = slug.Length == 0 ? suffix : $"{slug}-{suffix}";
        return Validate(result);
    }

    [GeneratedRegex("^[a-z0-9]+(?:-[a-z0-9]+)*$", RegexOptions.CultureInvariant)]
    private static partial Regex SlugPattern();
}
