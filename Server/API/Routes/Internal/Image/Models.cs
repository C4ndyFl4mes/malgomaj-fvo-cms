using Microsoft.AspNetCore.Http;
using Server.Enums;

namespace Server.API.Routes.Internal.Image;

public record UploadImageRequest
{
    public string? ImageId { get; set; }
    public required string[] PresetsToGenerate { get; set; }
    public required string Alt { get; set; }
    public required string FileName { get; set; }
    public IFormFile? File { get; set; }
}

public record ImageMessageResponse
{
    public required string Message { get; set; }
}

public record ListFilesResponse
{
    public required Pagination Pagination { get; set; }
    public required string TotalFileSizeOfOriginalImagesOnDisk { get; set; }
    public required string TotalFileSizeOfVariantsOnDisk { get; set; }
    public required string AvailableDiskSpace { get; set; }
    public required List<FileItemModel> Files { get; set; }
}

public record FileItemModel
{
    public required Guid ImageId { get; set; }
    public required string FileName { get; set; }
    public required string FileSizesOfVariantsTotal { get; set; }
    public required DateTime UploadedAt { get; set; }
    public required bool IsIcon { get; set; }
}

public record Pagination
{
    public int PageNumber { get; set; } = 1;
    public int ItemsPerPage { get; set; } = 20;
    public int TotalPages { get; set; } = 1;
    public int TotalItems { get; set; } = 0;
    public bool HasNextPage { get; set; } = false;
}

public record InspectFileModel
{
    public required Guid ImageId { get; set; }
    public required string FileName { get; set; }
    public required string Alt { get; set; }
    public required bool IsIcon { get; set; }
    public required string OriginalFileSize { get; set; }
    public required Dictionary<ImagePresetType, string> ImagePresetsAndTheirFileSizes { get; set; }
    public required DateTime UploadedAt { get; set; }
}