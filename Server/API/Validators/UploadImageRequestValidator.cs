using FastEndpoints;
using FluentValidation;
using Server.API.Routes.Internal.Image;
using Server.Enums;

namespace Server.API.Validators;

public class UploadImageRequestValidator : Validator<UploadImageRequest>
{
    public UploadImageRequestValidator()
    {
        RuleFor(x => x.PresetsToGenerate)
            .Cascade(CascadeMode.Stop)
            .NotNull().WithMessage("Minst en bildmall måste anges.")
            .NotEmpty().WithMessage("Minst en bildmall måste anges.");
        
        RuleFor(x => x.Alt)
            .NotNull().WithMessage("Alt-texten måste anges.")
            .NotEmpty().WithMessage("Alt-texten måste anges.")
            .MaximumLength(200).WithMessage("Alt-texten får inte överskrida 200 tecken.");

        RuleFor(x => x.File)
            .NotNull().WithMessage("Bildfil krävs.")
            .Must(file => file.ContentType.StartsWith("image/")).WithMessage("Uppladdad fil måste vara en bild.")
            .Must(file => file.Size < 1024*1024*10).WithMessage("Uppladdad fil måste vara mindre än 10 MB."); 

        RuleFor(x => x)
            .Must(StorageHasAvailableSpace)
            .WithMessage("Det finns inte tillräckligt med lagringsutrymme för att ladda upp bilden.")
            .WithName("InsufficientStorageSpace");    
        
        RuleForEach(x => x.PresetsToGenerate)
            .Must(preset =>
                !string.IsNullOrWhiteSpace(preset) &&
                Enum.TryParse<ImagePresetType>(preset, true, out var parsed) &&
                Enum.IsDefined(parsed))
            .WithMessage("En eller flera av de valda bildmallarna är felaktiga.");
        
        RuleFor(x => x)
            .Must(HasValidFileTypeForImageType)
            .WithMessage("Endast SVG bilder är tillåtna för ikoner, och SVG bilder är inte tillåtna för andra bildmallar.")
            .WithName("WrongFileTypeForImagePreset");
        
        RuleFor(x => x)
            .Must(AllowedFileTypes)
            .WithMessage("Endast JPEG, PNG och SVG är tillåtna filtyper.")
            .WithName("InvalidFileType");
    }

    private static bool HasValidFileTypeForImageType(UploadImageRequest request)
    {
        bool hasValidFileType = false;

        foreach (string preset in request.PresetsToGenerate)
        {
            if (!Enum.TryParse(preset, true, out ImagePresetType presetType))
                return false;
        
            string extension = Path.GetExtension(request.File.Name).ToLowerInvariant();
            string contentType = request.File.ContentType.ToLowerInvariant();

            bool isSvg = extension == ".svg" || contentType == "image/svg+xml";

            if (presetType == ImagePresetType.Icon)
                return isSvg;
            
            hasValidFileType = !isSvg && contentType.StartsWith("image/");
        }
        
        
        return hasValidFileType;
    }

    private static bool AllowedFileTypes(UploadImageRequest request)
    {
        string[] allowedTypes = ["image/jpeg", "image/png", "image/svg+xml"];
        return allowedTypes.Contains(request.File.ContentType.ToLowerInvariant());
    }

    private static bool StorageHasAvailableSpace(UploadImageRequest request)
    {
        foreach (var d in DriveInfo.GetDrives())
        {
            if (d.IsReady)
            {
                long availableSpace = d.AvailableFreeSpace;
                long totalSpace = d.TotalSize;
                long fileSize = request.File.Size;

                if (availableSpace < fileSize && availableSpace < totalSpace * 0.1) // Less than 10% free space
                    return false;
            }
        }
        return true;
    }
}