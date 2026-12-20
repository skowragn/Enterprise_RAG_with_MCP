using Microsoft.AspNetCore.Mvc;
using Knowledge_MCP_Server.Infrastructure;
using Knowledge_MCP_Server.Services;

namespace Knowledge_MCP_Server.Controllers;

[ApiController]
[Route("api/images")]
public sealed class ImageController(ImageKnowledge images, BlobStore blobs, UserContext userContext) : ControllerBase
{
    private const long MaxBytes = 4 * 1024 * 1024;

    /// <summary>Uploads an image. A vision model describes it, and the description is indexed.</summary>
    [HttpPost]
    public async Task<IActionResult> Upload(IFormFile file, CancellationToken ct)
    {
        var fileName = Path.GetFileName(file.FileName);
        if (!ImageKnowledge.Extensions.Contains(Path.GetExtension(fileName).ToLowerInvariant()))
            return BadRequest("Only .png, .jpg, .jpeg and .webp images are supported.");
        if (file.Length > MaxBytes)
            return BadRequest("The image is larger than 4 MB.");

        using var memory = new MemoryStream();
        await file.CopyToAsync(memory, ct);
        return Ok(await images.IndexAsync(fileName, memory.ToArray(), file.ContentType, userContext.UserId,ct));
    }

    /// <summary>Returns an image from Blob Storage, so a client can show it.</summary>
    [HttpGet("{fileName}")]
    public async Task<IActionResult> Get(string fileName, CancellationToken ct)
    {
        var blob = await blobs.DownloadAsync(Path.GetFileName(fileName), ct);
        return blob is null ? NotFound() : File(blob.Content, blob.ContentType);
    }

  }