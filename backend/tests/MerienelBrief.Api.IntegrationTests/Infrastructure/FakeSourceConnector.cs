using System.Collections.Concurrent;
using MerienelBrief.Application.Pipeline;
using MerienelBrief.Domain.Sources;

namespace MerienelBrief.Api.IntegrationTests.Infrastructure;

/// <summary>Conector de fuentes programable: respuestas por fuente y registro de llamadas.</summary>
public sealed class FakeSourceConnector : ISourceConnector
{
    private readonly ConcurrentDictionary<Guid, Func<ContentSource, DateOnly, FetchResult>> _responses = new();

    public ConcurrentQueue<(Guid SourceId, DateOnly Date)> Calls { get; } = new();

    public void Respond(Guid sourceId, Func<ContentSource, DateOnly, FetchResult> response) => _responses[sourceId] = response;

    public void Respond(Guid sourceId, params FetchedEntry[] entries) => Respond(sourceId, (_, _) => new FetchResult(false, entries, null, null));

    public void Fail(Guid sourceId, string error) => Respond(sourceId, (_, _) => throw new SourceFetchException(error));

    public void Reset()
    {
        _responses.Clear();
        Calls.Clear();
    }

    public Task<FetchResult> FetchAsync(ContentSource source, DateOnly editionDate, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        Calls.Enqueue((source.Id, editionDate));
        return _responses.TryGetValue(source.Id, out var response)
            ? Task.FromResult(response(source, editionDate))
            : Task.FromResult(new FetchResult(false, [], null, null));
    }
}
