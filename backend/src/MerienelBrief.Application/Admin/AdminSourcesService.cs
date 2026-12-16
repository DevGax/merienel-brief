using MerienelBrief.Application.Abstractions;
using MerienelBrief.Application.Common;
using MerienelBrief.Domain.Audit;
using MerienelBrief.Domain.Common;
using MerienelBrief.Domain.Sources;
using Microsoft.EntityFrameworkCore;

namespace MerienelBrief.Application.Admin;

public sealed record SourceDto(
    Guid Id,
    string Name,
    SourceConnector Connector,
    string EndpointUrl,
    string HomepageUrl,
    string Language,
    LicenseType LicenseType,
    string LicenseUrl,
    string LicenseNote,
    DateTimeOffset? LicenseVerifiedAt,
    Guid? LicenseVerifiedBy,
    UsageMode UsageMode,
    int ReliabilityTier,
    Guid? DefaultCategoryId,
    int FetchIntervalMinutes,
    bool IsEnabled,
    string DisabledReason,
    DateTimeOffset? LastFetchedAt,
    DateTimeOffset? LastSucceededAt,
    DateTimeOffset? NextFetchAt,
    int ConsecutiveFailures,
    string LastError);

public sealed record CreateSourceCommand(
    string Name,
    SourceConnector Connector,
    string EndpointUrl,
    string HomepageUrl,
    string Language,
    UsageMode UsageMode,
    int ReliabilityTier,
    Guid? DefaultCategoryId,
    int FetchIntervalMinutes);

public sealed record RecordLicenseCommand(LicenseType LicenseType, string LicenseUrl, string Note);

/// <summary>
/// Registro de fuentes (Admin). Toda alta, verificación de licencia, habilitación y deshabilitación queda
/// en <c>audit_logs</c> en la misma transacción. Habilitar exige licencia verificada (dominio y CHECK).
/// </summary>
public sealed class AdminSourcesService(IAppDbContext db, Auditor auditor, TimeProvider clock)
{
    public async Task<IReadOnlyList<SourceDto>> ListAsync(CancellationToken cancellationToken) =>
        (await db.ContentSources.AsNoTracking().OrderBy(s => s.Name).ToListAsync(cancellationToken)).Select(ToDto).ToList();

    public async Task<SourceDto> GetAsync(Guid id, CancellationToken cancellationToken) =>
        ToDto(await FindAsync(id, cancellationToken, tracking: false));

    public async Task<SourceDto> CreateAsync(CreateSourceCommand command, AuditActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var source = ContentSource.Create(
            Guid.CreateVersion7(),
            command.Name,
            command.Connector,
            command.EndpointUrl,
            command.HomepageUrl,
            command.Language,
            command.UsageMode,
            command.ReliabilityTier,
            command.DefaultCategoryId,
            command.FetchIntervalMinutes);

        if (await db.ContentSources.AnyAsync(s => s.EndpointUrl == source.EndpointUrl, cancellationToken))
        {
            throw new DomainException("source-already-registered", "Ya hay una fuente registrada con esa URL.");
        }

        if (command.DefaultCategoryId is { } category && !await db.Categories.AnyAsync(c => c.Id == category, cancellationToken))
        {
            throw new DomainException("invalid-category", "La categoría no existe.");
        }

        db.ContentSources.Add(source);
        auditor.Record(actor, "source.create", "content_source", source.Id.ToString(), after: ToDto(source));
        await db.SaveChangesAsync(cancellationToken);
        return ToDto(source);
    }

    public async Task<SourceDto> RecordLicenseAsync(Guid id, RecordLicenseCommand command, AuditActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(actor);
        var source = await FindAsync(id, cancellationToken);
        var before = LicenseOf(source);
        source.RecordLicense(command.LicenseType, command.LicenseUrl, command.Note, actor.UserId, clock.GetUtcNow());
        auditor.Record(actor, "source.license-verified", "content_source", source.Id.ToString(), before, LicenseOf(source));
        await db.SaveChangesAsync(cancellationToken);
        return ToDto(source);
    }

    public async Task<SourceDto> EnableAsync(Guid id, AuditActor actor, CancellationToken cancellationToken)
    {
        var source = await FindAsync(id, cancellationToken);
        var before = new { source.IsEnabled, source.DisabledReason };
        source.Enable(clock.GetUtcNow());
        auditor.Record(actor, "source.enable", "content_source", source.Id.ToString(), before, new { source.IsEnabled });
        await db.SaveChangesAsync(cancellationToken);
        return ToDto(source);
    }

    public async Task<SourceDto> DisableAsync(Guid id, string reason, AuditActor actor, CancellationToken cancellationToken)
    {
        var source = await FindAsync(id, cancellationToken);
        var before = new { source.IsEnabled, source.DisabledReason };
        source.Disable(reason);
        auditor.Record(actor, "source.disable", "content_source", source.Id.ToString(), before, new { source.IsEnabled, source.DisabledReason });
        await db.SaveChangesAsync(cancellationToken);
        return ToDto(source);
    }

    private async Task<ContentSource> FindAsync(Guid id, CancellationToken cancellationToken, bool tracking = true)
    {
        var query = tracking ? db.ContentSources : db.ContentSources.AsNoTracking();
        return await query.SingleOrDefaultAsync(s => s.Id == id, cancellationToken)
            ?? throw new NotFoundException("source-not-found", "No existe esa fuente.");
    }

    private static object LicenseOf(ContentSource s) =>
        new { LicenseType = s.LicenseType.ToString(), s.LicenseUrl, s.LicenseNote, s.LicenseVerifiedAt, s.LicenseVerifiedBy };

    private static SourceDto ToDto(ContentSource s) =>
        new(
            s.Id,
            s.Name,
            s.Connector,
            s.EndpointUrl,
            s.HomepageUrl,
            s.Language,
            s.LicenseType,
            s.LicenseUrl,
            s.LicenseNote,
            s.LicenseVerifiedAt,
            s.LicenseVerifiedBy,
            s.UsageMode,
            s.ReliabilityTier,
            s.DefaultCategoryId,
            s.FetchIntervalMinutes,
            s.IsEnabled,
            s.DisabledReason,
            s.LastFetchedAt,
            s.LastSucceededAt,
            s.NextFetchAt,
            s.ConsecutiveFailures,
            s.LastError);
}
