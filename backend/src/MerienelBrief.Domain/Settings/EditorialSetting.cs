using MerienelBrief.Domain.Common;

namespace MerienelBrief.Domain.Settings;

/// <summary>
/// Ajuste editorial guardado (tabla <c>editorial_settings</c>): un documento JSON por clave con versión
/// creciente. Cambiarlo exige la versión leída (concurrencia optimista) y siempre se audita.
/// </summary>
public sealed class EditorialSetting
{
    public const int KeyMaxLength = 60;

    private EditorialSetting(string key, string valueJson, int version, DateTimeOffset updatedAt, Guid? updatedBy)
    {
        Key = key;
        ValueJson = valueJson;
        Version = version;
        UpdatedAt = updatedAt;
        UpdatedBy = updatedBy;
    }

    public string Key { get; private set; }

    public string ValueJson { get; private set; }

    /// <summary>Empieza en 1 y sube con cada cambio.</summary>
    public int Version { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    public static EditorialSetting Create(string key, string valueJson, DateTimeOffset now, Guid? updatedBy) =>
        new(Text.Require(key, KeyMaxLength, "setting_key"), Require(valueJson), 1, now, updatedBy);

    /// <param name="expectedVersion">Versión que el editor tenía delante; si otro cambió el ajuste entre medias, se rechaza.</param>
    public void Update(string valueJson, int expectedVersion, DateTimeOffset now, Guid? updatedBy)
    {
        if (expectedVersion != Version)
        {
            throw new DomainException("settings-version-conflict", "Otra persona ha cambiado los ajustes. Recarga la página y vuelve a aplicar tus cambios.");
        }

        ValueJson = Require(valueJson);
        Version++;
        UpdatedAt = now;
        UpdatedBy = updatedBy;
    }

    private static string Require(string valueJson) =>
        string.IsNullOrWhiteSpace(valueJson) ? throw new DomainException("invalid-setting", "El ajuste no puede estar vacío.") : valueJson;
}
