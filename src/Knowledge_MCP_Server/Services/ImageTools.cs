using System.ComponentModel;
using Knowledge.Domain.Models;
using Knowledge_MCP_Server.Infrastructure;
using ModelContextProtocol.Server;
using OpenAI.Images;
using Agents.Domain.Infrastructure;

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
    IHttpContextAccessor httpContext)
{
    private const double MinRerankerScore = 1.0;

    [McpServerTool(Name = "GenerateImage")]
    [Description("Creates a new image from a detailed description. Returns the link of the image.")]
    public async Task<string> GenerateImageAsync(
        [Description("A detailed English description: subject, style, colors, composition.")] string prompt,
        CancellationToken ct = default)
    {
        // Pobieramy ID użytkownika z tokenu JWT (przyda się, gdy dodasz pole ownerId do indeksu)
        var userId = httpContext.HttpContext?.User.FindFirst("oid")?.Value;

        var options = new ImageGenerationOptions { Size = GeneratedImageSize.W1024xH1024 };
        GeneratedImage image = await clients.ImageClient.GenerateImageAsync(prompt, options, ct);

        // Zapisujemy w Blob Storage i indeksujemy w Azure AI Search
        var fileName = $"generated-{Guid.NewGuid():N}.png";
        await images.IndexAsync(fileName, image.ImageBytes.ToArray(), "image/png", ct);

        return $"/api/images/{fileName}";
    }

    [McpServerTool(Name = "FindImage")]
    [Description("Finds the most relevant image in the company's library and returns its content.")]
    public async Task<ImageSearchToolResult?> FindImageAsync(
        [Description("The search query describing the image to find.")] string question,
        CancellationToken ct = default)
    {
        // Miejsce na Security Trimming (filtrowanie po grupach/ID użytkownika z tokenu JWT)
        var filter = BuildSecurityFilter();

        var hits = await search.SearchAsync(question, RetrievalMode.Semantic, 1, ct, filter: filter);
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

    private string BuildSecurityFilter()
    {
        // Na razie filtruje tylko po obrazach; docelowo dokleisz tu np. uprawnienia z httpContext.HttpContext?.User
        return "isImage eq true";
    }
}
