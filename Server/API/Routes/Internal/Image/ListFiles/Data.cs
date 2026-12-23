using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Server.API.Data;
using Server.API.Exceptions;
using Server.Enums;
using Server.Utils;

namespace Server.API.Routes.Internal.Image.ListFiles;

public class ListImageFilesData(
    AppDbContext ctx,
    IAuthorizationService authorization,
    IWebHostEnvironment env)
{
    public async Task<ListFilesResponse> ListFilesAsync(ClaimsPrincipal user, int pageNumber, CancellationToken ct)
    {
        AuthorizationResult result = await authorization.AuthorizeAsync(user, "InternalUsers");
        if (!result.Succeeded)
            throw new UnauthorizedException("Du har inte tillgång till denna operation.");
        
        var filesWithSizes = await ctx.ImageOriginals
            .AsNoTracking()
            .OrderByDescending(i => i.UploadedAt)
            .Skip((pageNumber - 1) * 20)
            .Take(20)
            .Select(i => new
            {
                ImageId = i.Id,
                FileName = i.FileName,
                UploadedAt = i.UploadedAt,
                VariantSizesTotal = i.Variants.Sum(v => v.SizeBytes),
                IsIcon = i.Variants.Any(v => v.Type == ImagePresetType.Icon)
            })
            .ToListAsync(ct);

        List<FileItemModel> files = filesWithSizes
            .Select(file => new FileItemModel
            {
                ImageId = file.ImageId,
                FileName = file.FileName,
                UploadedAt = file.UploadedAt,
                FileSizesOfVariantsTotal = FileSizeFormatter.ToKilobytes(file.VariantSizesTotal),
                IsIcon = file.IsIcon
            })
            .ToList();

        int totalItems = await ctx.ImageOriginals.CountAsync(ct);
        int totalPages = (int)Math.Ceiling(totalItems / 20.0);
        bool hasNextPage = pageNumber < totalPages;
        long totalOriginalSize = await ctx.ImageOriginals.SumAsync(i => i.SizeBytes, ct);
        long totalVariantSize = await ctx.ImageOriginals.SumAsync(i => i.Variants.Sum(v => v.SizeBytes), ct);

        return new ListFilesResponse
        {
            Files = files,
            Pagination = new()
            {
                PageNumber = pageNumber,
                ItemsPerPage = 20,
                TotalItems = totalItems,
                TotalPages = totalPages,
                HasNextPage = hasNextPage
            },
            TotalFileSizeOfOriginalImagesOnDisk = FileSizeFormatter.ToKilobytes(totalOriginalSize),
            TotalFileSizeOfVariantsOnDisk = FileSizeFormatter.ToKilobytes(totalVariantSize),
            AvailableDiskSpace = GetAvailableDiskSpace()
        };
    }

    private string GetAvailableDiskSpace()
    {
        string directoryToCheck = Path.GetFullPath(Path.Combine(env.WebRootPath, "images"));
        DriveInfo? storageDrive = null;
        int longestMatchingMount = -1;

        foreach (var d in DriveInfo.GetDrives())
        {
            string mountPath = Path.GetFullPath(d.Name);
            if (IsSameOrChildPath(directoryToCheck, mountPath) && mountPath.Length > longestMatchingMount)
            {
                storageDrive = d;
                longestMatchingMount = mountPath.Length;
            }
        }

        if (storageDrive is null)
            throw new InvalidOperationException($"Could not find the filesystem containing the upload directory '{directoryToCheck}'.");

        if (!storageDrive.IsReady)
            throw new InvalidOperationException($"The filesystem containing the upload directory '{directoryToCheck}' is not ready.");

        return FileSizeFormatter.ToKilobytes(storageDrive.AvailableFreeSpace);
    }

    private static bool IsSameOrChildPath(string path, string parentPath)
    {
        string relativePath = Path.GetRelativePath(parentPath, path);
        return relativePath == "." ||
               (!Path.IsPathRooted(relativePath) &&
                relativePath != ".." &&
                !relativePath.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal));
    }
}