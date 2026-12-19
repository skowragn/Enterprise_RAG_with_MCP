using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using OpenAI.Chat;
using RAG_API.Infrastructure;
using Agents.Domain.Infrastructure;

namespace RAG_API.Agents;

/// <summary>An agent that can draw: it answers in text, and calls the image tool when the user wants a picture.</summary>
public sealed class ImageAgent(FoundryClients clients, McpClientFactory mcpFactory)
{
    private const string Instructions = """
        You are a creative assistant for the company's marketing team.
        When the user asks for a picture, write a detailed prompt and call the GenerateImage tool.
        Then answer with one short sentence and the image in Markdown, using exactly the link the tool returned, with no spaces: ![description](link)
        If the user does not ask for a picture, just answer.
        """;

    public async Task<(AIAgent Agent, IAsyncDisposable McpConnection)> CreateAgentAsync(CancellationToken ct = default)
    {
        var mcpClient = await mcpFactory.CreateForCurrentUserAsync(ct);
        var mcpTools = await mcpClient.ListToolsAsync(cancellationToken: ct);

        // Wybieramy narzędzie GenerateImage wystawione przez Knowledge_MCP_Server
        var generateTool = mcpTools.First(t => t.Name == "GenerateImage");

        var agent = clients.ChatClient.AsAIAgent(
            instructions: Instructions,
            name: "ImageAgent",
            tools: [generateTool]);

        return (agent, mcpClient);
    }
}