using System.Text.Json;
using System.Text.Json.Serialization;
using MerienelBrief.Application.Editions;
using MerienelBrief.Domain.Articles;
using MerienelBrief.Domain.Editions;
using MerienelBrief.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MerienelBrief.Infrastructure.Seed;

/// <summary>
/// Carga una edición de demostración escrita a mano (<c>dev-edition.json</c>) para desarrollo, pruebas y
/// E2E. Nunca se ejecuta en producción: el comando <c>--seed-dev-edition</c> lo rechaza (docs/ROADMAP.md, M4).
/// Los artículos recorren el flujo editorial completo con <see cref="ArticleWorkflow"/>, como cualquier otro.
/// </summary>
public sealed partial class DevEditionSeeder(AppDbContext db, EditionPublisher publisher, TimeProvider clock, ILogger<DevEditionSeeder> logger)
{
    public const string Notes = "Semilla de desarrollo";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>Publica la edición de demostración para <paramref name="editionDate"/> si aún no existe una para ese día.</summary>
    /// <returns>Identificador de la edición de ese día.</returns>
    public async Task<Guid> SeedAsync(DateOnly editionDate, CancellationToken cancellationToken)
    {
        var existing = await db.DailyEditions.Where(e => e.EditionDate == editionDate).Select(e => (Guid?)e.Id).SingleOrDefaultAsync(cancellationToken);
        if (existing is { } id)
        {
            LogAlreadySeeded(logger, editionDate);
            return id;
        }

        var content = await LoadAsync(cancellationToken);
        var now = clock.GetUtcNow();
        var categories = await db.Categories.ToDictionaryAsync(c => c.Slug, c => c.Id, cancellationToken);
        var number = (await db.DailyEditions.MaxAsync(e => (int?)e.Number, cancellationToken) ?? 0) + 1;
        var edition = DailyEdition.CreateDraft(Guid.CreateVersion7(), editionDate, number, EditionKind.Full, content.Title, content.EditorNote);

        foreach (var item in content.Articles)
        {
            var slug = await db.Articles.AnyAsync(a => a.Slug == item.Slug, cancellationToken)
                ? $"{item.Slug}-{editionDate:yyyyMMdd}"
                : item.Slug;
            var article = Article.Create(
                Guid.CreateVersion7(), slug, item.Kind, categories[item.Category], item.Headline, item.Subheadline, item.Summary, item.Body, item.Context, item.KeyFacts);
            foreach (var section in item.Sections)
            {
                article.AddSection(Guid.CreateVersion7(), section.Heading, section.Body);
            }

            foreach (var source in item.Sources)
            {
                article.AddSource(Guid.CreateVersion7(), source.Role, source.Publisher, source.Title, source.Url, now);
            }

            foreach (var question in item.Questions)
            {
                article.AddQuestion(Guid.CreateVersion7(), question.Prompt, question.Options, question.Correct, question.Explanation);
            }

            db.Articles.Add(article);
            foreach (var (to, action) in new[]
                     {
                         (ArticleStatus.Processing, ReviewAction.Process),
                         (ArticleStatus.PendingReview, ReviewAction.SubmitForReview),
                         (ArticleStatus.Approved, ReviewAction.Approve),
                     })
            {
                db.EditorialReviews.Add(ArticleWorkflow.Transition(article, to, action, null, Notes, now, Guid.CreateVersion7()));
            }

            edition.AddArticle(article, item.Slot);
        }

        edition.MarkReady();
        db.DailyEditions.Add(edition);
        await db.SaveChangesAsync(cancellationToken);
        await publisher.PublishAsync(edition.Id, null, Notes, cancellationToken);

        LogSeeded(logger, editionDate, number, content.Articles.Count);
        return edition.Id;
    }

    private static async Task<SeedContent> LoadAsync(CancellationToken cancellationToken)
    {
        await using var stream = typeof(DevEditionSeeder).Assembly.GetManifestResourceStream("MerienelBrief.dev-edition.json")
            ?? throw new InvalidOperationException("Falta el recurso incrustado dev-edition.json.");
        return await JsonSerializer.DeserializeAsync<SeedContent>(stream, JsonOptions, cancellationToken)
            ?? throw new InvalidOperationException("dev-edition.json está vacío.");
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Ya existe una edición para {EditionDate}; no se siembra nada")]
    private static partial void LogAlreadySeeded(ILogger logger, DateOnly editionDate);

    [LoggerMessage(Level = LogLevel.Information, Message = "Edición de demostración nº {Number} publicada para {EditionDate} con {Count} artículos")]
    private static partial void LogSeeded(ILogger logger, DateOnly editionDate, int number, int count);

    private sealed record SeedContent(string Title, string EditorNote, IReadOnlyList<SeedArticle> Articles);

    private sealed record SeedArticle(
        string Slug,
        EditionSlot Slot,
        ArticleKind Kind,
        string Category,
        string Headline,
        string Subheadline,
        string Summary,
        string Body,
        string Context,
        IReadOnlyList<SeedSection> Sections,
        IReadOnlyList<string> KeyFacts,
        IReadOnlyList<SeedSource> Sources,
        IReadOnlyList<SeedQuestion> Questions);

    private sealed record SeedSection(string Heading, string Body);

    private sealed record SeedSource(SourceRole Role, string Publisher, string Title, string Url);

    private sealed record SeedQuestion(string Prompt, IReadOnlyList<string> Options, int Correct, string Explanation);
}
