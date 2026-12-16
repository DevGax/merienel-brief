using System.Net;
using System.Net.Http.Headers;
using MerienelBrief.Application.Pipeline;
using MerienelBrief.Domain.Sources;
using Microsoft.Extensions.Options;

namespace MerienelBrief.Infrastructure.Ingestion;

/// <summary>
/// Conector HTTP de fuentes: GET condicional (ETag / If-Modified-Since) para feeds, tamaño acotado,
/// sin seguir redirecciones a http y con User-Agent identificable. Cualquier error de red, de estado
/// o de formato se traduce a <see cref="SourceFetchException"/> para el retroceso por fuente.
/// </summary>
internal sealed class HttpSourceConnector(IHttpClientFactory httpClients, IOptions<IngestionHttpOptions> options) : ISourceConnector
{
    public const string ClientName = "sources";

    public async Task<FetchResult> FetchAsync(ContentSource source, DateOnly editionDate, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        var url = source.Connector == SourceConnector.WikidataOnThisDay
            ? WikidataOnThisDayReader.BuildUri(source.EndpointUrl, editionDate, source.Language)
            : new Uri(source.EndpointFor(editionDate));
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        var isFeed = source.Connector == SourceConnector.Feed;
        request.Headers.Accept.ParseAdd(source.Connector switch
        {
            SourceConnector.Feed => "application/rss+xml, application/atom+xml, application/xml;q=0.9, text/xml;q=0.8",
            SourceConnector.WikidataOnThisDay => WikidataOnThisDayReader.ResultsMediaType,
            _ => "application/json",
        });
        if (isFeed)
        {
            if (!string.IsNullOrEmpty(source.ETag) && EntityTagHeaderValue.TryParse(source.ETag, out var etag))
            {
                request.Headers.IfNoneMatch.Add(etag);
            }

            if (DateTimeOffset.TryParse(source.LastModified, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out var modified))
            {
                request.Headers.IfModifiedSince = modified;
            }
        }

        try
        {
            using var response = await httpClients.CreateClient(ClientName).SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            var newETag = response.Headers.ETag?.ToString();
            var newLastModified = response.Content.Headers.LastModified?.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
            if (response.StatusCode == HttpStatusCode.NotModified)
            {
                return FetchResult.Unchanged(newETag, newLastModified);
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new SourceFetchException($"HTTP {(int)response.StatusCode} {response.ReasonPhrase}");
            }

            await using var body = await ReadBoundedAsync(response.Content, options.Value.MaxResponseBytes, cancellationToken);
            var baseUri = response.RequestMessage?.RequestUri ?? url;
            var entries = source.Connector switch
            {
                SourceConnector.Feed => FeedReader.Read(body, baseUri),
                SourceConnector.WikimediaOnThisDay => OnThisDayReader.Read(body, editionDate),
                SourceConnector.WikidataOnThisDay => WikidataOnThisDayReader.Read(body, editionDate),
                _ => throw new SourceFetchException($"Conector {source.Connector} sin implementar."),
            };
            return new FetchResult(false, entries, isFeed ? newETag : null, isFeed ? newLastModified : null);
        }
        catch (HttpRequestException ex)
        {
            throw new SourceFetchException($"Error de red: {ex.Message}", ex);
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new SourceFetchException("Tiempo de espera agotado.", ex);
        }
    }

    private static async Task<MemoryStream> ReadBoundedAsync(HttpContent content, int maxBytes, CancellationToken cancellationToken)
    {
        if (content.Headers.ContentLength > maxBytes)
        {
            throw new SourceFetchException($"Respuesta demasiado grande ({content.Headers.ContentLength} bytes).");
        }

        await using var stream = await content.ReadAsStreamAsync(cancellationToken);
        var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await stream.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + read > maxBytes)
            {
                await buffer.DisposeAsync();
                throw new SourceFetchException($"Respuesta demasiado grande (más de {maxBytes} bytes).");
            }

            buffer.Write(chunk, 0, read);
        }

        buffer.Position = 0;
        return buffer;
    }
}
