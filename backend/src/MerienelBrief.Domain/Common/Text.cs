namespace MerienelBrief.Domain.Common;

/// <summary>Validación de textos editoriales: recorta, exige contenido y limita longitud.</summary>
public static class Text
{
    public static string Require(string? value, int maxLength, string code)
    {
        var trimmed = value?.Trim() ?? string.Empty;
        if (trimmed.Length == 0 || trimmed.Length > maxLength)
        {
            throw new DomainException("invalid_" + code, $"El campo «{code}» es obligatorio y no puede superar {maxLength} caracteres.");
        }

        return trimmed;
    }

    public static string Optional(string? value, int maxLength, string code)
    {
        var trimmed = value?.Trim() ?? string.Empty;
        if (trimmed.Length > maxLength)
        {
            throw new DomainException("invalid_" + code, $"El campo «{code}» no puede superar {maxLength} caracteres.");
        }

        return trimmed;
    }
}
