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

    [GeneratedRegex("^[a-z0-9]+(?:-[a-z0-9]+)*$", RegexOptions.CultureInvariant)]
    private static partial Regex SlugPattern();
}
