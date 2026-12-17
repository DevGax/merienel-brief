using MerienelBrief.Infrastructure.Email;
using MerienelBrief.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace MerienelBrief.Infrastructure.Identity;

public static class AccountsRegistration
{
    /// <summary>Identity, tokens, correo y casos de uso de cuenta. Solo lo registra la API.</summary>
    public static IServiceCollection AddAccounts(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<AuthOptions>()
            .Bind(configuration.GetSection(AuthOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddOptions<SmtpOptions>()
            .Bind(configuration.GetSection(SmtpOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        // Claves de Data Protection en PostgreSQL y, con certificado, cifradas en reposo (ADR-032).
        services.AddMerienelDataProtection(configuration);

        services.AddIdentityCore<AppUser>()
            .AddRoles<AppRole>()
            .AddEntityFrameworkStores<AppDbContext>()
            .AddDefaultTokenProviders()
            .AddErrorDescriber<SpanishIdentityErrorDescriber>()
            .AddPasswordValidator<PasswordPolicyValidator>();

        services.AddOptions<IdentityOptions>().Configure<IOptions<AuthOptions>>((identity, auth) =>
        {
            identity.User.RequireUniqueEmail = true;
            identity.SignIn.RequireConfirmedEmail = true;
            identity.Password.RequiredLength = PasswordPolicyValidator.MinLength;
            identity.Password.RequireDigit = false;
            identity.Password.RequireLowercase = false;
            identity.Password.RequireUppercase = false;
            identity.Password.RequireNonAlphanumeric = false;
            identity.Password.RequiredUniqueChars = 1;
            identity.Lockout.AllowedForNewUsers = true;
            identity.Lockout.MaxFailedAccessAttempts = auth.Value.MaxFailedAccessAttempts;
            identity.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(auth.Value.LockoutMinutes);
        });
        services.AddOptions<DataProtectionTokenProviderOptions>().Configure<IOptions<AuthOptions>>((tokens, auth) =>
            tokens.TokenLifespan = TimeSpan.FromHours(auth.Value.EmailTokenLifespanHours));

        services.AddSingleton<JwtSigningKey>();
        services.AddSingleton<AccessTokenIssuer>();
        services.AddScoped<RefreshTokenService>();
        services.AddScoped<AccountService>();
        services.AddScoped<MfaService>();
        // El secreto TOTP y los códigos de recuperación, cifrados en identity.user_tokens (ADR-035).
        services.Replace(ServiceDescriptor.Scoped<IUserStore<AppUser>, ProtectedUserStore>());

        services.AddSingleton<EmailOutbox>();
        services.AddScoped<IEmailSender, SmtpEmailSender>();
        services.AddHostedService<EmailDispatcher>();

        services.AddScoped<RoleAdministration>();
        services.AddScoped<AdminUsersService>();
        services.AddScoped<Seed.DevPipelineSeeder>();
        return services;
    }
}
