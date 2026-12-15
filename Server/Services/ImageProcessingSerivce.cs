using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Http;
using Server.Enums;
using Server.Models;
using Server.Utils;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Processing;
using NeoSolve.ImageSharp.AVIF;
using Server.API.Routes.Internal.Image;
using Server.API.Exceptions;

namespace Server.Services;

public class ImageProcessingService(ImageStorageService storageService)
{
    private const long MaxUploadSize = 10 * 1024 * 1024;

    public Task InitiateAsync(UploadImageRequest request, CancellationToken ct) =>
        InitiateAsync(request.ImageId, request.FileName, request.Alt, request.PresetsToGenerate, request.File is null ? null : ImageUploadFile.From(request.File), ct);

    public Task InitiateAsync(string? imageId, string fileName, string alt, string[] presetsToGenerate, IBrowserFile? file, CancellationToken ct) =>
        InitiateAsync(imageId, fileName, alt, presetsToGenerate, file is null ? null : ImageUploadFile.From(file), ct);

    private async Task InitiateAsync(string? imageId, string fileName, string alt, string[] presetsToGenerate, ImageUploadFile? file, CancellationToken ct)
    {
        List<ImagePresetModel> presetConfigs = ResolvePresets(presetsToGenerate);
        bool isIconOnly = presetConfigs.Count == 1 &&
            presetConfigs[0].Type == ImagePresetType.Icon;
        bool containsIcon = presetConfigs.Any(pc => pc.Type == ImagePresetType.Icon);

        if (containsIcon && !isIconOnly)
            throw new ArgumentException("Ikon kan inte kombineras med andra bildmallar.", nameof(presetsToGenerate));

        if (imageId is null)
        {
            if (file is null)
                throw new ArgumentException("En bildfil måste anges.", nameof(file));

            await ProcessAsync(file, fileName, alt, presetsToGenerate, ct);
            return;
        }

        if (!Guid.TryParse(imageId, out Guid existingImageId))
            throw new BadRequestException("Skicka en korrekt id med Guid format.");

        if (!isIconOnly && !presetConfigs.Any(preset => preset.Type == ImagePresetType.Thumbnail))
            presetConfigs.Add(ImagePresets.All[ImagePresetType.Thumbnail]);

        List<VariantModel> changes = await storageService.IdentifyRequiredProcessingAsync(existingImageId, presetConfigs, ct);
        if (changes.Count == 0)
        {
            await storageService.UpdateOriginalMetadataAsync(existingImageId, fileName, alt, ct);
            return;
        }

        await storageService.PrepareTemporaryCopyAsync(existingImageId, ct);

        try
        {
            bool metadataUpdated = false;

            if (isIconOnly)
            {
                if (file is not null)
                {
                    // Icon images replace the full image directory, not one of the raster presets.
                    await storageService.CleanupTemporaryAsync(existingImageId, ct);
                    await SaveSvgIconAsync(file, existingImageId, fileName, alt, ct);
                    metadataUpdated = true;
                }
            }
            else
            {
                List<VariantModel> additions = changes
                    .Where(change => change.Action == VariantAction.Add)
                    .ToList();

                if (additions.Count > 0)
                {
                    await storageService.DeleteTemporaryIconAsync(existingImageId, ct);
                    await using Stream source = OpenImageStream(file, existingImageId, false, ct);
                    using Image image = await Image.LoadAsync(source, ct);
                    image.Mutate(context => context.AutoOrient());

                    List<ImageRepresentationModel> representations = [];
                    foreach (VariantModel addition in additions)
                    {
                        await CreateAndStoreOneFormatAsync(image, existingImageId, addition.PresetConfig, addition.Purpose, addition.Format, representations, ct);
                    }

                    await SaveOriginalAsync(image, existingImageId, fileName, alt, representations, ct);

                    await storageService.AddRepresentationsAsync(representations, ct);
                    metadataUpdated = true;
                }
            }

            foreach (VariantModel removal in changes.Where(change => change.Action == VariantAction.Delete))
                await storageService.DeleteTemporaryVariantAsync(existingImageId, removal, ct);

            await storageService.RemoveVariantsAsync(changes, ct);

            if (!await storageService.CheckConsistencyAsync(existingImageId, presetConfigs, ImageStorageLocation.Temporary, ct))
                throw new InvalidOperationException("De temporära bildfilerna kunde inte verifieras.");

            if (!metadataUpdated)
                await storageService.UpdateOriginalMetadataAsync(existingImageId, fileName, alt, ct);

            await storageService.CommitTemporaryAsync(existingImageId, ct);
        }
        catch
        {
            await storageService.CleanupTemporaryAsync(existingImageId, ct);
            throw;
        }
    }

    public Task ProcessAsync(IBrowserFile file, string fileName, string alt, string[] unresolvedPresets, CancellationToken ct) =>
        ProcessAsync(ImageUploadFile.From(file), fileName, alt, unresolvedPresets, ct);

    public Task ProcessAsync(IFormFile file, string fileName, string alt, string[] unresolvedPresets, CancellationToken ct) =>
        ProcessAsync(ImageUploadFile.From(file), fileName, alt, unresolvedPresets, ct);

    private async Task ProcessAsync(ImageUploadFile file, string fileName, string alt, string[] unresolvedPresets, CancellationToken ct)
    {
        List<ImagePresetModel> presetConfigs = ResolvePresets(unresolvedPresets);
        bool isIconOnly = presetConfigs.Count == 1 &&
            presetConfigs[0].Type == ImagePresetType.Icon;
        bool containsIcon = presetConfigs.Any(pc => pc.Type == ImagePresetType.Icon);

        if (containsIcon && !isIconOnly)
            throw new ArgumentException("Ikon kan inte kombineras med andra bildmallar.", nameof(unresolvedPresets));

        Guid imageId = Guid.NewGuid();

        try
        {
            if (isIconOnly)
            {
                await SaveSvgIconAsync(file, imageId, fileName, alt, ct);
            }
            else
            {
                if (!presetConfigs.Any(preset => preset.Type == ImagePresetType.Thumbnail))
                    presetConfigs.Add(ImagePresets.All[ImagePresetType.Thumbnail]);

                List<ImageRepresentationModel> imageRepresentations = [];
                await using Stream source = OpenImageStream(file, null, false, ct);
                using Image image = await Image.LoadAsync(source, ct);
                image.Mutate(context => context.AutoOrient());

                foreach (ImagePresetModel presetConfig in presetConfigs)
                    await ProcessPresetAsync(image, imageId, presetConfig, imageRepresentations, ct);

                await SaveOriginalAsync(image, imageId, fileName, alt, imageRepresentations, ct);
                await storageService.AddRepresentationsAsync(imageRepresentations, ct);
            }

            if (!await storageService.CheckConsistencyAsync(
                    imageId,
                    presetConfigs,
                    ImageStorageLocation.Temporary,
                    ct))
                throw new InvalidOperationException("De temporära bildfilerna kunde inte verifieras.");

            await storageService.CommitTemporaryAsync(imageId, ct);
        }
        catch
        {
            await storageService.CleanupTemporaryAsync(imageId, ct);
            throw;
        }
    }

    private static List<ImagePresetModel> ResolvePresets(string[] unresolvedPresets)
    {
        ArgumentNullException.ThrowIfNull(unresolvedPresets);

        if (unresolvedPresets.Length == 0)
            throw new ArgumentException("Minst en bildmall måste anges.", nameof(unresolvedPresets));

        List<ImagePresetModel> presetConfigs = [];

        foreach (string unresolvedPreset in unresolvedPresets)
        {
            if (!Enum.TryParse(unresolvedPreset, true, out ImagePresetType preset) ||
                !ImagePresets.All.TryGetValue(preset, out ImagePresetModel? presetConfig))
                throw new ArgumentException($"Okänd bildmall: {unresolvedPreset}", nameof(unresolvedPresets));

            if (!presetConfigs.Any(pc => pc.Type == preset))
                presetConfigs.Add(presetConfig);
        }

        return presetConfigs;
    }

    private Stream OpenImageStream(ImageUploadFile? file, Guid? imageId, bool isIcon, CancellationToken ct)
    {
        if (file is not null)
            return file.OpenReadStream(ct);

        if (imageId is null)
            throw new ArgumentException("En bildfil eller ett befintligt bild-ID måste anges.", nameof(imageId));

        return storageService.OpenOriginalReadStream(imageId.Value, isIcon);
    }

    private async Task ProcessPresetAsync(Image image, Guid imageId, ImagePresetModel presetConfig, List<ImageRepresentationModel> imageRepresentations, CancellationToken ct)
    {
        int largeWidth = presetConfig.Width;
        int smallWidth = (int)Math.Floor((double)presetConfig.Width / 2);

        await CreateAndStoreAsync(image, imageId, presetConfig, largeWidth, ImageVariantPurpose.Large, imageRepresentations, ct);
        await CreateAndStoreAsync(image, imageId, presetConfig, smallWidth, ImageVariantPurpose.Small, imageRepresentations, ct);
    }

    private async Task CreateAndStoreAsync(Image source, Guid imageId, ImagePresetModel presetConfig, int width, ImageVariantPurpose purpose, List<ImageRepresentationModel> imageRepresentations, CancellationToken ct)
    {
        int height = (int)Math.Round(width * (double)presetConfig.Height / presetConfig.Width);
        width = Math.Max(1, width);
        height = Math.Max(1, height);

        using Image resized = CropAndResize(source, new Size(width, height));

        string basePath = $"{imageId:N}/{presetConfig.Type}/{purpose}";

        // AVIF
        await using MemoryStream avif = new();
        await resized.SaveAsync(avif, new AVIFEncoder { CQLevel = 18 }, ct);

        avif.Position = 0;

        await storageService.StoreAsync(avif, $"{basePath}.avif", ct);
        imageRepresentations.Add(new(imageId, width, height, avif.Length, ImageFormatType.Avif, purpose, PresetType: presetConfig.Type));

        // WebP Fallback 1
        await using MemoryStream webp = new();
        await resized.SaveAsWebpAsync(webp, ct);

        webp.Position = 0;

        await storageService.StoreAsync(webp, $"{basePath}.webp", ct);
        imageRepresentations.Add(new(imageId, width, height, webp.Length, ImageFormatType.Webp, purpose, PresetType: presetConfig.Type));

        // JPEG Fallback 2
        await using MemoryStream jpeg = new();
        await resized.SaveAsJpegAsync(jpeg, ct);

        jpeg.Position = 0;

        await storageService.StoreAsync(jpeg, $"{basePath}.jpg", ct);
        imageRepresentations.Add(new(imageId, width, height, jpeg.Length, ImageFormatType.Jpeg, purpose, PresetType: presetConfig.Type));
    }

    private async Task CreateAndStoreOneFormatAsync(Image source, Guid imageId, ImagePresetModel presetConfig, ImageVariantPurpose purpose, ImageFormatType format, List<ImageRepresentationModel> imageRepresentations, CancellationToken ct)
    {
        int width = purpose == ImageVariantPurpose.Large
            ? presetConfig.Width
            : (int)Math.Floor((double)presetConfig.Width / 2);
        int height = (int)Math.Round(width * (double)presetConfig.Height / presetConfig.Width);
        width = Math.Max(1, width);
        height = Math.Max(1, height);

        using Image resized = CropAndResize(source, new Size(width, height));

        string basePath = $"{imageId:N}/{presetConfig.Type}/{purpose}";
        await using MemoryStream output = new();

        switch (format)
        {
            case ImageFormatType.Avif:
                await resized.SaveAsync(output, new AVIFEncoder { CQLevel = 18 }, ct);
                await storageService.StoreAsync(output, $"{basePath}.avif", ct);
                break;
            case ImageFormatType.Webp:
                await resized.SaveAsWebpAsync(output, ct);
                await storageService.StoreAsync(output, $"{basePath}.webp", ct);
                break;
            case ImageFormatType.Jpeg:
                await resized.SaveAsJpegAsync(output, ct);
                await storageService.StoreAsync(output, $"{basePath}.jpg", ct);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(format), format, "Okänt raster format.");
        }

        imageRepresentations.Add(new(imageId, width, height, output.Length, format, purpose, PresetType: presetConfig.Type));
    }

    private static Image CropAndResize(Image source, Size targetSize)
    {
        int divisor = GreatestCommonDivisor(targetSize.Width, targetSize.Height);
        int aspectWidth = targetSize.Width / divisor;
        int aspectHeight = targetSize.Height / divisor;
        int scale = Math.Min(source.Width / aspectWidth, source.Height / aspectHeight);

        if (scale == 0)
        {
            return source.Clone(context =>
                context.Resize(new ResizeOptions
                {
                    Size = targetSize,
                    Mode = ResizeMode.Crop
                }));
        }

        int cropWidth = aspectWidth * scale;
        int cropHeight = aspectHeight * scale;
        Rectangle crop = new(
            (source.Width - cropWidth) / 2,
            (source.Height - cropHeight) / 2,
            cropWidth,
            cropHeight);

        return source.Clone(context =>
            context
                .Crop(crop)
                .Resize(new ResizeOptions
                {
                    Size = targetSize,
                    Mode = ResizeMode.Stretch
                }));
    }

    private static int GreatestCommonDivisor(int left, int right)
    {
        while (right != 0)
            (left, right) = (right, left % right);

        return left;
    }

    private async Task SaveSvgIconAsync(ImageUploadFile file, Guid imageId, string fileName, string alt, CancellationToken ct)
    {
        await using Stream svg = file.OpenReadStream(ct);
        await storageService.StoreAsync(svg, $"{imageId:N}/icon.svg", ct);
        List<ImageRepresentationModel> imageRepresentations =
        [
            new(imageId, 128, 128, file.Size, ImageFormatType.Svg, ImageVariantPurpose.Default, fileName, alt, true, ImagePresetType.Icon)
        ];
        await storageService.AddRepresentationsAsync(imageRepresentations, ct);
    }

    private sealed record ImageUploadFile(long Size, Func<CancellationToken, Stream> OpenReadStreamFactory)
    {
        public static ImageUploadFile From(IBrowserFile file) =>
            new(file.Size, ct => file.OpenReadStream(MaxUploadSize, ct));

        public static ImageUploadFile From(IFormFile file) =>
            new(file.Length, _ => file.OpenReadStream());

        public Stream OpenReadStream(CancellationToken ct) => OpenReadStreamFactory.Invoke(ct);
    }

    private async Task SaveOriginalAsync(Image image, Guid imageId, string fileName, string alt, List<ImageRepresentationModel> imageRepresentations, CancellationToken ct)
    {
        await using MemoryStream original = new();
        await image.SaveAsJpegAsync(original, ct);

        original.Position = 0;

        await storageService.StoreAsync(original, $"{imageId:N}/original.jpg", ct);
        imageRepresentations.Add(new(imageId, image.Width, image.Height, original.Length, ImageFormatType.Jpeg, ImageVariantPurpose.Default, fileName, alt, true));
    }
}