using MerienelBrief.Api.IntegrationTests.Infrastructure;
using MerienelBrief.Application.Common;
using MerienelBrief.Domain.Articles;
using MerienelBrief.Domain.Sources;
using MerienelBrief.Domain.Topics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MerienelBrief.Api.IntegrationTests.Editorial;

/// <summary>Artículos sembrados directamente en BD (con fuente real, afirmación clave y su evidencia), en el estado pedido.</summary>
internal static class EditorialSeed
{
    public const string Excerpt = "El acueducto de Segovia conserva 167 arcos y se levantó sin argamasa.";

    public sealed record Seeded(Guid ArticleId, Guid ClaimId, Guid SourceItemId);

    public static Task<DateOnly> TodayAsync(this PipelineApiFactory factory) =>
        factory.InScopeAsync(sp => Task.FromResult(sp.GetRequiredService<IEditorialCalendar>().Today()));

    public static async Task<Guid> NewCategoryIdAsync(this PipelineApiFactory factory, int index) =>
        await factory.WithDbAsync(db => db.Categories.OrderBy(c => c.Name).Select(c => c.Id).Skip(index).FirstAsync());

    /// <param name="words">200 palabras ≈ 60 s de lectura.</param>
    /// <param name="backed">Si la afirmación clave tiene evidencia; sin ella no se puede aprobar.</param>
    /// <param name="anniversary">Para efemérides: el día que conmemora.</param>
    public static async Task<Seeded> SeedArticleAsync(
        this PipelineApiFactory factory,
        ArticleStatus status,
        ArticleKind kind = ArticleKind.Explainer,
        Guid? categoryId = null,
        int words = 400,
        bool backed = true,
        DateOnly? anniversary = null,
        string? headline = null,
        decimal quality = 0.8m,
        string? summary = null,
        string? body = null,
        bool withQuestion = false)
    {
        var now = factory.Clock.GetUtcNow();
        var source = await factory.AddSourceAsync();
        var category = categoryId ?? await factory.NewCategoryIdAsync(0);
        var item = SourceItem.Create(Guid.CreateVersion7(), source, Guid.NewGuid().ToString("N"), $"https://fuente.test/{Guid.NewGuid():N}",
            "El acueducto de Segovia", Excerpt, null, now, null, now);
        TopicBacklogItem? topic = anniversary is { } day
            ? TopicBacklogItem.ProposeEphemeris(Guid.CreateVersion7(), "Efeméride de prueba", day.Month, day.Day, 1900, [item.CanonicalUrl], category, item.Id)
            : null;

        var article = Article.Create(
            Guid.CreateVersion7(), $"pieza-{Guid.NewGuid():N}", kind, category, headline ?? "El acueducto que no necesita argamasa", "Subtítulo",
            summary ?? "Resumen de la pieza.", body ?? string.Join(' ', Enumerable.Repeat("palabra", words)), null, ["El acueducto tiene 167 arcos."]);
        if (withQuestion)
        {
            article.AddQuestion(Guid.CreateVersion7(), "¿Cuántos arcos conserva?", ["120", "167", "200"], 1, "Conserva 167 arcos.");
        }

        article.AddSource(Guid.CreateVersion7(), SourceRole.Primary, "Fuente de prueba", item.Title, item.CanonicalUrl, now, item.Id);
        var claim = article.AddClaim(Guid.CreateVersion7(), "El acueducto tiene 167 arcos.", ClaimImportance.Key);
        if (backed)
        {
            claim.RecordVerification(ClaimSupport.Supported, [(item.Id, "167 arcos", "párrafo 1")]);
        }

        article.RecordQualityScore(quality);
        if (topic is not null)
        {
            article.RecordGeneration(null, topic.Id, "test-v1", false);
        }

        var path = status switch
        {
            ArticleStatus.Discovered => [],
            ArticleStatus.PendingReview => new[] { (ArticleStatus.Processing, ReviewAction.Process), (ArticleStatus.PendingReview, ReviewAction.SubmitForReview) },
            ArticleStatus.Approved => [(ArticleStatus.Processing, ReviewAction.Process), (ArticleStatus.PendingReview, ReviewAction.SubmitForReview), (ArticleStatus.Approved, ReviewAction.Approve)],
            _ => throw new ArgumentOutOfRangeException(nameof(status)),
        };

        await factory.WithDbAsync(async db =>
        {
            db.SourceItems.Add(item);
            if (topic is not null)
            {
                db.TopicBacklog.Add(topic);
            }

            db.Articles.Add(article);
            foreach (var (to, action) in path)
            {
                db.EditorialReviews.Add(ArticleWorkflow.Transition(article, to, action, null, "semilla", now, Guid.CreateVersion7()));
            }

            await db.SaveChangesAsync();
        });
        return new Seeded(article.Id, claim.Id, item.Id);
    }
}
