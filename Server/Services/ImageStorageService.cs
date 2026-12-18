using Microsoft.EntityFrameworkCore;
using Server.API.Data;
using Server.API.Entities;
using Server.API.Exceptions;
using Server.Enums;
using Server.Models;
using Server.Utils;

namespace Server.Services;

// Note: the images will be moved from temp/ to their permanent place after the representations has been added to the database.
// If this fails, a transaction will revoke the changes in the database and the files in temp/ fill be removed.

public class ImageStorageService(AppDbContext ctx, IWebHostEnvironment env)
{
    private readonly string _rootPath = env.WebRootPath;

    public async Task StoreAsync(Stream content, string path, CancellationToken ct)
    {
        string fileTempPath = Path.Combine(_rootPath, "images", "temp", path);
        string? directory = Path.GetDirectoryName(fileTempPath) ?? throw new InvalidOperationException("The image storage path must have a parent directory.");
        Directory.CreateDirectory(directory);

        if (content.CanSeek)
            content.Position = 0;

        await using FileStream fileStream = File.Create(fileTempPath);
        await content.CopyToAsync(fileStream, ct);
    }

    public async Task PrepareTemporaryCopyAsync(Guid imageId, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        string temporaryDirectory = Path.Combine(_rootPath, "images", "temp", imageId.ToString("N"));
        string permanentDirectory = Path.Combine(_rootPath, "images", imageId.ToString("N"));

        await CleanupTemporaryAsync(imageId, ct);
        if (!Directory.Exists(permanentDirectory))
            throw new NotFoundException("Kunde inte hitta original bilden.");

        Directory.CreateDirectory(temporaryDirectory);
        await CopyDirectoryAsync(permanentDirectory, temporaryDirectory, ct);
    }

    public Task CleanupTemporaryAsync(Guid imageId, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        string temporaryDirectory = Path.Combine(_rootPath, "images", "temp", imageId.ToString("N"));
        if (Directory.Exists(temporaryDirectory))
            Directory.Delete(temporaryDirectory, true);

        return Task.CompletedTask;
    }

    public Stream OpenOriginalReadStream(Guid imageId, bool isIcon)
    {
        string fileName = isIcon ? "icon.svg" : "original.jpg";
        string originalPath = Path.Combine(_rootPath, "images", imageId.ToString("N"), fileName);

        if (!File.Exists(originalPath))
            throw new NotFoundException("Kunde inte hitta originalbildens fil.");

        return new FileStream(
            originalPath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 81920,
            useAsync: true);
    }

    public async Task UpdateOriginalMetadataAsync(Guid imageId, string fileName, string alt, CancellationToken ct)
    {
        ImageOriginalEntity imageOriginal = await ctx.ImageOriginals
            .FirstOrDefaultAsync(image => image.Id == imageId, ct) ??
            throw new NotFoundException("Kunde inte hitta original bilden.");

        imageOriginal.FileName = fileName;
        imageOriginal.Alt = alt;
        await ctx.SaveChangesAsync(ct);
    }

    public Task CommitTemporaryAsync(Guid imageId, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        string temporaryDirectory = Path.Combine(_rootPath, "images", "temp", imageId.ToString("N"));
        string permanentDirectory = Path.Combine(_rootPath, "images", imageId.ToString("N"));

        if (!Directory.Exists(temporaryDirectory))
            throw new InvalidOperationException("The temporary image directory does not exist.");

        if (Directory.Exists(permanentDirectory))
            Directory.Delete(permanentDirectory, true);

        Directory.Move(temporaryDirectory, permanentDirectory);
        return Task.CompletedTask;
    }

    public Task DeleteTemporaryVariantAsync(Guid imageId, VariantModel variant, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        string imageDirectory = Path.Combine(_rootPath, "images", "temp", imageId.ToString("N"));
        string filePath;

        if (variant.PresetConfig.Type == ImagePresetType.Icon)
        {
            filePath = Path.Combine(imageDirectory, "icon.svg");
        }
        else
        {
            string extension = variant.Format switch
            {
                ImageFormatType.Avif => "avif",
                ImageFormatType.Webp => "webp",
                ImageFormatType.Jpeg => "jpg",
                _ => throw new ArgumentOutOfRangeException(nameof(variant), variant.Format, "Okänt bild format.")
            };
            filePath = Path.Combine(
                imageDirectory,
                variant.PresetConfig.Type.ToString(),
                $"{variant.Purpose}.{extension}");
        }

        if (File.Exists(filePath))
            File.Delete(filePath);

        if (variant.PresetConfig.Type != ImagePresetType.Icon)
        {
            string? presetDirectory = Path.GetDirectoryName(filePath);
            if (presetDirectory is not null &&
                Directory.Exists(presetDirectory) &&
                !Directory.EnumerateFileSystemEntries(presetDirectory).Any())
                Directory.Delete(presetDirectory);
        }

        return Task.CompletedTask;
    }

    public Task DeleteTemporaryIconAsync(Guid imageId, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        string iconPath = Path.Combine(_rootPath, "images", "temp", imageId.ToString("N"), "icon.svg");

        if (File.Exists(iconPath))
            File.Delete(iconPath);

        return Task.CompletedTask;
    }

    public async Task<List<VariantModel>> IdentifyRequiredProcessingAsync(Guid imageId, List<ImagePresetModel> presetConfigs, CancellationToken ct)
    {
        ImageOriginalEntity imageOriginal = await ctx.ImageOriginals
            .Include(image => image.Variants)
            .FirstOrDefaultAsync(image => image.Id == imageId, ct) ??
            throw new NotFoundException("Kunde inte hitta original bilden.");

        List<ImagePresetModel> desiredPresets = NormalizePresetConfigs(presetConfigs);
        List<ImagePresetModel> currentPresetConfigs = imageOriginal.Variants
            .Select(variant => ImagePresets.All[variant.Type])
            .DistinctBy(preset => preset.Type)
            .ToList();

        bool isConsistent = await CheckConsistencyAsync(imageId, currentPresetConfigs, ImageStorageLocation.Permanent, ct);
        if (isConsistent && currentPresetConfigs.Select(pc => pc.Type).Order().SequenceEqual(desiredPresets.Select(pc => pc.Type).Order()))
            return [];

        List<ExpectedVariant> desiredVariants = CreateExpectedVariants(desiredPresets);
        HashSet<VariantKey> desiredKeys = desiredVariants.Select(variant => variant.Key).ToHashSet();
        HashSet<VariantKey> currentKeys = imageOriginal.Variants
            .Select(variant => new VariantKey(variant.Type, variant.Purpose, variant.Format))
            .ToHashSet();
        List<VariantModel> changes = [];

        foreach (ImageVariantEntity currentVariant in imageOriginal.Variants)
        {
            VariantKey key = new(currentVariant.Type, currentVariant.Purpose, currentVariant.Format);
            bool isDesired = desiredKeys.Contains(key);

            if (isConsistent && isDesired)
            {
                changes.Add(new()
                {
                    ImageId = imageId,
                    VariantId = currentVariant.Id,
                    PresetConfig = ImagePresets.All[currentVariant.Type],
                    Purpose = currentVariant.Purpose,
                    Format = currentVariant.Format,
                    Action = VariantAction.Keep
                });
            }
            else if (!isDesired)
            {
                changes.Add(new()
                {
                    ImageId = imageId,
                    VariantId = currentVariant.Id,
                    PresetConfig = ImagePresets.All[currentVariant.Type],
                    Purpose = currentVariant.Purpose,
                    Format = currentVariant.Format,
                    Action = VariantAction.Delete
                });
            }
        }

        foreach (ExpectedVariant desiredVariant in desiredVariants)
        {
            if (isConsistent && currentKeys.Contains(desiredVariant.Key))
                continue;

            changes.Add(new()
            {
                ImageId = imageId,
                PresetConfig = desiredVariant.PresetConfig,
                Purpose = desiredVariant.Purpose,
                Format = desiredVariant.Format,
                Action = VariantAction.Add
            });
        }

        return changes;
    }

    public async Task AddRepresentationsAsync(List<ImageRepresentationModel> imageRepresentations, CancellationToken ct)
    {
        if (imageRepresentations.Count == 0)
            return;

        if (imageRepresentations.Any(item => !item.IsOriginal && !item.PresetType.HasValue))
            throw new ArgumentException("A variant representation must specify its preset type.", nameof(imageRepresentations));

        if (imageRepresentations
                .Where(item => item.PresetType.HasValue)
                .Select(item => new VariantKey(item.PresetType!.Value, item.Purpose, item.Format))
                .Distinct()
                .Count() != imageRepresentations.Count(item => item.PresetType.HasValue))
            throw new ArgumentException("A representation batch cannot contain duplicate variants.", nameof(imageRepresentations));

        Guid[] imageIds = imageRepresentations.Select(item => item.ImageId).Distinct().ToArray();
        if (imageIds.Length != 1)
            throw new ArgumentException("Representations in one operation must belong to one image.", nameof(imageRepresentations));

        Guid imageId = imageIds[0];
        ImageRepresentationModel[] originalRepresentations = imageRepresentations.Where(item => item.IsOriginal).ToArray();
        if (originalRepresentations.Length > 1)
            throw new ArgumentException("Only one original representation can be added per image.", nameof(imageRepresentations));

        ImageOriginalEntity? imageOriginal = await ctx.ImageOriginals.FirstOrDefaultAsync(image => image.Id == imageId, ct);
        if (originalRepresentations.Length == 1)
        {
            ImageRepresentationModel original = originalRepresentations[0];
            string fileName = original.Filename ?? throw new ArgumentException("Original filename is required.", nameof(imageRepresentations));
            string alt = original.Alt ?? throw new ArgumentException("Original alt text is required.", nameof(imageRepresentations));

            if (imageOriginal is null)
            {
                imageOriginal = new ImageOriginalEntity
                {
                    Id = imageId,
                    FileName = fileName,
                    Format = original.Format,
                    Alt = alt,
                    OriginalWidth = Math.Max(1, original.Width),
                    OriginalHeight = Math.Max(1, original.Height),
                    SizeBytes = original.SizeBytes,
                    UploadedAt = DateTime.UtcNow
                };
                ctx.ImageOriginals.Add(imageOriginal);
            }
            else
            {
                imageOriginal.FileName = fileName;
                imageOriginal.Format = original.Format;
                imageOriginal.Alt = alt;
                imageOriginal.OriginalWidth = Math.Max(1, original.Width);
                imageOriginal.OriginalHeight = Math.Max(1, original.Height);
                imageOriginal.SizeBytes = original.SizeBytes;
            }
        }

        if (imageOriginal is null)
            throw new NotFoundException("Kunde inte hitta original bilden.");

        List<ImageVariantEntity> existingVariants = await ctx.ImageVariants
            .Where(variant => variant.OriginalImageId == imageId)
            .ToListAsync(ct);

        foreach (ImageRepresentationModel representation in imageRepresentations.Where(item => item.PresetType.HasValue))
        {
            ImagePresetType presetType = representation.PresetType!.Value;
            ImageVariantEntity? existingVariant = existingVariants.FirstOrDefault(variant =>
                variant.Type == presetType &&
                variant.Purpose == representation.Purpose &&
                variant.Format == representation.Format);

            if (existingVariant is null)
            {
                ctx.ImageVariants.Add(new ImageVariantEntity
                {
                    OriginalImageId = imageId,
                    OriginalImage = imageOriginal,
                    Type = presetType,
                    Purpose = representation.Purpose,
                    Format = representation.Format,
                    Width = representation.Width,
                    Height = representation.Height,
                    SizeBytes = representation.SizeBytes
                });
            }
            else
            {
                existingVariant.Width = representation.Width;
                existingVariant.Height = representation.Height;
                existingVariant.SizeBytes = representation.SizeBytes;
            }
        }

        await ctx.SaveChangesAsync(ct);
    }

    public async Task RemoveVariantsAsync(List<VariantModel> variants, CancellationToken ct)
    {
        VariantModel[] requestedRemovals = variants.Where(variant => variant.Action == VariantAction.Delete).ToArray();
        if (requestedRemovals.Length == 0)
            return;

        if (requestedRemovals.Any(variant => !variant.VariantId.HasValue))
            throw new ArgumentException("Every deletion must identify its database variant.", nameof(variants));

        Guid[] variantIds = requestedRemovals.Select(variant => variant.VariantId!.Value).Distinct().ToArray();
        Dictionary<Guid, Guid> requestedVariantImageIds = requestedRemovals
            .GroupBy(variant => variant.VariantId!.Value)
            .ToDictionary(
                group => group.Key,
                group => group.Select(variant => variant.ImageId).Distinct().Single());
        List<ImageVariantEntity> existingVariants = await ctx.ImageVariants
            .Where(variant => variantIds.Contains(variant.Id))
            .ToListAsync(ct);

        if (existingVariants.Count != variantIds.Length)
            throw new NotFoundException("One or more image variants to delete could not be found.");

        if (existingVariants.Any(entity =>
                !requestedVariantImageIds.TryGetValue(entity.Id, out Guid imageId) ||
                imageId != entity.OriginalImageId))
            throw new ArgumentException("A variant ID does not belong to the requested image.", nameof(variants));

        List<string> filePaths = existingVariants
            .Select(GetPermanentVariantPath)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        ctx.ImageVariants.RemoveRange(existingVariants);
        await ctx.SaveChangesAsync(ct);

        foreach (string filePath in filePaths)
        {
            if (File.Exists(filePath))
                File.Delete(filePath);
        }

        foreach (string? directory in filePaths.Select(Path.GetDirectoryName).Distinct(StringComparer.Ordinal))
        {
            if (directory is not null && Directory.Exists(directory) && !Directory.EnumerateFileSystemEntries(directory).Any())
                Directory.Delete(directory);
        }
    }



    public async Task DeleteOriginalImageAsync(Guid imageId, CancellationToken ct)
    {
        ImageOriginalEntity? imageOriginal = await ctx.ImageOriginals.Include(i => i.Variants).FirstOrDefaultAsync(i => i.Id == imageId, ct);

        string imageDirectory = Path.Combine(_rootPath, "images", imageId.ToString("N"));
        if (!Directory.Exists(imageDirectory) || imageOriginal is null)
            throw new NotFoundException("Kunde inte hitta bilden i databasen eller i filsystemet.");

        string originalFilePath = Path.Combine(imageDirectory, "original.jpg");
        string iconFilePath = Path.Combine(imageDirectory, "icon.svg");
        List<ImageVariantEntity> imageVariants = imageOriginal.Variants.ToList();

        if (File.Exists(originalFilePath))
        {
            bool hasOtherVariants = false;
            for (int i = 0; i < imageVariants.Count; i++)
            {
                if (imageVariants[i].Type != ImagePresetType.Thumbnail)
                    hasOtherVariants = true;
            }

            if (Directory.GetDirectories(imageDirectory).Length > 1 || hasOtherVariants)
                throw new BadRequestException("Kan inte radera original bilden på grund av att det finns varianter kvar.");
            
            Directory.Delete(imageDirectory);
            ctx.Remove(imageOriginal);
            await ctx.SaveChangesAsync(ct);
        }
        
        if (File.Exists(iconFilePath))
        {
            if (imageVariants.Count == 1)
            {
                Directory.Delete(imageDirectory);
                ctx.Remove(imageOriginal);
                await ctx.SaveChangesAsync(ct);
            }
        }
    }

    public Task<bool> CheckConsistencyAsync(Guid imageId, List<ImagePresetModel> presetConfigs, ImageStorageLocation location, CancellationToken ct)
    {
        string imageDirectory = location switch
        {
            ImageStorageLocation.Temporary => Path.Combine(_rootPath, "images", "temp", imageId.ToString("N")),
            ImageStorageLocation.Permanent => Path.Combine(_rootPath, "images", imageId.ToString("N")),
            _ => throw new ArgumentOutOfRangeException(nameof(location), location, "Unknown image storage location.")
        };

        return ImageConsistencyChecker.CheckAsync(ctx, imageDirectory, imageId, presetConfigs, ct);
    }

    private string GetPermanentVariantPath(ImageVariantEntity variant)
    {
        string imageDirectory = Path.Combine(_rootPath, "images", variant.OriginalImageId.ToString("N"));
        if (variant.Type == ImagePresetType.Icon)
            return Path.Combine(imageDirectory, "icon.svg");

        string extension = variant.Format switch
        {
            ImageFormatType.Avif => "avif",
            ImageFormatType.Webp => "webp",
            ImageFormatType.Jpeg => "jpg",
            ImageFormatType.Png => "png",
            ImageFormatType.Svg => "svg",
            _ => throw new ArgumentOutOfRangeException(nameof(variant), variant.Format, "Unknown image format.")
        };
        return Path.Combine(imageDirectory, variant.Type.ToString(), $"{variant.Purpose}.{extension}");
    }

    private static List<ImagePresetModel> NormalizePresetConfigs(List<ImagePresetModel> presetConfigs)
    {
        if (presetConfigs.Select(preset => preset.Type).Distinct().Count() != presetConfigs.Count)
            throw new ArgumentException("Dubbla bildmallar är inte tillåtna.", nameof(presetConfigs));

        List<ImagePresetModel> normalizedPresets = presetConfigs
            .ToList();
        bool containsIcon = normalizedPresets.Any(preset => preset.Type == ImagePresetType.Icon);

        if (containsIcon && normalizedPresets.Count != 1)
            throw new ArgumentException("Ikon kan inte kombineras med andra bildmallar.", nameof(presetConfigs));

        foreach (ImagePresetModel preset in normalizedPresets)
        {
            if (!ImagePresets.All.TryGetValue(preset.Type, out ImagePresetModel? supportedPreset) ||
                preset != supportedPreset)
                throw new ArgumentException($"Bildmallens konfiguration stöds inte: {preset.Type}.", nameof(presetConfigs));
        }

        if (!containsIcon && !normalizedPresets.Any(preset => preset.Type == ImagePresetType.Thumbnail))
            normalizedPresets.Add(ImagePresets.All[ImagePresetType.Thumbnail]);

        return normalizedPresets;
    }

    private static async Task CopyDirectoryAsync(string sourceDirectory, string destinationDirectory, CancellationToken ct)
    {
        foreach (string directory in Directory.GetDirectories(sourceDirectory, "*", SearchOption.AllDirectories))
        {
            ct.ThrowIfCancellationRequested();
            string relativeDirectory = Path.GetRelativePath(sourceDirectory, directory);
            Directory.CreateDirectory(Path.Combine(destinationDirectory, relativeDirectory));
        }

        foreach (string file in Directory.GetFiles(sourceDirectory, "*", SearchOption.AllDirectories))
        {
            ct.ThrowIfCancellationRequested();
            string relativeFile = Path.GetRelativePath(sourceDirectory, file);
            string destinationFile = Path.Combine(destinationDirectory, relativeFile);
            await using FileStream source = File.OpenRead(file);
            await using FileStream destination = File.Create(destinationFile);
            await source.CopyToAsync(destination, ct);
        }
    }

    private static List<ExpectedVariant> CreateExpectedVariants(List<ImagePresetModel> presets)
    {
        if (presets.Count == 1 && presets[0].Type == ImagePresetType.Icon)
        {
            return
            [
                new(
                    presets[0],
                    ImageVariantPurpose.Default,
                    ImageFormatType.Svg,
                    new VariantKey(ImagePresetType.Icon, ImageVariantPurpose.Default, ImageFormatType.Svg))
            ];
        }

        ImageFormatType[] formats = [ImageFormatType.Avif, ImageFormatType.Webp, ImageFormatType.Jpeg];
        List<ExpectedVariant> variants = [];

        foreach (ImagePresetModel preset in presets)
        {
            foreach ((ImageVariantPurpose purpose, int width) in new[]
                    {
                        (ImageVariantPurpose.Large, preset.Width),
                        (ImageVariantPurpose.Small, (int)Math.Floor((double)preset.Width / 2))
                    })
            {
                foreach (ImageFormatType format in formats)
                {
                    variants.Add(new(preset, purpose, format, new VariantKey(preset.Type, purpose, format)));
                }
            }
        }

        return variants;
    }

    private readonly record struct VariantKey(ImagePresetType Type, ImageVariantPurpose Purpose, ImageFormatType Format);

    private sealed record ExpectedVariant(ImagePresetModel PresetConfig, ImageVariantPurpose Purpose, ImageFormatType Format, VariantKey Key);
}