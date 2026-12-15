using FastEndpoints;
using FluentValidation;
using Server.API.Routes.Internal.Image;
using Server.Enums;

namespace Server.API.Validators;

public class UploadImageRequestValidator : Validator<UploadImageRequest>
{
    private readonly string _uploadDirectory;

    public UploadImageRequestValidator(IWebHostEnvironment environment)
    {
        _uploadDirectory = Path.GetFullPath(Path.Combine(environment.WebRootPath, "images", "temp"));

        RuleFor(x => x.ImageId)
            .Must(IsValidImageId)
            .WithMessage("ImageId måste vara ett giltigt GUID eller null.");

        RuleFor(x => x.FileName)
            .NotNull().WithMessage("Filnamn måste anges.")
            .NotEmpty().WithMessage("Filnamn måste anges.")
            .Must(fileName => fileName.Length <= 128).WithMessage("Filnamnet får inte vara längre än 128 tecken.");

        RuleFor(x => x.PresetsToGenerate)
            .Cascade(CascadeMode.Stop)
            .NotNull().WithMessage("Minst en bildmall måste anges.")
            .Must(IconMustBeRequestedAlone)
            .WithMessage("Ikon kan inte kombineras med andra bildmallar.");
        
        RuleFor(x => x.Alt)
            .NotNull().WithMessage("Alt-texten måste anges.")
            .NotEmpty().WithMessage("Alt-texten måste anges.")
            .MaximumLength(200).WithMessage("Alt-texten får inte överskrida 200 tecken.");

        RuleFor(x => x.File)
            .Must(file => file is not null && file.ContentType?.StartsWith("image/", StringComparison.OrdinalIgnoreCase) == true)
            .WithMessage("Uppladdad fil måste vara en bild.")
            .Must(file => file is not null && file.Length < 1024*1024*10).WithMessage("Uppladdad fil måste vara mindre än 10 MB.")
            .When(x => x.File is not null);

        RuleFor(x => x)
            .Must(StorageHasAvailableSpace)
            .WithMessage("Det finns inte tillräckligt med lagringsutrymme för att ladda upp bilden.")
            .WithName("InsufficientStorageSpace")
            .When(x => x.File is not null);
        
        RuleForEach(x => x.PresetsToGenerate)
            .Must(IsValidPreset)
            .WithMessage("En eller flera av de valda bildmallarna är felaktiga.");
        
        RuleFor(x => x)
            .Must(HasValidFileTypeForImageType)
            .WithMessage("Endast SVG bilder är tillåtna för ikoner, och SVG bilder är inte tillåtna för andra bildmallar.")
            .WithName("WrongFileTypeForImagePreset")
            .When(x => x.File is not null);
        
        RuleFor(x => x)
            .Must(AllowedFileTypes)
            .WithMessage("Endast JPEG, PNG och SVG är tillåtna filtyper.")
            .WithName("InvalidFileType")
            .When(x => x.File is not null);
    }

    private static bool IsValidImageId(string? imageId)
    {
        if (imageId is null)
            return true;

        if (string.IsNullOrWhiteSpace(imageId))
            return false;

        if (!Guid.TryParse(imageId, out Guid result))
            return false;

        if (result == Guid.Empty)
            return false;

        return true;
    }

    private static bool HasValidFileTypeForImageType(UploadImageRequest request)
    {
        if (request.File is null || request.PresetsToGenerate is null)
            return true;

        string extension = Path.GetExtension(request.File.FileName).ToLowerInvariant();
        string contentType = request.File.ContentType.ToLowerInvariant();
        bool isSvg = extension == ".svg" || contentType == "image/svg+xml";

        if (request.PresetsToGenerate.Length == 0)
            return !isSvg && contentType.StartsWith("image/");

        bool hasValidFileType = false;

        foreach (string preset in request.PresetsToGenerate)
        {
            if (!Enum.TryParse(preset, true, out ImagePresetType presetType))
                return false;

            if (presetType == ImagePresetType.Icon)
                return isSvg;
            
            hasValidFileType = !isSvg && contentType.StartsWith("image/");
        }
        
        
        return hasValidFileType;
    }

    private static bool IconMustBeRequestedAlone(string[] presets)
    {
        bool containsIcon = presets.Any(preset =>
            Enum.TryParse(preset, true, out ImagePresetType presetType) &&
            presetType == ImagePresetType.Icon);

        return !containsIcon || presets.Length == 1;
    }

    private static bool IsValidPreset(string? preset) =>
        !string.IsNullOrWhiteSpace(preset) &&
        Enum.TryParse(preset, true, out ImagePresetType parsed) &&
        Enum.IsDefined(parsed);

    private static bool AllowedFileTypes(UploadImageRequest request)
    {
        if (request.File is null)
            return true;

        string[] allowedTypes = ["image/jpeg", "image/png", "image/svg+xml"];
        return allowedTypes.Contains(request.File.ContentType?.ToLowerInvariant());
    }

    private bool StorageHasAvailableSpace(UploadImageRequest request)
    {
        if (request.File is null)
            return true;

        DriveInfo? storageDrive = null;
        int longestMatchingMount = -1;

        foreach (var d in DriveInfo.GetDrives())
        {
            string mountPath = Path.GetFullPath(d.Name);
            if (IsSameOrChildPath(_uploadDirectory, mountPath) && mountPath.Length > longestMatchingMount)
            {
                storageDrive = d;
                longestMatchingMount = mountPath.Length;
            }
        }

        if (storageDrive is null)
            throw new InvalidOperationException($"Could not find the filesystem containing the upload directory '{_uploadDirectory}'.");

        if (!storageDrive.IsReady)
            throw new InvalidOperationException($"The filesystem containing the upload directory '{_uploadDirectory}' is not ready.");

        return storageDrive.AvailableFreeSpace >= request.File.Length;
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