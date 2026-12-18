using FastEndpoints;
using Server.API.Exceptions;

namespace Server.API.Routes.Internal.Image.InspectFile;

public class InspectImageFileEndpoint(InspectImageFileData data) : EndpointWithoutRequest<InspectFileModel>
{
    public override void Configure()
    {
        Get("/api/image/{imageId}");
        Policies("InternalUsers");
    }

    public override async Task<InspectFileModel> ExecuteAsync(CancellationToken ct)
    {
        string imageIdString = Route<string>("imageId", isRequired: true) ??
            throw new BadRequestException("Bild ID:et måste anges.");
        
        if (!Guid.TryParse(imageIdString, out Guid imageId) || Guid.Empty == imageId)
            throw new BadRequestException("Bildens ID är felaktig.");
        
        return await data.InspectFileAsync(HttpContext.User, imageId, ct);
    }
}