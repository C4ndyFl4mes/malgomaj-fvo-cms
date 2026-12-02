using Microsoft.AspNetCore.Components.Forms;

namespace Server.API.Routes.Internal.Image;

public record UploadImageRequest
{
    public required string[] PresetsToGenerate { get; set; }
    public required string Alt { get; set; }
    public required IBrowserFile File { get; set; }
}