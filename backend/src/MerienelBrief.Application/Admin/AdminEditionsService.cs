using System.Globalization;
using System.Text.Json;
using MerienelBrief.Application.Abstractions;
using MerienelBrief.Application.Common;
using MerienelBrief.Application.Editions;
using MerienelBrief.Application.Settings;
using MerienelBrief.Domain.Articles;
using MerienelBrief.Domain.Audit;
using MerienelBrief.Domain.Common;
using MerienelBrief.Domain.Editions;
using Microsoft.EntityFrameworkCore;

namespace MerienelBrief.Application.Admin;

public sealed record AdminEditionListItem(Guid Id, DateOnly EditionDate, int Number, EditionStatus Status, EditionKind Kind, string Title, int Pieces, int TotalSeconds, DateTimeOffset? PublishedAt);

public sealed record AdminEditionPage(IReadOnlyList<AdminEditionListItem> Items, string? NextCursor);

public sealed record AdminEditionPiece(Guid ArticleId, int Position, EditionSlot Slot, string Headline, ArticleKind Kind, string Category, int ReadingTimeSeconds, ArticleStatus Status);

public sealed record AdminEditionCandidate(Guid ArticleId, string Headline, ArticleKind Kind, string Category, int ReadingTimeSeconds, decimal? QualityScore);

/// <param name="Edition"><c>null</c> si aún no hay edición para ese día.</param>
/// <param name="Available">Aprobados que no están en ninguna edición: con ellos se compone a mano.</param>
public sealed record AdminEditionDetail(
    DateOnly EditionDate,
    AdminEditionListItem? Edition,
    string? EditorNote,
    IReadOnlyList<AdminEditionPiece> Pieces,
    JsonElement? Rationale,
    IReadOnlyList<AdminEditionCandidate> Available,
    bool CanPrepare,
    bool CanPublish,
    CompositionRules Rules);

public sealed record EditionPieceCommand(Guid ArticleId, EditionSlot Slot);

public sealed record AdminPreparationDto(PreparationResult Result, AdminEditionDetail Detail);

public sealed record AdminPublishResult(bool Published, bool AlreadyPublished, AdminEditionDetail Detail);

/// <summary>
/// Ediciones desde la mesa de redacción: preparar (composición automática explicada), componer a mano y
/// publicar. Publicar solo se puede la edición de hoy, y una edición reducida exige confirmación expresa.
/// </summary>
public sealed class AdminEditionsService(
    IAppDbContext db,
    EditionPreparationService preparation,
    EditionPublisher publisher,
    EditorialSettingsStore settings,
    IEditorialCalendar calendar,
    Auditor auditor)
{
    public const int MaxPageSize = 60;

    public async Task<AdminEditionPage> ListAsync(string? cursor, int limit, CancellationToken cancellationToken)
    {
        var size = Math.Clamp(limit, 1, MaxPageSize);
        var query = db.DailyEditions.AsNoTracking();
        if (cursor is not null)
        {
            query = DateOnly.TryParseExact(cursor, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var before)
                ? query.Where(e => e.EditionDate < before)
                : throw new DomainException("invalid-cursor", "El cursor no es válido.");
        }

        var editions = await query.OrderByDescending(e => e.EditionDate).Take(size + 1)
            .Select(e => new
            {
                e.Id, e.EditionDate, e.Number, e.Status, e.Kind, e.Title, e.PublishedAt,
                Pieces = e.Articles.Count,
                Seconds = db.Articles.Where(a => e.Articles.Select(x => x.ArticleId).Contains(a.Id)).Sum(a => a.ReadingTimeSeconds),
            })
            .ToListAsync(cancellationToken);
        var items = editions.Take(size).Select(e => new AdminEditionListItem(e.Id, e.EditionDate, e.Number, e.Status, e.Kind, e.Title, e.Pieces, e.Seconds, e.PublishedAt)).ToList();
        return new AdminEditionPage(items, editions.Count > size ? items[^1].EditionDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : null);
    }

    public async Task<AdminEditionDetail> GetAsync(DateOnly date, CancellationToken cancellationToken)
    {
        var edition = await db.DailyEditions.AsNoTracking().Include(e => e.Articles).SingleOrDefaultAsync(e => e.EditionDate == date, cancellationToken);
        var categories = await db.Categories.AsNoTracking().ToDictionaryAsync(c => c.Id, c => c.Name, cancellationToken);
        var pieceIds = edition?.Articles.Select(a => a.ArticleId).ToList() ?? [];
        var articles = await db.Articles.AsNoTracking().Where(a => pieceIds.Contains(a.Id)).ToDictionaryAsync(a => a.Id, cancellationToken);
        var pieces = (edition?.Articles ?? []).OrderBy(a => a.Position).Select(p =>
        {
            var a = articles[p.ArticleId];
            return new AdminEditionPiece(a.Id, p.Position, p.Slot, a.Headline, a.Kind, categories.GetValueOrDefault(a.CategoryId, "—"), a.ReadingTimeSeconds, a.Status);
        }).ToList();

        var used = db.DailyEditions.SelectMany(e => e.Articles).Select(a => a.ArticleId);
        var available = await db.Articles.AsNoTracking()
            .Where(a => a.Status == ArticleStatus.Approved && !a.IsSample && a.DeletedAt == null && !used.Contains(a.Id))
            .OrderByDescending(a => a.QualityScore).ThenBy(a => a.UpdatedAt)
            .Select(a => new { a.Id, a.Headline, a.Kind, a.CategoryId, a.ReadingTimeSeconds, a.QualityScore })
            .ToListAsync(cancellationToken);

        var today = calendar.Today();
        var open = edition is null || edition.Status is EditionStatus.Draft or EditionStatus.Ready;
        return new AdminEditionDetail(
            date,
            edition is null ? null : new AdminEditionListItem(edition.Id, edition.EditionDate, edition.Number, edition.Status, edition.Kind, edition.Title, pieces.Count, pieces.Sum(p => p.ReadingTimeSeconds), edition.PublishedAt),
            edition?.EditorNote,
            pieces,
            edition?.SelectionRationale is { } json ? JsonDocument.Parse(json).RootElement.Clone() : null,
            available.Select(a => new AdminEditionCandidate(a.Id, a.Headline, a.Kind, categories.GetValueOrDefault(a.CategoryId, "—"), a.ReadingTimeSeconds, a.QualityScore)).ToList(),
            CanPrepare: open && date >= today,
            CanPublish: edition is { Status: EditionStatus.Ready } && date == today,
            (await settings.GetAsync(cancellationToken)).Values.Composition);
    }

    public async Task<AdminPreparationDto> PrepareAsync(DateOnly date, AuditActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        EnsureNotPast(date);
        var result = await preparation.PrepareAsync(date, recompose: true, actor.UserId, cancellationToken);
        auditor.Record(actor, "edition.prepare", "edition", date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), after: result);
        await db.SaveChangesAsync(cancellationToken);
        return new AdminPreparationDto(result, await GetAsync(date, cancellationToken));
    }

    /// <summary>Composición manual: el editor elige las piezas y su orden. Debe haber una única pieza principal.</summary>
    public async Task<AdminEditionDetail> ComposeAsync(DateOnly date, IReadOnlyList<EditionPieceCommand> pieces, string? editorNote, AuditActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pieces);
        ArgumentNullException.ThrowIfNull(actor);
        EnsureNotPast(date);
        if (pieces.Count(p => p.Slot == EditionSlot.Lead) != 1 || pieces[0].Slot != EditionSlot.Lead)
        {
            throw new DomainException("invalid-composition", "La primera pieza es la principal, y solo hay una.");
        }

        var rules = (await settings.GetAsync(cancellationToken)).Values.Composition;
        if (pieces.Count < rules.MinReducedPieces || pieces.Count > CompositionRules.AbsoluteMaxPieces)
        {
            throw new DomainException("invalid-composition", $"Una edición lleva de {rules.MinReducedPieces} a {CompositionRules.AbsoluteMaxPieces} piezas.");
        }

        var kind = pieces.Count >= rules.MinPieces ? EditionKind.Full : EditionKind.Reduced;
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(7400017)", cancellationToken);

        var edition = await db.DailyEditions.Include(e => e.Articles).SingleOrDefaultAsync(e => e.EditionDate == date, cancellationToken);
        var before = edition?.Articles.OrderBy(a => a.Position).Select(a => new { a.ArticleId, a.Slot }).ToList();
        var ids = pieces.Select(p => p.ArticleId).ToList();
        var inOther = await db.DailyEditions.Where(e => e.EditionDate != date).SelectMany(e => e.Articles).AnyAsync(a => ids.Contains(a.ArticleId), cancellationToken);
        if (inOther)
        {
            throw new DomainException("article-in-other-edition", "Alguna pieza ya está en otra edición.");
        }

        var articles = await db.Articles.Where(a => ids.Contains(a.Id)).ToDictionaryAsync(a => a.Id, cancellationToken);
        if (articles.Count != ids.Distinct().Count())
        {
            throw new NotFoundException("article-not-found", "Alguna de las piezas no existe.");
        }

        var note = string.IsNullOrWhiteSpace(editorNote) && kind == EditionKind.Reduced
            ? "Hoy publicamos una edición reducida: preferimos menos piezas a rebajar el listón."
            : editorNote;
        if (edition is null)
        {
            var number = (await db.DailyEditions.MaxAsync(e => (int?)e.Number, cancellationToken) ?? 0) + 1;
            edition = DailyEdition.CreateDraft(Guid.CreateVersion7(), date, number, kind, EditionPreparationService.Title(date), note);
            db.DailyEditions.Add(edition);
        }
        else
        {
            edition.ResetComposition(kind, note);
            await db.SaveChangesAsync(cancellationToken);
        }

        foreach (var piece in pieces)
        {
            edition.AddArticle(articles[piece.ArticleId], piece.Slot);
        }

        edition.RecordRationale(JsonSerializer.Serialize(new { automatic = false, composedBy = actor.UserId, pieces }, EditorialSettingsStore.Json));
        edition.MarkReady();
        auditor.Record(actor, "edition.compose", "edition", date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), before, new { kind, pieces, note });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return await GetAsync(date, cancellationToken);
    }

    public async Task<AdminPublishResult> PublishAsync(DateOnly date, bool confirmReduced, AuditActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        if (date != calendar.Today())
        {
            throw new DomainException("edition-not-today", "Solo se publica la edición de hoy; la de mañana se publica sola a las 00:00.");
        }

        var edition = await db.DailyEditions.AsNoTracking().SingleOrDefaultAsync(e => e.EditionDate == date, cancellationToken)
            ?? throw new NotFoundException("edition-not-found", "No hay edición para ese día: prepárala primero.");
        if (edition.Status == EditionStatus.Published)
        {
            return new AdminPublishResult(false, true, await GetAsync(date, cancellationToken));
        }

        if (edition.Status != EditionStatus.Ready)
        {
            throw new DomainException("edition-not-ready", "La edición no está lista.");
        }

        if (edition.Kind == EditionKind.Reduced && !confirmReduced)
        {
            throw new DomainException("reduced-confirmation-required", "Es una edición reducida: confirma que quieres publicarla así.");
        }

        var outcome = await publisher.PublishAsync(edition.Id, actor.UserId, "Publicada desde la mesa de redacción", cancellationToken);
        if (outcome == PublishOutcome.Published)
        {
            auditor.Record(actor, "edition.publish", "edition", date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), after: new { edition.Id, edition.Kind, confirmReduced });
            await db.SaveChangesAsync(cancellationToken);
        }

        return new AdminPublishResult(outcome == PublishOutcome.Published, outcome == PublishOutcome.AlreadyPublished, await GetAsync(date, cancellationToken));
    }

    private void EnsureNotPast(DateOnly date)
    {
        if (date < calendar.Today())
        {
            throw new DomainException("edition-in-past", "No se preparan ediciones de días pasados.");
        }
    }
}
