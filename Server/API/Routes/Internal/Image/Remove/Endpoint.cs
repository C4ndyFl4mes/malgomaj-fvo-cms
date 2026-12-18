using FastEndpoints;
using Server.API.Exceptions;

namespace Server.API.Routes.Internal.Image.Remove;

public class ImageRemoveEndpoint(ImageRemoveData data) : EndpointWithoutRequest<ImageMessageResponse>
{
    public override void Configure()
    {
        Delete("/api/image/{imageId}");
        Policies("InternalUsers");
    }

    public override async Task<ImageMessageResponse> ExecuteAsync(CancellationToken ct)
    {
        string imageId = Route<string>("imageId", isRequired: true) ??
            throw new BadRequestException("ImageId måste anges.");
        
        if (!Guid.TryParse(imageId, out Guid id))
            throw new BadRequestException("Misslyckades med att parsa imageId.");
        
        await data.RemoveAsync(HttpContext.User, id, ct);

        return new()
        {
            Message = $"Raderingen av bilden med ID:[{id}] lyckades."
        };
    }
}