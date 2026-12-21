using Knowledge.Domain.Models;
using Microsoft.AspNetCore.Mvc;
using RAG_API.Agents;

namespace RAG_API.Controllers;

[ApiController]
[Route("api/images")]
public sealed class ImagesController(ImageAgent imageAgent, IHttpClientFactory httpClientFactory, IConfiguration config) : ControllerBase
{
    /// <summary>Asks the image agent. It draws with its tool via MCP when the message asks for a picture.</summary>
    [HttpPost("generate")]
    public async Task<ActionResult<GenerateImageResponse>> Generate(GenerateImageRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Prompt) || request.Prompt.Length > 1000)
            return BadRequest("Write a prompt of up to 1000 characters.");

        // ImagesController + ImageAgent: Agentic Tool Calling where LLM decides about GenerateImage Tool (from MCP server) calling
        var (agent, mcpConnection) = await imageAgent.CreateAgentAsync(ct);
        await using (mcpConnection)
        {
            var response = await agent.RunAsync(request.Prompt, cancellationToken: ct);
            return new GenerateImageResponse(response.Text);
        }
    }

   [HttpGet("{fileName}")]
    public async Task<IActionResult> Get(string fileName, CancellationToken ct)
    {
        var baseUrl = config["McpServer:BaseUrl"] ?? "https://localhost:7086"; 
        // Traditional API from Knowledge MCP Server, not the MCP protocol endpoint. It is used to download images from Blob Storage.
        var client = httpClientFactory.CreateClient();

        // Forward the user's JWT token for downstream authentication and authorization.
        if (Request.Headers.TryGetValue("Authorization", out var auth))
            client.DefaultRequestHeaders.TryAddWithoutValidation("Authorization", auth.ToString());

        // Classic REST API call to Knowledge_MCP_Server to get the image from Blob Storage, not MCP protocol.
        var response = await client.GetAsync($"{baseUrl}/api/images/{Uri.EscapeDataString(fileName)}", HttpCompletionOption.ResponseHeadersRead, ct);
        // Adding HttpCompletionOption.ResponseHeadersRead -> BFF (RAG_API) strat streaming image to browser just after HTTP header reciving, doesn't wait for the whole file dowloading. 

        var stream = await response.Content.ReadAsStreamAsync(ct);
        var contentType = response.Content.Headers.ContentType?.ToString() ?? "application/octet-stream";
        return File(stream, contentType);
    }
}
