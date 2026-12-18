using FastEndpoints;

namespace Server.API.Routes.Internal.Image.Upload;

public class UploadIamgeEndpont(ImageUploadData data) : Endpoint<UploadImageRequest, ImageMessageResponse>
{
    public override void Configure()
    {
        Post("/api/image/upload");
        AllowFileUploads();
        Policies("InternalUsers");
    }

    public override async Task<ImageMessageResponse> ExecuteAsync(UploadImageRequest request, CancellationToken ct)
    {
        await data.UploadImageAsync(HttpContext.User, request, ct);

        return new()
        {
            Message = $"Uppladningen eller uppdateringen av {request.FileName} lyckades."  
        };
    }
}