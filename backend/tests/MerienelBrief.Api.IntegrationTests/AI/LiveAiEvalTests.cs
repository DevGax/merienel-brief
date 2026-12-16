using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using MerienelBrief.Application.AI;
using MerienelBrief.Domain.AI;
using MerienelBrief.Domain.Articles;
using MerienelBrief.Domain.Quality;
using MerienelBrief.Infrastructure.AI;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace MerienelBrief.Api.IntegrationTests.AI;

/// <summary>
/// Evaluación con la API real de Anthropic sobre el conjunto fijo de <c>AI/EvalSet/cases.json</c>: hechos →
/// redacción → verificación con citas, con las mismas reglas que el pipeline más comprobaciones de
/// alucinación (cifras que no están en los documentos) y de copia literal. Cuesta dinero: solo corre con
/// <c>MERIENEL_LIVE_AI=1</c> y credenciales (<c>ANTHROPIC_API_KEY</c> o <c>ant auth login</c>); CI no la ejecuta.
/// El gasto se limita con el mismo decorador de presupuesto que producción (<c>MERIENEL_LIVE_AI_BUDGET_USD</c>, 1 USD por defecto).
/// </summary>
public sealed partial class LiveAiEvalTests
{
    private static readonly bool Enabled = Environment.GetEnvironmentVariable("MERIENEL_LIVE_AI") == "1";

    private static readonly decimal BudgetUsd = decimal.TryParse(
        Environment.GetEnvironmentVariable("MERIENEL_LIVE_AI_BUDGET_USD"), NumberStyles.Number, CultureInfo.InvariantCulture, out var b) ? b : 1m;

    private static readonly Lazy<EvalSet> Set = new(() => JsonSerializer.Deserialize<EvalSet>(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "AI", "EvalSet", "cases.json")), AiSchemas.Json)!);

    private static readonly LiveLedger Ledger = new();

    public static TheoryData<string> Cases() => new(Set.Value.Cases.Select(c => c.Id));

    [Fact]
    public void The_evaluation_set_is_well_formed()
    {
        Assert.NotEmpty(Set.Value.Cases);
        Assert.All(Set.Value.Cases, c =>
        {
            Assert.NotEmpty(c.Documents);
            Assert.All(c.Documents, d => Assert.True(d.Text.Length is > 200 and < 4000));
        });
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task Generation_on_the_evaluation_set_passes_the_quality_gates(string id)
    {
        Assert.SkipUnless(Enabled, "Prueba con la API real (de pago): define MERIENEL_LIVE_AI=1.");
        var ct = TestContext.Current.CancellationToken;
        var evalCase = Set.Value.Cases.Single(c => c.Id == id);
        var ai = Provider();
        var docs = evalCase.Documents.Select((d, i) => new AiDocument($"d{i + 1}", d.Title, d.Text)).ToList();
        var keys = docs.Select(d => d.Key).ToList();

        var facts = await AiCalls.StructuredAsync<FactsOutput>(ai,
            new AiRequest(AiOperation.ExtractFacts, PromptLibrary.Facts.Version, PromptLibrary.Facts.Text, $"{evalCase.Brief}\nExtrae los hechos de estos documentos.", docs, null),
            AiSchemas.Facts, f => AiOutputRules.Facts(f, keys), ct);
        Assert.True(facts.Succeeded, $"hechos: {facts.Outcome} {facts.ErrorMessage}");

        var numbered = string.Join("\n", facts.Value!.Facts.Select((f, i) => $"{i + 1}. [{f.Importance}] {f.Text}"));
        var draft = await AiCalls.StructuredAsync<DraftOutput>(ai,
            new AiRequest(AiOperation.Draft, PromptLibrary.Draft.Version, PromptLibrary.Draft.Text,
                $"{evalCase.Brief}\nSección: {evalCase.Category}.\n\nHechos verificados (usa solo estos):\n{numbered}", docs, null),
            AiSchemas.Draft, AiOutputRules.Draft, ct);
        Assert.True(draft.Succeeded, $"redacción: {draft.Outcome} {draft.ErrorMessage}");

        var claims = facts.Value.Facts;
        var verify = await ai.GenerateWithCitationsAsync(
            new AiRequest(AiOperation.VerifyClaims, PromptLibrary.Verify.Version, PromptLibrary.Verify.Text,
                $"Afirmaciones a verificar:\n{string.Join("\n", claims.Select((c, i) => $"[C{i + 1}] {c.Text}"))}", docs, null),
            ct);
        Assert.True(verify.Succeeded, $"verificación: {verify.Outcome} {verify.ErrorMessage}");
        var checks = AiCalls.ParseVerification(verify.Value!, claims.Count);

        var d = draft.Value!;
        var output = TestContext.Current.TestOutputHelper;
        output?.WriteLine($"[{id}] {d.Headline}\n{d.Summary}\n");
        output?.WriteLine(string.Join("\n", claims.Select((c, i) => $"C{i + 1} {c.Importance} → {(checks.TryGetValue(i + 1, out var k) ? $"{k.Support} ({k.Citations.Count} citas)" : "sin veredicto")}: {c.Text}")));

        // Afirmaciones clave respaldadas por pasajes que existen literalmente en el documento citado.
        for (var i = 0; i < claims.Count; i++)
        {
            if (claims[i].Importance != ClaimImportance.Key)
            {
                continue;
            }

            Assert.True(checks.TryGetValue(i + 1, out var check), $"C{i + 1} sin veredicto");
            Assert.True(check.Support is ClaimSupport.Supported or ClaimSupport.Partial, $"C{i + 1}: {check.Support}");
            Assert.Contains(check.Citations, c => c.DocumentIndex < docs.Count && docs[c.DocumentIndex].Text.Contains(c.CitedText, StringComparison.Ordinal));
        }

        // Ninguna cifra que no esté en los documentos o en el encargo (alucinación numérica).
        var allowed = string.Join(' ', docs.Select(x => x.Text).Append(evalCase.Brief));
        var text = string.Join(' ', [d.Headline, d.Subheadline, d.Summary, d.Body, d.Context, .. d.KeyFacts]);
        var invented = Number().Matches(text).Select(m => m.Value).Distinct().Where(n => !Number().Matches(allowed).Any(a => a.Value == n)).ToList();
        Assert.True(invented.Count == 0, $"Cifras inventadas: {string.Join(", ", invented)}");

        // Sin copia literal y dentro del tiempo de lectura de su tipo.
        var (longest, share) = TextMetrics.LiteralOverlap($"{d.Summary}\n{d.Body}\n{d.Context}", docs.Select(x => x.Text));
        Assert.True(longest <= 300 && share <= 0.10, $"Copia literal: {longest} caracteres, {share:P0}");
        var article = Article.Create(Guid.CreateVersion7(), "eval", ArticleKind.Explainer, Guid.CreateVersion7(), d.Headline, d.Subheadline, d.Summary, d.Body, d.Context, d.KeyFacts);
        var (min, max) = QualityScoring.ReadingRange(ArticleKind.Explainer);
        Assert.InRange(article.ReadingTimeSeconds, min, max);
        Assert.DoesNotContain('!', d.Headline);

        output?.WriteLine($"\nGasto acumulado de la evaluación: {Ledger.Total:0.0000} USD");
    }

    private static BudgetGuardedAIProvider Provider()
    {
        var options = new AiOptions { Provider = AiProviders.Anthropic, Budget = new AiBudgetOptions { DailyUsd = BudgetUsd, MonthlyUsd = BudgetUsd, MaxCallsPerRun = 100 } };
        var real = new AnthropicAIProvider(Options.Create(options), NullLogger<AnthropicAIProvider>.Instance);
        return new BudgetGuardedAIProvider(real, Ledger, Options.Create(options), TimeProvider.System, NullLogger<BudgetGuardedAIProvider>.Instance);
    }

    [GeneratedRegex(@"\d+(?:[.,]\d+)?")]
    private static partial Regex Number();

    private sealed record EvalSet(string Description, IReadOnlyList<EvalCase> Cases);

    private sealed record EvalCase(string Id, string Kind, string Brief, string Category, IReadOnlyList<EvalDocument> Documents);

    private sealed record EvalDocument(string Title, string Text);

    private sealed class LiveLedger : IAiUsageLedger
    {
        private readonly List<AiUsageRecord> _records = [];

        public decimal Total
        {
            get
            {
                lock (_records)
                {
                    return _records.Sum(r => r.EstimatedCostUsd);
                }
            }
        }

        public Task RecordAsync(AiUsageRecord record, CancellationToken cancellationToken)
        {
            lock (_records)
            {
                _records.Add(record);
            }

            return Task.CompletedTask;
        }

        public Task<decimal> SpentSinceAsync(DateTimeOffset since, CancellationToken cancellationToken) => Task.FromResult(Total);

        public Task<int> CallsInRunAsync(Guid runId, CancellationToken cancellationToken) => Task.FromResult(0);
    }
}
