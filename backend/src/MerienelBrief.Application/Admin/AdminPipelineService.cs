using System.Text.RegularExpressions;
using MerienelBrief.Application.Abstractions;
using MerienelBrief.Application.Common;
using MerienelBrief.Application.Pipeline;
using MerienelBrief.Domain.Audit;
using MerienelBrief.Domain.Common;
using MerienelBrief.Domain.Jobs;
using Microsoft.EntityFrameworkCore;

namespace MerienelBrief.Application.Admin;

public sealed record JobRunDto(
    Guid Id,
    string Kind,
    JobTrigger Trigger,
    Guid? TriggeredBy,
    string IdempotencyKey,
    JobRunStatus Status,
    DateTimeOffset StartedAt,
    DateTimeOffset? FinishedAt,
    int ItemsIn,
    int ItemsOut,
    string ErrorSummary,
    string? Details);

public sealed record JobRunPage(IReadOnlyList<JobRunDto> Items, string? NextCursor);

public sealed record TriggerResult(string JobKey, string RequestId, bool Accepted);

/// <summary>Disparo manual de jobs (auditado e idempotente) y consulta del registro de ejecuciones.</summary>
public sealed partial class AdminPipelineService(IAppDbContext db, IJobScheduler scheduler, Auditor auditor)
{
    public const int MaxPageSize = 100;

    /// <param name="requestId">Clave de idempotencia del cliente (cabecera <c>Idempotency-Key</c>); si falta se genera.</param>
    public async Task<TriggerResult> TriggerAsync(string jobKey, string? requestId, AuditActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        if (!PipelineJobs.ByKey.TryGetValue(jobKey, out var kind))
        {
            throw new NotFoundException("job-not-found", $"No existe el job «{jobKey}».");
        }

        var key = string.IsNullOrWhiteSpace(requestId) ? Guid.CreateVersion7().ToString("N") : requestId.Trim();
        if (!RequestIdFormat().IsMatch(key))
        {
            throw new DomainException("invalid-idempotency-key", "Idempotency-Key: de 8 a 64 caracteres entre letras, números, «-» y «_».");
        }

        // La misma petición ya ejecutada (o en curso) no se vuelve a encolar.
        var manualKey = PipelineJobs.ManualKey(key);
        if (await db.JobRuns.AnyAsync(r => r.Kind == kind && r.IdempotencyKey == manualKey, cancellationToken))
        {
            return new TriggerResult(jobKey, key, false);
        }

        var accepted = await scheduler.TriggerAsync(kind, key, actor.UserId ?? throw new InvalidOperationException("Disparo manual sin usuario."), cancellationToken);
        if (accepted)
        {
            auditor.Record(actor, "job.trigger", "job", jobKey, after: new { requestId = key });
            await db.SaveChangesAsync(cancellationToken);
        }

        return new TriggerResult(jobKey, key, accepted);
    }

    public async Task<JobRunPage> ListRunsAsync(string? jobKey, string? cursor, int limit, CancellationToken cancellationToken)
    {
        var size = Math.Clamp(limit, 1, MaxPageSize);
        var query = db.JobRuns.AsNoTracking();
        if (jobKey is not null)
        {
            query = PipelineJobs.ByKey.TryGetValue(jobKey, out var kind)
                ? query.Where(r => r.Kind == kind)
                : throw new NotFoundException("job-not-found", $"No existe el job «{jobKey}».");
        }

        // Cursor = id de la última ejecución vista: se sigue por las que empezaron antes.
        if (Guid.TryParse(cursor, out var after))
        {
            var startedAt = await db.JobRuns.Where(r => r.Id == after).Select(r => (DateTimeOffset?)r.StartedAt).SingleOrDefaultAsync(cancellationToken)
                ?? throw new DomainException("invalid-cursor", "El cursor no es válido.");
            query = query.Where(r => r.StartedAt < startedAt);
        }

        var runs = await query.OrderByDescending(r => r.StartedAt).Take(size + 1).ToListAsync(cancellationToken);
        var page = runs.Take(size).Select(ToDto).ToList();
        return new JobRunPage(page, runs.Count > size ? page[^1].Id.ToString() : null);
    }

    public async Task<JobRunDto> GetRunAsync(Guid id, CancellationToken cancellationToken)
    {
        var run = await db.JobRuns.AsNoTracking().SingleOrDefaultAsync(r => r.Id == id, cancellationToken)
            ?? throw new NotFoundException("run-not-found", "No existe esa ejecución.");
        return ToDto(run);
    }

    private static JobRunDto ToDto(JobRun r) =>
        new(r.Id, PipelineJobs.KeyOf(r.Kind), r.Trigger, r.TriggeredBy, r.IdempotencyKey, r.Status, r.StartedAt, r.FinishedAt, r.ItemsIn, r.ItemsOut, r.ErrorSummary, r.Details);

    [GeneratedRegex("^[A-Za-z0-9_-]{8,64}$")]
    private static partial Regex RequestIdFormat();
}
