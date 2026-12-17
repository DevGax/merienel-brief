using System.Text.Json;
using MerienelBrief.Application.Abstractions;
using MerienelBrief.Application.Common;
using MerienelBrief.Application.Settings;
using MerienelBrief.Domain.AI;
using MerienelBrief.Domain.Articles;
using MerienelBrief.Domain.Audit;
using MerienelBrief.Domain.Common;
using MerienelBrief.Domain.Editions;
using MerienelBrief.Domain.Settings;
using Microsoft.EntityFrameworkCore;

namespace MerienelBrief.Application.Admin;

public sealed record AdminSettingsDto(EditorialSettingsValues Values, EditorialSettingsValues Defaults, int Version, DateTimeOffset? UpdatedAt, Guid? UpdatedBy);

/// <summary>Ajustes editoriales en caliente, con concurrencia optimista por versión y auditoría con antes y después.</summary>
public sealed class AdminSettingsService(IAppDbContext db, EditorialSettingsStore store, Auditor auditor, TimeProvider clock)
{
    public async Task<AdminSettingsDto> GetAsync(CancellationToken cancellationToken)
    {
        var current = await store.GetAsync(cancellationToken);
        return new AdminSettingsDto(current.Values, store.Defaults(), current.Version, current.UpdatedAt, current.UpdatedBy);
    }

    public async Task<AdminSettingsDto> UpdateAsync(EditorialSettingsValues values, int expectedVersion, AuditActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(actor);
        var problems = values.Problems();
        if (problems.Count > 0)
        {
            throw new DomainException("invalid-settings", string.Join(" ", problems));
        }

        var before = (await store.GetAsync(cancellationToken)).Values;
        var json = JsonSerializer.Serialize(values, EditorialSettingsStore.Json);
        var now = clock.GetUtcNow();
        var row = await db.EditorialSettings.SingleOrDefaultAsync(s => s.Key == EditorialSettingsStore.Key, cancellationToken);
        if (row is null)
        {
            if (expectedVersion != 0)
            {
                throw new DomainException("settings-version-conflict", "Otra persona ha cambiado los ajustes. Recarga la página y vuelve a aplicar tus cambios.");
            }

            db.EditorialSettings.Add(EditorialSetting.Create(EditorialSettingsStore.Key, json, now, actor.UserId));
        }
        else
        {
            row.Update(json, expectedVersion, now, actor.UserId);
        }

        auditor.Record(actor, "settings.update", "editorial_settings", EditorialSettingsStore.Key, before, values);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex is DbUpdateConcurrencyException || row is null)
        {
            // Dos guardados simultáneos con la misma versión leída (o dos primeras altas): gana el primero.
            throw new DomainException("settings-version-conflict", "Otra persona ha cambiado los ajustes. Recarga la página y vuelve a aplicar tus cambios.");
        }

        store.Invalidate();
        return await GetAsync(cancellationToken);
    }
}

public sealed record AiErrorDto(DateTimeOffset At, AiOperation Operation, AiOutcome Outcome, string ErrorCode, string Model);

public sealed record AiOperationUsageDto(AiOperation Operation, int Calls, int Failures, decimal CostUsd);

/// <param name="LastCallAt">Última llamada registrada (la API no habla con el proveedor: lo deduce de <c>ai_usage_records</c>).</param>
public sealed record AiStatusDto(
    decimal SpentTodayUsd,
    decimal DailyBudgetUsd,
    decimal SpentMonthUsd,
    decimal MonthlyBudgetUsd,
    int CallsToday,
    int FailuresToday,
    int BudgetRefusalsToday,
    DateTimeOffset? LastCallAt,
    AiOutcome? LastOutcome,
    IReadOnlyList<AiOperationUsageDto> TodayByOperation,
    IReadOnlyList<AiErrorDto> RecentErrors);

public sealed record EditionSummaryDto(DateOnly EditionDate, int Number, EditionStatus Status, EditionKind Kind, int Pieces);

public sealed record AdminOverviewDto(
    DateOnly Today,
    EditionSummaryDto? Current,
    EditionSummaryDto? TodayEdition,
    EditionSummaryDto? Tomorrow,
    IReadOnlyDictionary<ArticleStatus, int> ArticlesByStatus,
    int EducationalReserve,
    int ReserveTarget,
    AiStatusDto Ai,
    IReadOnlyList<string> Alerts);

/// <summary>Resumen de la mesa de redacción y estado de la IA, con avisos calculados (nada se guarda).</summary>
public sealed class AdminOverviewService(IAppDbContext db, EditorialSettingsStore store, IEditorialCalendar calendar, TimeProvider clock)
{
    /// <summary>Colchón de piezas educativas aprobadas que se intenta mantener (CONTENT_PIPELINE §7).</summary>
    public const int ReserveTarget = 10;

    public async Task<AiStatusDto> AiStatusAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var dayStart = new DateTimeOffset(now.UtcDateTime.Date, TimeSpan.Zero);
        var monthStart = new DateTimeOffset(now.Year, now.Month, 1, 0, 0, 0, TimeSpan.Zero);
        var budget = (await store.GetAsync(cancellationToken)).Values.Budget;

        var today = await db.AiUsageRecords.AsNoTracking().Where(r => r.CreatedAt >= dayStart)
            .GroupBy(r => new { r.Operation, r.Outcome })
            .Select(g => new { g.Key.Operation, g.Key.Outcome, Calls = g.Count(), Cost = g.Sum(r => r.EstimatedCostUsd) })
            .ToListAsync(cancellationToken);
        var month = await db.AiUsageRecords.AsNoTracking().Where(r => r.CreatedAt >= monthStart).SumAsync(r => r.EstimatedCostUsd, cancellationToken);
        var last = await db.AiUsageRecords.AsNoTracking().OrderByDescending(r => r.CreatedAt).Select(r => new { r.CreatedAt, r.Outcome }).FirstOrDefaultAsync(cancellationToken);
        var errors = await db.AiUsageRecords.AsNoTracking().Where(r => r.Outcome != AiOutcome.Succeeded)
            .OrderByDescending(r => r.CreatedAt).Take(10)
            .Select(r => new AiErrorDto(r.CreatedAt, r.Operation, r.Outcome, r.ErrorCode, r.Model))
            .ToListAsync(cancellationToken);

        return new AiStatusDto(
            today.Sum(t => t.Cost), budget.DailyUsd, month, budget.MonthlyUsd,
            today.Where(t => t.Outcome != AiOutcome.BudgetExceeded).Sum(t => t.Calls),
            today.Where(t => t.Outcome is not (AiOutcome.Succeeded or AiOutcome.BudgetExceeded)).Sum(t => t.Calls),
            today.Where(t => t.Outcome == AiOutcome.BudgetExceeded).Sum(t => t.Calls),
            last?.CreatedAt, last?.Outcome,
            today.GroupBy(t => t.Operation).Select(g => new AiOperationUsageDto(
                g.Key, g.Sum(t => t.Calls), g.Where(t => t.Outcome != AiOutcome.Succeeded).Sum(t => t.Calls), g.Sum(t => t.Cost))).OrderBy(o => o.Operation).ToList(),
            errors);
    }

    public async Task<AdminOverviewDto> GetAsync(CancellationToken cancellationToken)
    {
        var today = calendar.Today();
        var editions = await db.DailyEditions.AsNoTracking()
            .Where(e => e.Status == EditionStatus.Published || e.EditionDate == today || e.EditionDate == today.AddDays(1))
            .Select(e => new { e.EditionDate, e.Number, e.Status, e.Kind, Pieces = e.Articles.Count })
            .ToListAsync(cancellationToken);
        EditionSummaryDto? Find(Func<EditionSummaryDto, bool> predicate) =>
            editions.Select(e => new EditionSummaryDto(e.EditionDate, e.Number, e.Status, e.Kind, e.Pieces)).FirstOrDefault(predicate);
        var current = Find(e => e.Status == EditionStatus.Published);
        var todayEdition = Find(e => e.EditionDate == today);
        var tomorrow = Find(e => e.EditionDate == today.AddDays(1));

        var byStatus = await db.Articles.AsNoTracking().Where(a => !a.IsSample && a.DeletedAt == null)
            .GroupBy(a => a.Status).Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, cancellationToken);
        var used = db.DailyEditions.SelectMany(e => e.Articles).Select(a => a.ArticleId);
        var reserve = await db.Articles.CountAsync(
            a => a.Status == ArticleStatus.Approved && a.Kind == ArticleKind.Explainer && !a.IsSample && a.DeletedAt == null && !used.Contains(a.Id), cancellationToken);
        var ai = await AiStatusAsync(cancellationToken);

        var alerts = new List<string>();
        if (current is null)
        {
            alerts.Add("No hay ninguna edición publicada.");
        }
        else if (current.EditionDate < today)
        {
            alerts.Add($"La edición vigente es la del {current.EditionDate:dd/MM/yyyy}: hoy no se ha publicado edición (fallback).");
        }

        if (tomorrow is null && TimeZoneInfo.ConvertTime(clock.GetUtcNow(), calendar.TimeZone).Hour >= 21)
        {
            alerts.Add("Son más de las 21:00 y la edición de mañana no está preparada.");
        }

        if (reserve < ReserveTarget)
        {
            alerts.Add($"Reserva educativa baja: {reserve} piezas aprobadas sin usar (objetivo {ReserveTarget}).");
        }

        var pending = byStatus.GetValueOrDefault(ArticleStatus.PendingReview);
        if (pending > 0)
        {
            alerts.Add($"{pending} artículo(s) esperan revisión.");
        }

        if (ai.DailyBudgetUsd > 0 && ai.SpentTodayUsd >= ai.DailyBudgetUsd * 0.8m)
        {
            alerts.Add($"Gasto de IA de hoy al {ai.SpentTodayUsd / ai.DailyBudgetUsd:P0} del presupuesto diario.");
        }

        if (ai.MonthlyBudgetUsd > 0 && ai.SpentMonthUsd >= ai.MonthlyBudgetUsd * 0.8m)
        {
            alerts.Add($"Gasto de IA del mes al {ai.SpentMonthUsd / ai.MonthlyBudgetUsd:P0} del presupuesto mensual.");
        }

        return new AdminOverviewDto(today, current, todayEdition, tomorrow, byStatus, reserve, ReserveTarget, ai, alerts);
    }
}
