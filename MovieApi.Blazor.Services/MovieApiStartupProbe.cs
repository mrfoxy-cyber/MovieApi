using System.Net;
using Shared.Blazor.Application.Startup;

namespace MovieApi.Blazor.Services;

public sealed class MovieApiStartupProbe(IHttpClientFactory factory) : IStartupProbe
{
    public async Task<Readiness> CheckAsync(CancellationToken cancellationToken)
    {
        using var client = factory.CreateClient("MovieApi");
        try
        {
            using var response = await client.GetAsync("health/ready", HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            return response.StatusCode switch
            {
                HttpStatusCode.NoContent => Readiness.Ready,
                HttpStatusCode.ServiceUnavailable or HttpStatusCode.BadGateway or
                    HttpStatusCode.GatewayTimeout or HttpStatusCode.RequestTimeout => Readiness.Waiting,
                _ => Readiness.Failed
            };
        }
        catch (HttpRequestException ex)
        {
            return ex.HttpRequestError is HttpRequestError.ConnectionError or HttpRequestError.ResponseEnded
                or HttpRequestError.NameResolutionError ? Readiness.Waiting : Readiness.Failed;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Readiness.Waiting;
        }
    }
}
