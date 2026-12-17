using System.Collections.Concurrent;
using MerienelBrief.Application.AI;
using MerienelBrief.Domain.AI;
using MerienelBrief.Infrastructure.AI;

namespace MerienelBrief.Api.IntegrationTests.Infrastructure;

/// <summary>
/// Proveedor de IA determinista para las pruebas: las respuestas por defecto son las del
/// <see cref="ScriptedAIProvider"/> de producción (desarrollo y E2E), y además permite forzar fallos o
/// salidas concretas por operación y registra las peticiones. Pasa por el mismo decorador de presupuesto
/// que el real, así que también deja <c>ai_usage_records</c> (con un consumo simulado para medir el coste).
/// </summary>
public sealed class FakeAIProvider : IAIProvider
{
    public const string Model = "claude-opus-5-5";

    private static readonly AiUsage SimulatedUsage = new(1_000, 500, 0, 0);

    private readonly ScriptedAIProvider _scripted = new();
    private readonly ConcurrentDictionary<AiOperation, ConcurrentQueue<Func<AiRequest, object>>> _queued = new();

    public ConcurrentQueue<AiRequest> Calls { get; } = new();

    public string Name => "Fake";

    /// <summary>Relevancia y aptitud que devuelve el triaje por defecto.</summary>
    public double TriageRelevance { get => _scripted.TriageRelevance; set => _scripted.TriageRelevance = value; }

    public bool TriageSensitive { get => _scripted.TriageSensitive; set => _scripted.TriageSensitive = value; }

    /// <summary>Veredicto de la verificación para cada afirmación.</summary>
    public string Verdict { get => _scripted.Verdict; set => _scripted.Verdict = value; }

    public void Reset()
    {
        _queued.Clear();
        Calls.Clear();
        _scripted.Reset();
    }

    /// <summary>Las próximas llamadas de <paramref name="operation"/> fallan con <paramref name="outcome"/>.</summary>
    public void FailNext(AiOperation operation, AiOutcome outcome, int times = 1)
    {
        for (var i = 0; i < times; i++)
        {
            Enqueue(operation, _ => outcome);
        }
    }

    /// <summary>La próxima llamada devuelve este JSON tal cual (para probar la validación).</summary>
    public void RespondNext(AiOperation operation, string json) => Enqueue(operation, _ => json);

    public async Task<AiResult<string>> GenerateJsonAsync(AiRequest request, string jsonSchema, CancellationToken cancellationToken)
    {
        Calls.Enqueue(request);
        if (Next(request) is { } queued)
        {
            return queued is AiOutcome outcome ? Failed<string>(outcome) : Ok((string)queued);
        }

        return Simulated(await _scripted.GenerateJsonAsync(request, jsonSchema, cancellationToken));
    }

    public async Task<AiResult<IReadOnlyList<AiCitedBlock>>> GenerateWithCitationsAsync(AiRequest request, CancellationToken cancellationToken)
    {
        Calls.Enqueue(request);
        if (Next(request) is AiOutcome outcome)
        {
            return Failed<IReadOnlyList<AiCitedBlock>>(outcome);
        }

        return Simulated(await _scripted.GenerateWithCitationsAsync(request, cancellationToken));
    }

    private object? Next(AiRequest request) =>
        _queued.TryGetValue(request.Operation, out var queue) && queue.TryDequeue(out var next) ? next(request) : null;

    private void Enqueue(AiOperation operation, Func<AiRequest, object> response) =>
        _queued.GetOrAdd(operation, _ => new ConcurrentQueue<Func<AiRequest, object>>()).Enqueue(response);

    private static AiResult<T> Simulated<T>(AiResult<T> result) => result with { Model = Model, Usage = SimulatedUsage };

    private static AiResult<T> Ok<T>(T value) =>
        new(value, AiOutcome.Succeeded, Model, "end_turn", SimulatedUsage, 5, string.Empty, string.Empty);

    private static AiResult<T> Failed<T>(AiOutcome outcome) =>
        new(default, outcome, Model, outcome == AiOutcome.Refused ? "refusal" : string.Empty,
            outcome is AiOutcome.Refused or AiOutcome.Truncated ? new AiUsage(1_000, 50, 0, 0) : AiUsage.None,
            5, outcome.ToString(), $"Fallo simulado: {outcome}");
}
