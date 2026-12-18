using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Server.API.Data;
using Server.API.Exceptions;

namespace Server.API.Routes.Internal.Image.ListFiles;

public class ListImageFilesData(AppDbContext ctx, IAuthorizationService authorization, IWebHostEnvironment env)
{
    public async Task<ListFilesResponse> ListFilesAsync(ClaimsPrincipal user, int pageNumber, CancellationToken ct)
    {
        AuthorizationResult result = await authorization.AuthorizeAsync(user, "InternalUsers");
        if (!result.Succeeded)
            throw new UnauthorizedException("Du har inte tillgång till denna operation.");
        
        List<FileItemModel> files = await ctx.ImageOriginals
            .AsNoTracking()
            .Include(i => i.Variants)
            .OrderByDescending(i => i.UploadedAt)
            .Skip((pageNumber - 1) * 20)
            .Take(20)
            .Select(i => new FileItemModel
            {
                ImageId = i.Id,
                FileName = i.FileName,
                UploadedAt = i.UploadedAt,
                FileSizesOfVariantsTotal = i.Variants.Sum(v => v.SizeBytes).ToString("N0")
            })
            .ToListAsync(ct);

        int totalItems = await ctx.ImageOriginals.CountAsync(ct);
        int totalPages = (int)Math.Ceiling(totalItems / 20.0);
        bool hasNextPage = pageNumber < totalPages;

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
            TotalFileSizeOfOriginalImagesOnDisk = (await ctx.ImageOriginals.SumAsync(i => i.SizeBytes, ct)).ToString(),
            TotalFileSizeOfVariantsOnDisk = (await ctx.ImageOriginals.SumAsync(i => i.Variants.Sum(v => v.SizeBytes), ct)).ToString(),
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

        return storageDrive.AvailableFreeSpace.ToString("N0");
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