using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Server.API.Exceptions;
using Server.Services;

namespace Server.API.Routes.Internal.Image.Upload;

public class ImageUploadData(ImageProcessingService processingService, IAuthorizationService authorization)
{
    public async Task UploadImageAsync(ClaimsPrincipal user, UploadImageRequest request, CancellationToken ct)
    {
        AuthorizationResult result = await authorization.AuthorizeAsync(user, "InternalUsers");
        if (!result.Succeeded)
            throw new UnauthorizedException("Du har inte tillgång till denna operation.");

        await processingService.InitiateAsync(request, ct);
    }
}