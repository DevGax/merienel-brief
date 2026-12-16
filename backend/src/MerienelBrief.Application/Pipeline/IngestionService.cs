using System.Text.Json;
using MerienelBrief.Application.Abstractions;
using MerienelBrief.Application.Common;
using MerienelBrief.Domain.Audit;
using MerienelBrief.Domain.Common;
using MerienelBrief.Domain.Sources;
using MerienelBrief.Domain.Topics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MerienelBrief.Application.Pipeline;

/// <summary>
/// Lee las fuentes habilitadas que tocan (CONTENT_PIPELINE §2.3): una a una, respetando su intervalo,
/// con retroceso exponencial y deshabilitación automática tras fallos seguidos (auditada). Deduplica
/// por identificador externo y por URL canónica. Las efemérides alimentan además <c>topic_backlog</c>.
/// </summary>
public sealed partial class IngestionService(
    IAppDbContext db,
    ISourceConnector connector,
    IEditorialCalendar calendar,
    Auditor auditor,
    TimeProvider clock,
    IOptions<PipelineOptions> options,
    ILogger<IngestionService> logger)
{
    public async Task<StepResult> IngestDueSourcesAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var due = await db.ContentSources
            .Where(s => s.IsEnabled && (s.NextFetchAt == null || s.NextFetchAt <= now))
            .OrderBy(s => s.NextFetchAt)
            .Select(s => s.Id)
            .ToListAsync(cancellationToken);

        var reports = new List<SourceReport>();
        foreach (var id in due)
        {
            // Cada fuente se carga y se guarda por separado: el fallo de una no arrastra a las demás.
            db.ChangeTracker.Clear();
            var source = await db.ContentSources.SingleAsync(s => s.Id == id, cancellationToken);
            reports.Add(await IngestAsync(source, cancellationToken));
        }

        return StepResult.From(reports);
    }

    private async Task<SourceReport> IngestAsync(ContentSource source, CancellationToken cancellationToken)
    {
        var seen = 0;
        var added = 0;
        var topics = 0;
        string? etag = null;
        string? lastModified = null;
        try
        {
            foreach (var date in DatesFor(source))
            {
                var result = await connector.FetchAsync(source, date, cancellationToken);
                (etag, lastModified) = (result.ETag, result.LastModified);
                if (result.NotModified)
                {
                    continue;
                }

                var entries = result.Entries.Take(options.Value.MaxItemsPerFetch).ToList();
                seen += entries.Count;
                var (items, newTopics) = await StoreAsync(source, entries, cancellationToken);
                added += items;
                topics += newTopics;
            }
        }
        catch (SourceFetchException ex)
        {
            return await RecordFailureAsync(source, ex.Message, cancellationToken);
        }

        source.RecordSuccess(clock.GetUtcNow(), etag, lastModified);
        await db.SaveChangesAsync(cancellationToken);
        LogIngested(logger, source.Name, seen, added, topics);
        return new SourceReport(source.Id, source.Name, true, seen, added, topics, null);
    }

    /// <summary>Un feed se lee una vez; las efemérides, para cada día pendiente desde hoy hasta el horizonte.</summary>
    private IEnumerable<DateOnly> DatesFor(ContentSource source)
    {
        var today = calendar.Today();
        if (!source.Connector.IsEphemeris())
        {
            return [today];
        }

        return Enumerable.Range(0, options.Value.EphemerisLookaheadDays + 1).Select(today.AddDays);
    }

    private async Task<(int Items, int Topics)> StoreAsync(ContentSource source, List<FetchedEntry> entries, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var candidates = new List<(SourceItem Item, FetchedEntry Entry)>();
        foreach (var entry in entries)
        {
            try
            {
                var item = SourceItem.Create(Guid.CreateVersion7(), source, entry.ExternalId, entry.Url, entry.Title, entry.Excerpt, entry.Author, entry.PublishedAt, entry.Metadata, now);
                candidates.Add((item, entry));
            }
            catch (DomainException ex)
            {
                LogEntrySkipped(logger, source.Name, ex.Code);
            }
        }

        // Duplicados dentro del propio lote y frente a lo ya guardado (de esta u otra fuente, por URL).
        candidates = candidates.DistinctBy(c => c.Item.ExternalId, StringComparer.Ordinal).ToList();
        if (source.Connector == SourceConnector.Feed)
        {
            candidates = candidates.DistinctBy(c => c.Item.CanonicalUrl, StringComparer.Ordinal).ToList();
        }

        var ids = candidates.Select(c => c.Item.ExternalId).ToList();
        var urls = candidates.Select(c => c.Item.CanonicalUrl).ToList();
        var knownIds = await db.SourceItems
            .Where(i => i.SourceId == source.Id && ids.Contains(i.ExternalId))
            .Select(i => i.ExternalId)
            .ToListAsync(cancellationToken);
        // Una noticia con la misma URL ya leída de cualquier fuente es la misma noticia. Las efemérides
        // comparten páginas de referencia legítimamente: se distinguen solo por su identificador.
        var knownUrls = source.Connector == SourceConnector.Feed
            ? await db.SourceItems
                .Where(i => urls.Contains(i.CanonicalUrl))
                .Select(i => i.CanonicalUrl)
                .ToListAsync(cancellationToken)
            : [];
        var fresh = candidates
            .Where(c => !knownIds.Contains(c.Item.ExternalId, StringComparer.Ordinal) && !knownUrls.Contains(c.Item.CanonicalUrl, StringComparer.Ordinal))
            .ToList();

        db.SourceItems.AddRange(fresh.Select(c => c.Item));
        var topics = await ProposeEphemeridesAsync(source, fresh, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        return (fresh.Count, topics);
    }

    private async Task<int> ProposeEphemeridesAsync(ContentSource source, List<(SourceItem Item, FetchedEntry Entry)> fresh, CancellationToken cancellationToken)
    {
        var proposals = new List<TopicBacklogItem>();
        foreach (var (item, entry) in fresh)
        {
            if (entry.Ephemeris is not { } fact)
            {
                continue;
            }

            try
            {
                proposals.Add(TopicBacklogItem.ProposeEphemeris(
                    Guid.CreateVersion7(), item.Title, fact.Month, fact.Day, fact.Year, fact.ReferenceUrls, source.DefaultCategoryId, item.Id));
            }
            catch (DomainException ex)
            {
                LogEntrySkipped(logger, source.Name, ex.Code);
            }
        }

        proposals = proposals.DistinctBy(p => p.TopicFingerprint, StringComparer.Ordinal).ToList();
        var fingerprints = proposals.Select(p => p.TopicFingerprint).ToList();
        var known = await db.TopicBacklog
            .Where(t => fingerprints.Contains(t.TopicFingerprint))
            .Select(t => t.TopicFingerprint)
            .ToListAsync(cancellationToken);
        var newTopics = proposals.Where(p => !known.Contains(p.TopicFingerprint, StringComparer.Ordinal)).ToList();
        db.TopicBacklog.AddRange(newTopics);
        return newTopics.Count;
    }

    private async Task<SourceReport> RecordFailureAsync(ContentSource source, string error, CancellationToken cancellationToken)
    {
        // Se descarta lo pendiente de esta lectura; cada lote ya guardado (un día de efemérides) es completo.
        db.ChangeTracker.Clear();
        var tracked = await db.ContentSources.SingleAsync(s => s.Id == source.Id, cancellationToken);
        var failures = tracked.ConsecutiveFailures;
        var disabled = tracked.RecordFailure(clock.GetUtcNow(), error);
        if (disabled)
        {
            auditor.Record(
                AuditActor.System,
                "source.auto-disabled",
                "content_source",
                tracked.Id.ToString(),
                new { isEnabled = true, consecutiveFailures = failures },
                new { isEnabled = false, tracked.ConsecutiveFailures, tracked.DisabledReason });
        }

        await db.SaveChangesAsync(cancellationToken);
        LogFetchFailed(logger, tracked.Name, tracked.ConsecutiveFailures, disabled, error);
        return new SourceReport(tracked.Id, tracked.Name, false, 0, 0, 0, tracked.LastError);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Ingesta de {Source}: {Seen} entradas leídas, {Added} nuevas, {Topics} temas propuestos")]
    private static partial void LogIngested(ILogger logger, string source, int seen, int added, int topics);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Entrada descartada de {Source}: {Reason}")]
    private static partial void LogEntrySkipped(ILogger logger, string source, string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Fallo al leer {Source} ({Failures} seguidos; deshabilitada: {Disabled}): {Error}")]
    private static partial void LogFetchFailed(ILogger logger, string source, int failures, bool disabled, string error);
}

public sealed record SourceReport(Guid SourceId, string Source, bool Succeeded, int Seen, int Added, int Topics, string? Error);

/// <summary>Resultado de un paso del pipeline, para cerrar su ejecución en <c>content_generation_runs</c>.</summary>
public sealed record StepResult(Domain.Jobs.JobRunStatus Status, int ItemsIn, int ItemsOut, string? ErrorSummary, string? Details)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static StepResult From(IReadOnlyList<SourceReport> reports)
    {
        var failed = reports.Where(r => !r.Succeeded).ToList();
        var status = failed.Count == 0
            ? Domain.Jobs.JobRunStatus.Succeeded
            : failed.Count == reports.Count ? Domain.Jobs.JobRunStatus.Failed : Domain.Jobs.JobRunStatus.PartiallySucceeded;
        var errors = failed.Count == 0 ? null : string.Join(" · ", failed.Select(f => $"{f.Source}: {f.Error}"));
        return new StepResult(status, reports.Sum(r => r.Seen), reports.Sum(r => r.Added), errors, JsonSerializer.Serialize(new { sources = reports }, Json));
    }

    public static StepResult Done(int itemsIn, int itemsOut, object details) =>
        new(Domain.Jobs.JobRunStatus.Succeeded, itemsIn, itemsOut, null, JsonSerializer.Serialize(details, Json));
}
