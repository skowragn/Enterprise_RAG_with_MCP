using System.Text.Json;
using Knowledge.Domain.Models;
using Microsoft.AspNetCore.Mvc;
using ModelContextProtocol.Protocol;
using RAG_API.Infrastructure;

namespace RAG_API.Controllers;

[ApiController]
[Route("api/search")]
public sealed class SearchController(McpClientFactory mcpFactory) : ControllerBase
{
    /// <summary>Searches the knowledge index via MCP Server.</summary>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<SearchHit>>> Get(
        string q, string mode = "hybrid", int top = 5, CancellationToken ct = default)
    {
        if (!Enum.TryParse<RetrievalMode>(mode, ignoreCase: true, out _))
            return BadRequest("Mode must be keyword, vector, hybrid or semantic.");

       
        await using var mcpClient = await mcpFactory.CreateForCurrentUserAsync(ct);

        // direct low latency MCP call to the Knowledge_MCP_Server SearchKnowledge tool (CallToolAsync) without LLM
        var result = await mcpClient.CallToolAsync(
            "SearchKnowledge", // MCP tool name
            new Dictionary<string, object?>
            {
                ["question"] = q,
                ["top"] = top,
                ["mode"] = mode
            },
            cancellationToken: ct);

        if (result.IsError == true)
            return StatusCode(502, "Error calling MCP search tool.");

        var jsonText = result.Content.OfType<TextContentBlock>().FirstOrDefault()?.Text;
        if (string.IsNullOrWhiteSpace(jsonText))
            return Ok(Array.Empty<SearchHit>());

        var hits = JsonSerializer.Deserialize<List<SearchHit>>(jsonText, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        }) ?? [];

        return Ok(hits);
    }
}
