using System.Globalization;
using System.Text.Json;
using MerienelBrief.Application.Abstractions;
using MerienelBrief.Application.Common;
using MerienelBrief.Application.Pipeline;
using MerienelBrief.Application.Settings;
using MerienelBrief.Domain.Articles;
using MerienelBrief.Domain.Common;
using MerienelBrief.Domain.Editions;
using MerienelBrief.Domain.Jobs;
using MerienelBrief.Domain.Topics;
using Microsoft.EntityFrameworkCore;

namespace MerienelBrief.Application.Editions;

/// <param name="EditionId"><c>null</c> si no se creó ni tocó ninguna edición.</param>
/// <param name="Kind"><c>null</c> si no hubo piezas ni para una edición reducida (se mantiene la vigente).</param>
public sealed record PreparationResult(DateOnly EditionDate, Guid? EditionId, EditionKind? Kind, int Pieces, int TotalSeconds, int Expired, bool Changed, string Message);

internal static class EditionLock
{
    /// <summary>
    /// Toda escritura de ediciones (preparar, recomponer, publicar) se serializa con un cerrojo de transacción
    /// de PostgreSQL: dos publicaciones simultáneas no pueden pisarse y la numeración no se repite.
    /// </summary>
    public static Task AcquireAsync(IAppDbContext db, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(7400017)", cancellationToken);
}

/// <summary>
/// Prepara la edición de un día con <see cref="EditionComposer"/> (CONTENT_PIPELINE §7): la deja lista
/// (<c>Ready</c>) para que un editor la revise antes de su publicación, y guarda el porqué de la selección.
/// Los aprobados que ya no tienen sentido (efemérides pasadas, actualidad caducada) se archivan con
/// <see cref="ArticleWorkflow"/>. Sin piezas suficientes no crea nada: se mantiene la edición vigente.
/// </summary>
public sealed class EditionPreparationService(IAppDbContext db, EditorialSettingsStore settings, IEditorialCalendar calendar, TimeProvider clock)
{
    private const string ReducedNote = "Hoy publicamos una edición reducida: preferimos menos piezas a rebajar el listón.";
    private static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es-ES");
    private static readonly JsonSerializerOptions Json = EditorialSettingsStore.Json;

    /// <param name="recompose">Si ya hay una edición sin publicar para ese día: <c>true</c> la vuelve a componer, <c>false</c> la respeta (puede tenerla un editor entre manos).</param>
    public async Task<PreparationResult> PrepareAsync(DateOnly date, bool recompose, Guid? actorId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await EditionLock.AcquireAsync(db, cancellationToken);

        var existing = await db.DailyEditions.Include(e => e.Articles).SingleOrDefaultAsync(e => e.EditionDate == date, cancellationToken);
        if (existing is { Status: EditionStatus.Published or EditionStatus.Archived })
        {
            throw new DomainException("edition-already-published", $"La edición del {Format(date)} ya se publicó.");
        }

        if (existing is not null && !recompose)
        {
            return new PreparationResult(date, existing.Id, existing.Kind, existing.Articles.Count, 0, 0, false, $"Ya hay una edición preparada para el {Format(date)}: no se toca.");
        }

        var now = clock.GetUtcNow();
        var rules = (await settings.GetAsync(cancellationToken)).Values.Composition;
        var candidates = await LoadCandidatesAsync(existing?.Id, cancellationToken);
        var plan = EditionComposer.Compose(date, now, candidates.Values.Select(c => c.Candidate), rules);

        foreach (var stale in plan.Expired)
        {
            db.EditorialReviews.Add(ArticleWorkflow.Transition(
                candidates[stale.ArticleId].Article, ArticleStatus.Archived, ReviewAction.Archive, actorId, "Caducado: " + stale.Reason, now, Guid.CreateVersion7()));
        }

        if (plan.Kind is not { } kind)
        {
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return new PreparationResult(
                date, existing?.Id, null, plan.Pieces.Count, plan.TotalSeconds, plan.Expired.Count, plan.Expired.Count > 0,
                $"Solo hay {plan.Pieces.Count} pieza(s) aprobada(s) disponibles (mínimo {rules.MinReducedPieces}): no se prepara edición para el {Format(date)}"
                + (existing is null ? "." : "; la que había se deja como estaba."));
        }

        var note = kind == EditionKind.Reduced ? ReducedNote : null;
        DailyEdition edition;
        if (existing is null)
        {
            var number = (await db.DailyEditions.MaxAsync(e => (int?)e.Number, cancellationToken) ?? 0) + 1;
            edition = DailyEdition.CreateDraft(Guid.CreateVersion7(), date, number, kind, Title(date), note);
            db.DailyEditions.Add(edition);
        }
        else
        {
            edition = existing;
            edition.ResetComposition(kind, note);
            // Las piezas anteriores se borran antes de insertar las nuevas (misma clave edición + artículo).
            await db.SaveChangesAsync(cancellationToken);
        }

        foreach (var piece in plan.Pieces)
        {
            edition.AddArticle(candidates[piece.ArticleId].Article, piece.Slot);
        }

        edition.RecordRationale(JsonSerializer.Serialize(new
        {
            composedAt = now,
            automatic = true,
            rules,
            totalSeconds = plan.TotalSeconds,
            selected = plan.Pieces,
            excluded = plan.Excluded,
            expired = plan.Expired,
        }, Json));
        edition.MarkReady();
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        var label = kind == EditionKind.Reduced ? "reducida" : "completa";
        return new PreparationResult(
            date, edition.Id, kind, plan.Pieces.Count, plan.TotalSeconds, plan.Expired.Count, true,
            $"Edición {label} del {Format(date)} lista con {plan.Pieces.Count} piezas ({plan.TotalSeconds / 60.0:0.#} min).");
    }

    public static string Title(DateOnly date) => "Edición del " + Format(date);

    public static string Format(DateOnly date) => date.ToString("d 'de' MMMM 'de' yyyy", Spanish);

    /// <summary>
    /// Aprobados que no están en ninguna otra edición, con su fecha de aprobación y, si son efemérides, la
    /// fecha que conmemoran (el aniversario para el que se escribieron).
    /// </summary>
    private async Task<Dictionary<Guid, (Article Article, EditionCandidate Candidate)>> LoadCandidatesAsync(Guid? editionId, CancellationToken cancellationToken)
    {
        var inOtherEditions = db.DailyEditions.Where(e => e.Id != editionId).SelectMany(e => e.Articles).Select(a => a.ArticleId);
        var articles = await db.Articles
            .Include(a => a.Sources)
            .Include(a => a.Claims)
            .Where(a => a.Status == ArticleStatus.Approved && !a.IsSample && a.DeletedAt == null && !inOtherEditions.Contains(a.Id))
            .ToListAsync(cancellationToken);
        var ids = articles.Select(a => a.Id).ToList();
        var approvedAt = await db.EditorialReviews
            .Where(r => ids.Contains(r.ArticleId) && r.ToStatus == ArticleStatus.Approved)
            .GroupBy(r => r.ArticleId)
            .Select(g => new { g.Key, At = g.Max(r => r.CreatedAt) })
            .ToDictionaryAsync(x => x.Key, x => x.At, cancellationToken);
        var topicIds = articles.Where(a => a.TopicId != null).Select(a => a.TopicId!.Value).ToList();
        var ephemerides = await db.TopicBacklog
            .Where(t => topicIds.Contains(t.Id) && t.Origin == TopicOrigin.Ephemeris)
            .ToDictionaryAsync(t => t.Id, cancellationToken);

        return articles.ToDictionary(a => a.Id, a =>
        {
            var anniversary = a.TopicId is { } topicId && ephemerides.TryGetValue(topicId, out var topic)
                ? topic.NextAnniversary(DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(a.CreatedAt, calendar.TimeZone).DateTime))
                : null;
            return (a, new EditionCandidate(
                a.Id, a.Headline, a.Kind, a.CategoryId, a.ReadingTimeSeconds, a.QualityScore, approvedAt.GetValueOrDefault(a.Id, a.UpdatedAt), anniversary));
        });
    }
}

public enum PublishOutcome
{
    Published,
    AlreadyPublished,
}

/// <summary>Pasos programados: preparar la edición de mañana (21:00) y publicar la de hoy (00:00), en hora editorial.</summary>
public sealed class EditionScheduleService(IAppDbContext db, EditionPreparationService preparation, EditionPublisher publisher, IEditorialCalendar calendar)
{
    private static readonly JsonSerializerOptions Json = EditorialSettingsStore.Json;

    public async Task<StepResult> PrepareNextAsync(CancellationToken cancellationToken)
    {
        var result = await preparation.PrepareAsync(calendar.Today().AddDays(1), recompose: false, actorId: null, cancellationToken);
        var status = result.Kind is null && result.EditionId is null ? JobRunStatus.Skipped : JobRunStatus.Succeeded;
        return new StepResult(status, result.Pieces, result.Changed && result.Kind is not null ? 1 : 0, status == JobRunStatus.Skipped ? result.Message : null, JsonSerializer.Serialize(result, Json));
    }

    /// <summary>
    /// Publica la edición lista de hoy. Si a medianoche no hay ninguna (falló la preparación de las 21:00),
    /// intenta prepararla en el momento; si tampoco hay contenido, se mantiene la vigente (fallback).
    /// </summary>
    public async Task<StepResult> PublishTodayAsync(CancellationToken cancellationToken)
    {
        var today = calendar.Today();
        var edition = await db.DailyEditions.AsNoTracking().SingleOrDefaultAsync(e => e.EditionDate == today, cancellationToken);
        PreparationResult? prepared = null;
        if (edition is null)
        {
            prepared = await preparation.PrepareAsync(today, recompose: false, actorId: null, cancellationToken);
            edition = await db.DailyEditions.AsNoTracking().SingleOrDefaultAsync(e => e.EditionDate == today, cancellationToken);
        }

        if (edition is { Status: EditionStatus.Published })
        {
            return new StepResult(JobRunStatus.Skipped, 1, 0, null, JsonSerializer.Serialize(new { date = today, message = "La edición de hoy ya estaba publicada." }, Json));
        }

        if (edition is { Status: EditionStatus.Ready })
        {
            var outcome = await publisher.PublishAsync(edition.Id, null, "Publicación programada", cancellationToken);
            return new StepResult(JobRunStatus.Succeeded, 1, outcome == PublishOutcome.Published ? 1 : 0, null, JsonSerializer.Serialize(new { date = today, editionId = edition.Id, outcome, prepared }, Json));
        }

        var current = await db.DailyEditions.AsNoTracking()
            .Where(e => e.Status == EditionStatus.Published)
            .Select(e => (DateOnly?)e.EditionDate)
            .SingleOrDefaultAsync(cancellationToken);
        var reason = edition is null ? prepared?.Message ?? "No hay edición para hoy." : "La edición de hoy está en borrador.";
        var fallback = current is { } date
            ? $"Fallback: se mantiene la edición del {EditionPreparationService.Format(date)}. {reason}"
            : $"Fallback: no hay ninguna edición publicada. {reason}";
        return new StepResult(JobRunStatus.Skipped, 0, 0, fallback, JsonSerializer.Serialize(new { date = today, fallback = true, current, prepared }, Json));
    }
}
