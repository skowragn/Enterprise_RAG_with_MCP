using ModelContextProtocol.Client;

namespace RAG_API.Infrastructure;

public sealed class McpClientFactory(IHttpContextAccessor httpContextAccessor, IConfiguration configuration)
{
    public async Task<McpClient> CreateForCurrentUserAsync(CancellationToken ct = default)
    {
        var endpoint = configuration["McpServer:Endpoint"] ?? "https://localhost:7001/mcp";
        var authHeader = httpContextAccessor.HttpContext?.Request.Headers.Authorization.ToString();

        var headers = new Dictionary<string, string>();
        if (!string.IsNullOrWhiteSpace(authHeader))
        {
            headers["Authorization"] = authHeader;
        }

        var transport = new HttpClientTransport(new HttpClientTransportOptions
        {
            Endpoint = new Uri(endpoint),
            AdditionalHeaders = headers
        });

        return await McpClient.CreateAsync(transport, cancellationToken: ct);
    }
}

