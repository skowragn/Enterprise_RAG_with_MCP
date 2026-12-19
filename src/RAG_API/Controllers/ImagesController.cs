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
        var mcpBaseUrl = config["McpServer:BaseUrl"] ?? "https://localhost:7001";
        var client = httpClientFactory.CreateClient();

        // Przekazujemy token użytkownika, jeśli endpoint w MCP będzie zabezpieczony
        if (Request.Headers.TryGetValue("Authorization", out var auth))
            client.DefaultRequestHeaders.TryAddWithoutValidation("Authorization", auth.ToString());

        var response = await client.GetAsync($"{mcpBaseUrl}/api/images/{Uri.EscapeDataString(fileName)}", ct);
        if (!response.IsSuccessStatusCode) return StatusCode((int)response.StatusCode);

        var stream = await response.Content.ReadAsStreamAsync(ct);
        var contentType = response.Content.Headers.ContentType?.ToString() ?? "application/octet-stream";
        return File(stream, contentType);
    }
}
