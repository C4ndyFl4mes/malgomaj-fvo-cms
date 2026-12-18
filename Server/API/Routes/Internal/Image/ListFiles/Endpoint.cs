using FastEndpoints;
using Server.API.Exceptions;

namespace Server.API.Routes.Internal.Image.ListFiles;

public class ListFilesEndpoint(ListImageFilesData data) : EndpointWithoutRequest<ListFilesResponse>
{
    public override void Configure()
    {
        Get("/api/images/{pageNumber}");
        Policies("InternalUsers");
    }

    public override async Task<ListFilesResponse> ExecuteAsync(CancellationToken ct)
    {
        string pageNumberString = Route<string>("pageNumber", isRequired: true) ??
            throw new BadRequestException("Sidnummer måste anges.");
        
        if (!int.TryParse(pageNumberString, out int pageNumber))
            throw new BadRequestException("Kunde inte parsa sidnummret till ett heltal.");

        return await data.ListFilesAsync(HttpContext.User, pageNumber, ct);
    }
}