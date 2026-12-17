using MerienelBrief.Domain.AI;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MerienelBrief.Application.AI;

/// <summary>
/// Decorador de presupuesto (AI_INTEGRATION §4): antes de cada llamada comprueba el gasto del día y del
/// mes (UTC) y las llamadas de la ejecución; después registra el consumo en <c>ai_usage_records</c>, también
/// si la llamada falla. El límite es «no empezar otra llamada»: una llamada en curso puede rebasarlo como
/// mucho en su propio coste, acotado por <c>MaxTokens</c>. Sin <paramref name="editorialSettings"/> (evaluación en vivo) usa solo la configuración.
/// </summary>
public sealed partial class BudgetGuardedAIProvider(
    IAIProvider inner,
    IAiUsageLedger ledger,
    IOptions<AiOptions> options,
    TimeProvider clock,
    ILogger<BudgetGuardedAIProvider> logger,
    Settings.EditorialSettingsStore? editorialSettings = null) : IAIProvider
{
    public string Name => inner.Name;

    public Task<AiResult<string>> GenerateJsonAsync(AiRequest request, string jsonSchema, CancellationToken cancellationToken) =>
        GuardAsync(request, () => inner.GenerateJsonAsync(request, jsonSchema, cancellationToken), cancellationToken);

    public Task<AiResult<IReadOnlyList<AiCitedBlock>>> GenerateWithCitationsAsync(AiRequest request, CancellationToken cancellationToken) =>
        GuardAsync(request, () => inner.GenerateWithCitationsAsync(request, cancellationToken), cancellationToken);

    private async Task<AiResult<T>> GuardAsync<T>(AiRequest request, Func<Task<AiResult<T>>> call, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        // Los ajustes editoriales (presupuesto cambiado por un Admin) mandan sobre la configuración.
        var settings = editorialSettings is null ? options.Value : await editorialSettings.AiAsync(cancellationToken);
        var model = settings.For(request.Operation).Model;
        var refusal = await CheckBudgetAsync(request, settings.Budget, cancellationToken);
        if (refusal is not null)
        {
            LogBudgetExceeded(logger, request.Operation, refusal);
            await RecordAsync(request, AiResult.Failure<T>(AiOutcome.BudgetExceeded, "budget_exceeded", refusal, model), 0m, cancellationToken);
            return AiResult.Failure<T>(AiOutcome.BudgetExceeded, "budget_exceeded", refusal, model);
        }

        var result = await call();
        var pricing = settings.Pricing.GetValueOrDefault(string.IsNullOrEmpty(result.Model) ? model : result.Model)
            ?? settings.Pricing.GetValueOrDefault(model);
        var cost = pricing?.Cost(result.Usage) ?? 0m;
        await RecordAsync(request, result, cost, cancellationToken);
        return result;
    }

    private async Task<string?> CheckBudgetAsync(AiRequest request, AiBudgetOptions budget, CancellationToken cancellationToken)
    {
        if (request.RunId is { } runId && await ledger.CallsInRunAsync(runId, cancellationToken) >= budget.MaxCallsPerRun)
        {
            return $"Se alcanzó el máximo de {budget.MaxCallsPerRun} llamadas por ejecución.";
        }

        var now = clock.GetUtcNow();
        var dayStart = new DateTimeOffset(now.UtcDateTime.Date, TimeSpan.Zero);
        var monthStart = new DateTimeOffset(now.Year, now.Month, 1, 0, 0, 0, TimeSpan.Zero);
        var today = await ledger.SpentSinceAsync(dayStart, cancellationToken);
        if (today >= budget.DailyUsd)
        {
            return $"Presupuesto diario agotado ({today:0.####} de {budget.DailyUsd} USD).";
        }

        var month = await ledger.SpentSinceAsync(monthStart, cancellationToken);
        if (month >= budget.MonthlyUsd)
        {
            return $"Presupuesto mensual agotado ({month:0.####} de {budget.MonthlyUsd} USD).";
        }

        if (today >= budget.DailyUsd * (decimal)budget.AlertAt || month >= budget.MonthlyUsd * (decimal)budget.AlertAt)
        {
            LogBudgetAlert(logger, today, budget.DailyUsd, month, budget.MonthlyUsd);
        }

        return null;
    }

    private Task RecordAsync<T>(AiRequest request, AiResult<T> result, decimal cost, CancellationToken cancellationToken) =>
        ledger.RecordAsync(
            AiUsageRecord.Record(
                Guid.CreateVersion7(), request.RunId, request.ArticleId, inner.Name, result.Model, request.Operation,
                result.Usage.InputTokens, result.Usage.OutputTokens, result.Usage.CacheReadTokens, result.Usage.CacheWriteTokens,
                cost, result.LatencyMs, result.Outcome, result.ErrorCode, result.StopReason, request.PromptVersion, clock.GetUtcNow()),
            cancellationToken);

    [LoggerMessage(Level = LogLevel.Warning, Message = "IA: llamada {Operation} no realizada: {Reason}")]
    private static partial void LogBudgetExceeded(ILogger logger, AiOperation operation, string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "IA: presupuesto por encima del umbral de aviso (día {Today}/{Daily} USD, mes {Month}/{Monthly} USD)")]
    private static partial void LogBudgetAlert(ILogger logger, decimal today, decimal daily, decimal month, decimal monthly);
}
