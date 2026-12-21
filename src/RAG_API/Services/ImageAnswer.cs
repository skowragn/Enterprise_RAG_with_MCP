using System.Runtime.CompilerServices;
using System.Text.Json;
using ModelContextProtocol.Protocol;
using OpenAI.Chat;
using RAG_API.Infrastructure;
using Agents.Domain.Infrastructure;

namespace RAG_API.Services;

public sealed record FoundImage(string FileName, string Caption, BinaryData Bytes, string ContentType);

// Image mode: find the best image via MCP Server, show it to the vision model, and stream the answer.
public sealed class ImageAnswers(McpClientFactory mcpFactory, FoundryClients clients)
{
    private const string Instructions = """
        You answer questions about an image from the company's image library.
        Look at the image, and answer only from what you can see, including the text and the numbers.
        Cite the image as. If the image does not answer the question, say so [1].
        """;

    public async Task<FoundImage?> FindAsync(string question, CancellationToken ct)
    {
        await using var mcpClient = await mcpFactory.CreateForCurrentUserAsync(ct);

        var result = await mcpClient.CallToolAsync(
            "FindImage",
            new Dictionary<string, object?> { ["question"] = question },
            cancellationToken: ct);

        if (result.IsError == true) return null;

        var jsonText = result.Content.OfType<TextContentBlock>().FirstOrDefault()?.Text;
        if (string.IsNullOrWhiteSpace(jsonText) || jsonText == "null") return null;

        var dto = JsonSerializer.Deserialize<ImageSearchDto>(jsonText, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        });

        if (dto is null) return null;

        var imageBytes = BinaryData.FromBytes(Convert.FromBase64String(dto.Base64Bytes));
        return new FoundImage(dto.FileName, dto.Caption, imageBytes, dto.ContentType);
    }

    public async IAsyncEnumerable<string> AnswerAsync(string question, FoundImage image, [EnumeratorCancellation] CancellationToken ct)
    {
        var message = new UserChatMessage(
            ChatMessageContentPart.CreateTextPart(question),
            ChatMessageContentPart.CreateImagePart(image.Bytes, image.ContentType));
        var messages = new ChatMessage[] { new SystemChatMessage(Instructions), message };

        await foreach (var update in clients.ChatClient.CompleteChatStreamingAsync(messages, cancellationToken: ct))
            foreach (var part in update.ContentUpdate)
                yield return part.Text;
    }

    private sealed record ImageSearchDto(string FileName, string Caption, string Base64Bytes, string ContentType);
}
