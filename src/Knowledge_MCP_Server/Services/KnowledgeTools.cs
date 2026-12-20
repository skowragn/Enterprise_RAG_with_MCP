using System.ComponentModel;
using Knowledge.Domain.Models;
using Knowledge_MCP_Server.Infrastructure;
using ModelContextProtocol.Server;

namespace Knowledge_MCP_Server.Services;

[McpServerToolType]

//<summary> Added UserContext as Security Trimming in MCP tool.</summary>
public sealed class KnowledgeTools(KnowledgeSearch search, UserContext userContext)
{
    [McpServerTool(Name = "SearchKnowledge")]
    [Description("Searches the company knowledge base using semantic retrieval and returns matching document chunks.")]

    public async Task<IReadOnlyList<SearchHit>> SearchKnowledgeAsync(
            [Description("The standalone search query.")] string question,
            [Description("Maximum number of chunks to return.")] int top = 5,
            CancellationToken ct = default)
    {
       var securityFilter = userContext.BuildSecurityFilter(onlyImages: false);
       return await search.SearchAsync(question, RetrievalMode.Semantic, top, ct, filter: securityFilter);
    }
}