using MerienelBrief.Application.Abstractions;
using MerienelBrief.Domain.Sources;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace MerienelBrief.Application.Pipeline;

/// <summary>
/// Agrupa las entradas nuevas de noticias en historias (CONTENT_PIPELINE §2.4): misma huella de
/// contenido o titular suficientemente parecido a uno de un grupo abierto. Cierra los grupos que
/// llevan <see cref="StoryCluster.OpenWindow"/> sin novedades. Las efemérides no se agrupan: van a
/// <c>topic_backlog</c> al ingerirse.
/// </summary>
public sealed class ClusteringService(IAppDbContext db, TimeProvider clock, IOptions<PipelineOptions> options)
{
    private sealed record Member(Guid ClusterId, string ContentHash, string Title);

    public async Task<StepResult> ClusterNewItemsAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var openSince = now - StoryCluster.OpenWindow;

        var stale = await db.StoryClusters
            .Where(c => c.Status == StoryClusterStatus.Open && c.LastSeenAt < openSince)
            .ToListAsync(cancellationToken);
        stale.ForEach(c => c.Close());

        var open = await db.StoryClusters
            .Where(c => c.Status == StoryClusterStatus.Open && c.LastSeenAt >= openSince)
            .ToDictionaryAsync(c => c.Id, cancellationToken);
        var openIds = open.Keys.ToList();
        var members = await db.SourceItems
            .Where(i => i.ClusterId != null && openIds.Contains(i.ClusterId.Value))
            .Select(i => new Member(i.ClusterId!.Value, i.ContentHash, i.Title))
            .ToListAsync(cancellationToken);

        var feedCategories = await db.ContentSources
            .Where(s => s.Connector == SourceConnector.Feed)
            .ToDictionaryAsync(s => s.Id, s => s.DefaultCategoryId, cancellationToken);
        var feedIds = feedCategories.Keys.ToList();
        var pending = await db.SourceItems
            .Where(i => i.Status == SourceItemStatus.New && feedIds.Contains(i.SourceId))
            .OrderBy(i => i.FetchedAt)
            .ThenBy(i => i.Id)
            .Take(options.Value.ClusterBatchSize)
            .ToListAsync(cancellationToken);

        var created = 0;
        var joined = 0;
        foreach (var item in pending)
        {
            var clusterId = FindCluster(item, members);
            StoryCluster cluster;
            if (clusterId is { } id)
            {
                cluster = open[id];
                cluster.Add(item, now);
                joined++;
            }
            else
            {
                cluster = StoryCluster.StartWith(Guid.CreateVersion7(), item, feedCategories[item.SourceId], now);
                db.StoryClusters.Add(cluster);
                open[cluster.Id] = cluster;
                created++;
            }

            members.Add(new Member(cluster.Id, item.ContentHash, item.Title));
        }

        await db.SaveChangesAsync(cancellationToken);
        return StepResult.Done(pending.Count, created, new { created, joined, closed = stale.Count });
    }

    private Guid? FindCluster(SourceItem item, List<Member> members)
    {
        var sameContent = members.FirstOrDefault(m => string.Equals(m.ContentHash, item.ContentHash, StringComparison.Ordinal));
        if (sameContent is not null)
        {
            return sameContent.ClusterId;
        }

        var best = members
            .Select(m => (m.ClusterId, Score: SourceText.TitleSimilarity(m.Title, item.Title)))
            .Where(m => m.Score >= options.Value.ClusterSimilarityThreshold)
            .OrderByDescending(m => m.Score)
            .FirstOrDefault();
        return best.Score > 0 ? best.ClusterId : null;
    }
}
