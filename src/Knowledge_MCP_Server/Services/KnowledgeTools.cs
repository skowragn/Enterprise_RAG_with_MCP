using System.ComponentModel;
using Knowledge.Domain.Models;
using Knowledge_MCP_Server.Infrastructure;
using ModelContextProtocol.Server;

namespace Knowledge_MCP_Server.Services;

[McpServerToolType]
public sealed class KnowledgeTools(KnowledgeSearch search, IHttpContextAccessor httpContext)
{
    [McpServerTool(Name = "SearchKnowledge")]
    [Description("Searches the company knowledge base using semantic retrieval and returns matching document chunks.")]
    public async Task<IReadOnlyList<SearchHit>> SearchKnowledgeAsync(
        [Description("The standalone search query.")] string question,
        [Description("Maximum number of chunks to return.")] int top = 5,
        CancellationToken ct = default)
    {
        // Miejsce na Security Trimming (wyciągasz grupy/oid z httpContext.HttpContext?.User)
        var securityFilter = BuildSecurityFilter();

        return await search.SearchAsync(
            question,
            RetrievalMode.Semantic,
            top,
            ct,
            filter: securityFilter);
    }

    private string? BuildSecurityFilter()
    {
        // Docelowo dokleisz tu filtr OData po grupach z tokenu JWT, np.:
        // var userId = httpContext.HttpContext?.User.FindFirst("oid")?.Value;
        // return $"ownerId eq '{userId}'";
        return null;
    }
}
