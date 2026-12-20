using System.ComponentModel;
using Agents.Domain.Infrastructure;
using Knowledge.Domain.Models;
using Knowledge_MCP_Server.Infrastructure;
using ModelContextProtocol.Server;
using OpenAI.Images;

namespace Knowledge_MCP_Server.Services;

public sealed record ImageSearchToolResult(
    string FileName,
    string Caption,
    string Base64Bytes,
    string ContentType);

[McpServerToolType]
public sealed class ImageTools(
    FoundryClients clients,
    ImageKnowledge images,
    KnowledgeSearch search,
    BlobStore blobs,
    UserContext userContext)
{
    private const double MinRerankerScore = 1.0;

    [McpServerTool(Name = "GenerateImage")]
    [Description("Creates a new image from a detailed description. Returns the link of the image.")]
    public async Task<string> GenerateImageAsync(
        [Description("A detailed English description: subject, style, colors, composition.")] string prompt,
        CancellationToken ct = default)
    {
        var options = new ImageGenerationOptions { Size = GeneratedImageSize.W1024xH1024 };
        GeneratedImage image = await clients.ImageClient.GenerateImageAsync(prompt, options, ct);

        // Write in the Blob Storage and indexing in Azure AI Search
        var fileName = $"generated-{Guid.NewGuid():N}.png";
        await images.IndexAsync(fileName, image.ImageBytes.ToArray(), "image/png", userContext.UserId, ct);

        return $"/api/images/{fileName}";
    }

    [McpServerTool(Name = "FindImage")]
    [Description("Finds the most relevant image in the company's library and returns its content.")]
    public async Task<ImageSearchToolResult?> FindImageAsync(
        [Description("The search query describing the image to find.")] string question,
        CancellationToken ct = default)
    {
        // Security Trimming -> UserContext (filter via groups and user ID from token JWT)
        var securityFilter = userContext.BuildSecurityFilter(onlyImages: true);
        var hits = await search.SearchAsync(question, RetrievalMode.Semantic, 1, ct, filter: securityFilter);


        var hit = hits.FirstOrDefault(h => h.RerankerScore >= MinRerankerScore);
        if (hit is null) return null;

        var blob = await blobs.DownloadAsync(hit.FileName, ct);
        if (blob is null) return null;

        var bytes = await BinaryData.FromStreamAsync(blob.Content, ct);
        return new ImageSearchToolResult(
            hit.FileName,
            hit.Content,
            Convert.ToBase64String(bytes.ToArray()),
            blob.ContentType);
    }

}
