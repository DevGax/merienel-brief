using MerienelBrief.Domain.Common;

namespace MerienelBrief.Domain.Catalog;

/// <summary>
/// Categoría editorial. Se gestiona desde la base de datos (habilitar, ordenar, renombrar),
/// nunca está acoplada al frontend.
/// </summary>
public sealed class Category : AuditableEntity
{
    public const int NameMaxLength = 80;
    public const int DescriptionMaxLength = 400;
    public const int AccentTokenMaxLength = 40;

    private Category(Guid id, string slug, string name, string description, int sortOrder, string accentToken)
        : base(id)
    {
        Slug = slug;
        Name = name;
        Description = description;
        SortOrder = sortOrder;
        AccentToken = accentToken;
        IsEnabled = true;
    }

    public string Slug { get; private set; }

    public string Name { get; private set; }

    public string Description { get; private set; }

    public int SortOrder { get; private set; }

    public bool IsEnabled { get; private set; }

    /// <summary>Nombre del token CSS de acento de la categoría (p. ej. <c>cat-history</c>).</summary>
    public string AccentToken { get; private set; }

    public DateTimeOffset? DeletedAt { get; private set; }

    public static Category Create(Guid id, string slug, string name, string description, int sortOrder, string accentToken)
    {
        if (id == Guid.Empty)
        {
            throw new DomainException("invalid_id", "La categoría necesita un identificador.");
        }

        return new Category(
            id,
            Catalog.Slug.Validate(slug),
            RequireText(name, NameMaxLength, nameof(Name)),
            RequireText(description, DescriptionMaxLength, nameof(Description), allowEmpty: true),
            RequireSortOrder(sortOrder),
            Catalog.Slug.Validate(accentToken));
    }

    public void Rename(string name, string description)
    {
        Name = RequireText(name, NameMaxLength, nameof(Name));
        Description = RequireText(description, DescriptionMaxLength, nameof(Description), allowEmpty: true);
    }

    public void MoveTo(int sortOrder) => SortOrder = RequireSortOrder(sortOrder);

    public void Enable()
    {
        if (DeletedAt is not null)
        {
            throw new DomainException("category_deleted", "No se puede habilitar una categoría eliminada.");
        }

        IsEnabled = true;
    }

    public void Disable() => IsEnabled = false;

    public void SoftDelete(DateTimeOffset at)
    {
        IsEnabled = false;
        DeletedAt ??= at;
    }

    private static int RequireSortOrder(int sortOrder) =>
        sortOrder >= 0
            ? sortOrder
            : throw new DomainException("invalid_sort_order", "El orden debe ser cero o positivo.");

    private static string RequireText(string value, int maxLength, string field, bool allowEmpty = false)
    {
        ArgumentNullException.ThrowIfNull(value);
        var trimmed = value.Trim();

        if ((!allowEmpty && trimmed.Length == 0) || trimmed.Length > maxLength)
        {
            throw new DomainException(
                "invalid_" + field.ToLowerInvariant(),
                $"{field} es obligatorio y no puede superar {maxLength} caracteres.");
        }

        return trimmed;
    }
}
