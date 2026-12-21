using ModelContextProtocol.Client;

namespace RAG_API.Infrastructure;

public sealed class McpClientFactory(IHttpContextAccessor httpContextAccessor, IHttpClientFactory httpClientFactory, IConfiguration configuration)
{
    public async Task<McpClient> CreateForCurrentUserAsync(CancellationToken ct = default)
    {
        var endpoint = configuration["McpServer:Endpoint"] ?? "https://localhost:7086/mcp";
        var authHeader = httpContextAccessor.HttpContext?.Request.Headers.Authorization.ToString();

        var headers = new Dictionary<string, string>();
        if (!string.IsNullOrWhiteSpace(authHeader))
        {
            headers["Authorization"] = authHeader;
        }

        // HttpClient with Polly (Retry, Circuit Breaker, Timeout)
        var httpClient = httpClientFactory.CreateClient("McpTransport");

        var transport = new HttpClientTransport(
            new HttpClientTransportOptions
        {
            Endpoint = new Uri(endpoint),
            AdditionalHeaders = headers
        }, httpClient);

        return await McpClient.CreateAsync(transport, cancellationToken: ct);
    }
}

