namespace MerienelBrief.Infrastructure.Identity;

/// <summary>Roles del sistema. Sus identificadores son fijos porque se siembran por migración.</summary>
public static class SystemRoles
{
    public const string Reader = "Reader";
    public const string Editor = "Editor";
    public const string Admin = "Admin";

    internal static readonly (Guid Id, string Name)[] All =
    [
        (new Guid("0193c3a0-0000-7000-8000-000000000101"), Reader),
        (new Guid("0193c3a0-0000-7000-8000-000000000102"), Editor),
        (new Guid("0193c3a0-0000-7000-8000-000000000103"), Admin),
    ];
}
