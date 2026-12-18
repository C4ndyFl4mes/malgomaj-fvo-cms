using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Server.API.Exceptions;
using Server.Services;

namespace Server.API.Routes.Internal.Image.Remove;

public class ImageRemoveData(ImageStorageService storageService, IAuthorizationService authorization)
{
    public async Task RemoveAsync(ClaimsPrincipal user, Guid imageId, CancellationToken ct)
    {
        AuthorizationResult result = await authorization.AuthorizeAsync(user, "InternalUsers");
        if (!result.Succeeded)
            throw new UnauthorizedException("Du har inte tillgång till denna operation.");

        await storageService.DeleteOriginalImageAsync(imageId, ct);
    }
}