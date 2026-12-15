using Microsoft.AspNetCore.Http;

namespace Server.API.Routes.Internal.Image;

public record UploadImageRequest
{
    public string? ImageId { get; set; }
    public required string[] PresetsToGenerate { get; set; }
    public required string Alt { get; set; }
    public required string FileName { get; set; }
    public IFormFile? File { get; set; }
}

public record UploadImageResponse
{
    public required string Message { get; set; }
}