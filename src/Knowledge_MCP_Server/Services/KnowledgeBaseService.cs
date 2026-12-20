using Azure.Search.Documents;
using Knowledge_MCP_Server.Infrastructure;
using Knowledge.Domain.Models;

namespace Knowledge_MCP_Server.Services;

 /// <summary>Uploads documents to Blob Storage with owner metadata, and reports their indexing status.</summary>
public sealed class KnowledgeBaseService(BlobStore blobs, SearchIndexes indexes, ILogger<KnowledgeBaseService> logger)
{
    public async Task<UploadResult> UploadAsync(IFormFile file, string? ownerId, CancellationToken ct)
    {
        var fileName = Path.GetFileName(file.FileName);
        if (!SearchIndexes.SupportedExtensions.Contains(Path.GetExtension(fileName).ToLowerInvariant()))
            return new UploadResult(fileName, file.Length, "rejected", "Unsupported file type.");

        var metadata = new Dictionary<string, string>
        {
            ["ownerId"] = ownerId ?? "public"
        };

        await using var stream = file.OpenReadStream();
        await blobs.UploadAsync(fileName, stream, file.ContentType, ct, metadata);

        // Don't wait for the schedule: ask the indexer to run now.
        await indexes.RunIndexerAsync(ct);
        logger.LogInformation("Uploaded {FileName} for owner {OwnerId}, indexer started", fileName, metadata["ownerId"]);
        return new UploadResult(fileName, file.Length, "processing");
    }


    public async Task<IReadOnlyList<DocumentInfo>> ListAsync(string? userId, CancellationToken ct)
    {
        // Chunks per file, straight from the index, with one facet query.
        var options = new SearchOptions { Size = 0, Facets = { "fileName,count:1000" } };
        var response = await indexes.Knowledge.SearchAsync<KnowledgeChunk>("*", options, ct);
        var chunks = new Dictionary<string, int>();
        if (response.Value.Facets.TryGetValue("fileName", out var facets))
            foreach (var facet in facets) chunks[facet.Value.ToString()!] = (int)(facet.Count ?? 0);

        var files = await blobs.ListAsync(ct);

        return files
            .Where(blob =>
            {
                // Show only files/docs belongs to user and marjed as public
                blob.Metadata.TryGetValue("ownerId", out var owner);
                return owner == userId || owner == "public";
            })
            .Select(blob =>
            {
                var count = chunks.GetValueOrDefault(blob.Name);
                return new DocumentInfo(blob.Name, blob.Properties.ContentLength ?? 0,
                    blob.Properties.LastModified ?? DateTimeOffset.MinValue, count, count > 0 ? "indexed" : "processing");
            })
            .ToList();
    }
}