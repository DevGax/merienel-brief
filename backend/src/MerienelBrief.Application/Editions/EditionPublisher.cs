using MerienelBrief.Application.Abstractions;
using MerienelBrief.Domain.Articles;
using MerienelBrief.Domain.Editions;
using Microsoft.EntityFrameworkCore;

namespace MerienelBrief.Application.Editions;

/// <summary>
/// Publica una edición lista: archiva la vigente, publica sus artículos con <see cref="ArticleWorkflow"/>
/// y la marca como publicada, todo en una transacción. El índice único parcial de la BD impide que dos
/// publicaciones simultáneas dejen dos ediciones vigentes. (La programación automática llega en M7.)
/// </summary>
public sealed class EditionPublisher(IAppDbContext db, TimeProvider clock)
{
    public async Task PublishAsync(Guid editionId, Guid? actorId, string? notes, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var now = clock.GetUtcNow();

        var edition = await db.DailyEditions.Include(e => e.Articles).SingleAsync(e => e.Id == editionId, cancellationToken);
        var current = await db.DailyEditions.SingleOrDefaultAsync(e => e.Status == EditionStatus.Published && e.Id != editionId, cancellationToken);
        if (current is not null)
        {
            current.Archive(now);
            // El archivado se escribe antes de publicar la nueva: el índice único parcial se comprueba por sentencia.
            await db.SaveChangesAsync(cancellationToken);
        }

        var articleIds = edition.Articles.Select(a => a.ArticleId).ToList();
        var articles = await db.Articles.Include(a => a.Sources).Where(a => articleIds.Contains(a.Id)).ToListAsync(cancellationToken);
        foreach (var article in articles.Where(a => a.Status == ArticleStatus.Approved))
        {
            db.EditorialReviews.Add(ArticleWorkflow.Transition(
                article, ArticleStatus.Published, ReviewAction.Publish, actorId, notes, now, Guid.CreateVersion7()));
        }

        edition.Publish(now);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
