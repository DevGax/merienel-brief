namespace MerienelBrief.Infrastructure.Persistence;

/// <summary>Enums persistidos como <c>text</c> con <c>CHECK</c> (docs/DATABASE.md, convenciones).</summary>
internal static class EnumCheck
{
    public static string Sql<TEnum>(string column)
        where TEnum : struct, Enum =>
        $"{column} IN ({string.Join(", ", Enum.GetNames<TEnum>().Select(n => $"'{n}'"))})";
}
