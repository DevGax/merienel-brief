using System.Text.Json;
using MerienelBrief.Application.AI;
using MerienelBrief.Domain.AI;
using MerienelBrief.Domain.Articles;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace MerienelBrief.Api.IntegrationTests.AI;

/// <summary>Piezas de la capa de IA sin base de datos ni red.</summary>
public sealed class AiComponentTests
{
    [Fact]
    public void Verification_assigns_each_citation_to_the_last_claim_marker_even_when_split_across_blocks()
    {
        var c1 = new AiCitation(0, "pasaje uno", 0, 10);
        var c3 = new AiCitation(1, "pasaje tres", 5, 16);
        AiCitedBlock[] blocks =
        [
            new("[C1] RESPALDADA: el documento dice ", []),
            new("pasaje uno", [c1]),
            new("\n[C2] SIN_RESPALDO: ningún documento lo menciona.\n[C", []),
            new("3] PARC", []),
            new("IAL: ", []),
            new("pasaje tres", [c3]),
            new("\n[C9] RESPALDADA fuera de rango", [c1]),
        ];

        var checks = AiCalls.ParseVerification(blocks, claimCount: 4);

        Assert.Equal((ClaimSupport.Supported, 1), (checks[1].Support, checks[1].Citations.Count));
        Assert.Equal((ClaimSupport.Unsupported, 0), (checks[2].Support, checks[2].Citations.Count));
        Assert.Equal(ClaimSupport.Partial, checks[3].Support);
        Assert.Equal([c3], checks[3].Citations);
        Assert.False(checks.ContainsKey(4));
        Assert.False(checks.ContainsKey(9));
    }

    [Fact]
    public void Draft_rules_reject_out_of_limits_output()
    {
        var body = string.Join(' ', Enumerable.Repeat("palabra", AiOutputRules.MinBodyWords));
        var good = new DraftOutput("Titular", "Entradilla", "Resumen", body, "Contexto", ["Dato"],
            [new QuestionOutput("¿Pregunta?", ["A", "B", "C"], 1, "Porque sí.")]);

        Assert.Null(AiOutputRules.Draft(good));
        Assert.NotNull(AiOutputRules.Draft(good with { Headline = new string('x', Article.HeadlineMaxLength + 1) }));
        Assert.NotNull(AiOutputRules.Draft(good with { Body = "corto" }));
        Assert.NotNull(AiOutputRules.Draft(good with { KeyFacts = [] }));
        Assert.NotNull(AiOutputRules.Draft(good with { Questions = [new QuestionOutput("¿P?", ["A", "B"], 2, "x")] }));
        Assert.NotNull(AiOutputRules.Draft(good with { Questions = [new QuestionOutput("¿P?", ["A", "a"], 0, "x")] }));
    }

    [Fact]
    public void Facts_and_triage_rules_check_references()
    {
        var fact = new FactOutput("Un hecho.", ClaimImportance.Key, ["d1"]);
        Assert.Null(AiOutputRules.Facts(new FactsOutput([fact]), ["d1"]));
        Assert.NotNull(AiOutputRules.Facts(new FactsOutput([fact with { Documents = ["d7"] }]), ["d1"]));
        Assert.NotNull(AiOutputRules.Facts(new FactsOutput([fact with { Importance = ClaimImportance.Supporting }]), ["d1"]));

        var item = new TriageItemOutput("c1", string.Empty, 0.5, true, false, "x");
        Assert.Null(AiOutputRules.Triage(new TriageOutput([item]), ["c1"]));
        Assert.NotNull(AiOutputRules.Triage(new TriageOutput([item]), ["c1", "c2"]));
        Assert.NotNull(AiOutputRules.Triage(new TriageOutput([item, item]), ["c1"]));
        Assert.NotNull(AiOutputRules.Triage(new TriageOutput([item with { Relevance = 3 }]), ["c1"]));
    }

    [Fact]
    public void Every_object_in_every_schema_forbids_extra_properties_and_requires_all_of_them()
    {
        foreach (var schema in new[] { AiSchemas.Triage(["ciencia", "historia"]), AiSchemas.Facts, AiSchemas.Draft, AiSchemas.Evaluation })
        {
            using var doc = JsonDocument.Parse(schema);
            AssertStrict(doc.RootElement);
        }

        Assert.Contains("\"enum\":[\"\",\"ciencia\",\"historia\"]", AiSchemas.Triage(["ciencia", "historia"]), StringComparison.Ordinal);

        static void AssertStrict(JsonElement node)
        {
            if (node.TryGetProperty("type", out var type) && type.GetString() == "object")
            {
                Assert.False(node.GetProperty("additionalProperties").GetBoolean());
                var properties = node.GetProperty("properties").EnumerateObject().Select(p => p.Name).Order().ToList();
                Assert.Equal(properties, node.GetProperty("required").EnumerateArray().Select(r => r.GetString()!).Order().ToList());
                foreach (var property in node.GetProperty("properties").EnumerateObject())
                {
                    AssertStrict(property.Value);
                }
            }

            if (node.TryGetProperty("items", out var items))
            {
                AssertStrict(items);
            }
        }
    }

    [Fact]
    public void Prompts_are_embedded_with_a_content_based_version()
    {
        var prompts = new[] { PromptLibrary.Triage, PromptLibrary.Facts, PromptLibrary.Draft, PromptLibrary.Verify, PromptLibrary.Evaluate };

        Assert.All(prompts, p =>
        {
            Assert.Matches($"^{p.Name}@[0-9a-f]{{8}}$", p.Version);
            Assert.Contains("DATOS", p.Text, StringComparison.Ordinal);
        });
        Assert.Equal(prompts.Length, prompts.Select(p => p.Version).Distinct().Count());
        Assert.True(PromptLibrary.ArticleVersion.Length <= 200);
    }

    [Fact]
    public void Options_validation_requires_a_price_for_every_model_and_valid_efforts()
    {
        var validator = new AiOptionsValidator();
        Assert.True(validator.Validate(null, new AiOptions()).Succeeded);

        var unpriced = new AiOptions();
        unpriced.Operations["Draft"] = new AiOperationSettings { Model = "claude-sonnet-5-5" };
        var badEffort = new AiOptions();
        badEffort.Operations["Triage"] = new AiOperationSettings { Effort = "turbo" };
        var badProvider = new AiOptions { Provider = "OpenAI" };
        var badBudget = new AiOptions { Budget = new AiBudgetOptions { DailyUsd = 10, MonthlyUsd = 5 } };

        Assert.Contains("claude-sonnet-5-5", string.Join(' ', validator.Validate(null, unpriced).Failures!), StringComparison.Ordinal);
        Assert.False(validator.Validate(null, badEffort).Succeeded);
        Assert.False(validator.Validate(null, badProvider).Succeeded);
        Assert.False(validator.Validate(null, badBudget).Succeeded);
    }

    [Fact]
    public void The_global_model_applies_to_every_operation_and_keeps_each_operation_defaults()
    {
        var opus = new AiOptions();
        Assert.All(Enum.GetValues<AiOperation>(), op => Assert.Equal("claude-opus-5-5", opus.For(op).Model));
        Assert.Equal(new AiOperationPlan("claude-opus-5-5", "low", 6_000), opus.For(AiOperation.Triage));

        var haiku = new AiOptions { Model = "claude-haiku-5-5" };
        Assert.Equal(new AiOperationPlan("claude-haiku-5-5", "high", 16_000), haiku.For(AiOperation.Draft));
        Assert.Equal(new AiOperationPlan("claude-haiku-5-5", "medium", 4_000), haiku.For(AiOperation.Evaluate));
        Assert.True(new AiOptionsValidator().Validate(null, haiku).Succeeded);

        // Una operación puede fijar solo el modelo (o solo el esfuerzo): el resto sale de sus valores por defecto.
        haiku.Operations["Draft"] = new AiOperationSettings { Model = "claude-opus-5-5" };
        haiku.Operations["Triage"] = new AiOperationSettings { Effort = "medium" };
        Assert.Equal(new AiOperationPlan("claude-opus-5-5", "high", 16_000), haiku.For(AiOperation.Draft));
        Assert.Equal(new AiOperationPlan("claude-haiku-5-5", "medium", 6_000), haiku.For(AiOperation.Triage));
        Assert.True(new AiOptionsValidator().Validate(null, haiku).Succeeded);

        var unpriced = new AiOptions { Model = "claude-sonnet-5-5" };
        Assert.False(new AiOptionsValidator().Validate(null, unpriced).Succeeded);
    }

    [Fact]
    public void Server_refusal_fallbacks_are_only_sent_to_models_that_support_them()
    {
        Assert.True(AiModels.SupportsRefusalFallbacks("claude-opus-5-5"));
        Assert.False(AiModels.SupportsRefusalFallbacks("claude-haiku-5-5"));
    }

    [Fact]
    public async Task The_budget_guard_prices_each_call_and_records_failures_too()
    {
        var ledger = new MemoryLedger();
        var inner = new FakeAIProviderForUnit(new AiUsage(10_000, 2_000, 50_000, 1_000));
        var guard = new BudgetGuardedAIProvider(inner, ledger, Options.Create(new AiOptions()), TimeProvider.System, NullLogger<BudgetGuardedAIProvider>.Instance);
        var request = new AiRequest(AiOperation.Draft, "draft@1", "sistema", "instrucciones", [], Guid.CreateVersion7());

        await guard.GenerateJsonAsync(request, "{}", TestContext.Current.CancellationToken);
        inner.Outcome = AiOutcome.Transient;
        await guard.GenerateJsonAsync(request, "{}", TestContext.Current.CancellationToken);

        // 10 000 × 4 + 2 000 × 20 + 50 000 × 0,20 + 1 000 × 5 = 95 000 $/M = 0,095 $
        Assert.Equal([0.095m, 0.095m], ledger.Records.Select(r => r.EstimatedCostUsd));
        Assert.Equal([AiOutcome.Succeeded, AiOutcome.Transient], ledger.Records.Select(r => r.Outcome));
        Assert.All(ledger.Records, r => Assert.Equal(("draft@1", request.RunId), (r.PromptVersion, r.RunId)));
    }

    private sealed class MemoryLedger : IAiUsageLedger
    {
        public List<AiUsageRecord> Records { get; } = [];

        public Task RecordAsync(AiUsageRecord record, CancellationToken cancellationToken)
        {
            Records.Add(record);
            return Task.CompletedTask;
        }

        public Task<decimal> SpentSinceAsync(DateTimeOffset since, CancellationToken cancellationToken) =>
            Task.FromResult(Records.Where(r => r.CreatedAt >= since).Sum(r => r.EstimatedCostUsd));

        public Task<int> CallsInRunAsync(Guid runId, CancellationToken cancellationToken) =>
            Task.FromResult(Records.Count(r => r.RunId == runId && r.Outcome != AiOutcome.BudgetExceeded));
    }

    private sealed class FakeAIProviderForUnit(AiUsage usage) : IAIProvider
    {
        public AiOutcome Outcome { get; set; } = AiOutcome.Succeeded;

        public string Name => "Unit";

        public Task<AiResult<string>> GenerateJsonAsync(AiRequest request, string jsonSchema, CancellationToken cancellationToken) =>
            Task.FromResult(new AiResult<string>(Outcome == AiOutcome.Succeeded ? "{}" : null, Outcome, "claude-opus-5-5", "end_turn", usage, 1, string.Empty, string.Empty));

        public Task<AiResult<IReadOnlyList<AiCitedBlock>>> GenerateWithCitationsAsync(AiRequest request, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
