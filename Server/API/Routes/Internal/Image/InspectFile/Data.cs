using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Server.API.Data;
using Server.API.Entities;
using Server.API.Exceptions;
using Server.Enums;
using Server.Utils;

namespace Server.API.Routes.Internal.Image.InspectFile;

public class InspectImageFileData(
    AppDbContext ctx,
    IAuthorizationService authorization)
{
    public async Task<InspectFileModel> InspectFileAsync(ClaimsPrincipal user, Guid imageId, CancellationToken ct)
    {
        AuthorizationResult result = await authorization.AuthorizeAsync(user, "InternalUsers");
        if (!result.Succeeded)
            throw new UnauthorizedException("Du har inte tillgång till denna operation.");

        ImageOriginalEntity imageOriginal = await ctx.ImageOriginals
            .AsNoTracking()
            .Include(i => i.Variants)
            .FirstOrDefaultAsync(i => i.Id == imageId, ct) ??
            throw new NotFoundException("Hittade inte bilden i databasen.");
        
        Dictionary<ImagePresetType, string> imagePresetsAndTheirTotalFileSizes = imageOriginal.Variants
            .GroupBy(v => v.Type)
            .ToDictionary(
                g => g.Key,
                g => FileSizeFormatter.ToKilobytes(g.Sum(v => v.SizeBytes))
            );
        
        return new()
        {
            ImageId = imageOriginal.Id,
            FileName = imageOriginal.FileName,
            Alt = imageOriginal.Alt,
            IsIcon = imageOriginal.Variants.Any(v => v.Type == ImagePresetType.Icon),
            UploadedAt = imageOriginal.UploadedAt,
            OriginalFileSize = FileSizeFormatter.ToKilobytes(imageOriginal.SizeBytes),
            ImagePresetsAndTheirFileSizes = imagePresetsAndTheirTotalFileSizes
        };
    }
}