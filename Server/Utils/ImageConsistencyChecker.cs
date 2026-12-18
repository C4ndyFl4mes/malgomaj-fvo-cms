using Microsoft.EntityFrameworkCore;
using Server.API.Data;
using Server.API.Entities;
using Server.Enums;
using Server.Models;

namespace Server.Utils;

public static class ImageConsistencyChecker
{
    public static async Task<bool> CheckAsync(
        AppDbContext ctx,
        string imageDirectory,
        Guid imageId,
        List<ImagePresetModel> presetConfigs,
        CancellationToken ct)
    {
        if (!Directory.Exists(imageDirectory))
            return false;

        if (!TryGetEffectivePresets(presetConfigs, out bool containsIcon, out List<ImagePresetModel> effectivePresets))
            return false;

        if (!TryGetOriginalFilePath(imageDirectory, containsIcon, out string originalFilePath))
            return false;

        if (!HasExpectedPresetFiles(imageDirectory, effectivePresets, containsIcon))
            return false;

        ImageOriginalEntity? imageOriginal = await ctx.ImageOriginals
            .Include(image => image.Variants)
            .FirstOrDefaultAsync(image => image.Id == imageId, ct);

        if (imageOriginal is null)
            return false; // The original image must exist in the database.

        if (!OriginalMatchesFile(imageOriginal, originalFilePath, containsIcon))
            return false; // The format and size of the original image must match the expected values based on whether it's an icon or not.

        Dictionary<VariantKey, ExpectedVariant> expectedVariants = CreateExpectedVariants(effectivePresets, containsIcon);
        return VariantsMatchFiles(imageOriginal.Variants, imageDirectory, expectedVariants);
    }

    private static bool TryGetEffectivePresets(
        List<ImagePresetModel> presetConfigs,
        out bool containsIcon,
        out List<ImagePresetModel> effectivePresets)
    {
        containsIcon = presetConfigs.Any(preset => preset.Type == ImagePresetType.Icon);
        effectivePresets = [];

        if (containsIcon && presetConfigs.Count != 1)
            return false; // Icon can only be requested alone.

        if (presetConfigs.Select(preset => preset.Type).Distinct().Count() != presetConfigs.Count)
            return false; // Duplicate preset types are not allowed.

        foreach (ImagePresetModel preset in presetConfigs)
        {
            if (!ImagePresets.All.TryGetValue(preset.Type, out ImagePresetModel? supportedPreset) ||
                preset != supportedPreset)
                return false; // All presets must match a predefined configuration.

            effectivePresets.Add(preset);
        }

        // Every non-icon image gets a thumbnail, even when no presets were requested.
        if (!containsIcon && !effectivePresets.Any(preset => preset.Type == ImagePresetType.Thumbnail))
            effectivePresets.Add(ImagePresets.All[ImagePresetType.Thumbnail]);

        return true;
    }

    private static bool TryGetOriginalFilePath(string imageDirectory, bool containsIcon, out string originalFilePath)
    {
        string expectedFileName = containsIcon ? "icon.svg" : "original.jpg";
        string[] files = Directory.GetFiles(imageDirectory);

        if (files.Length == 1 && Path.GetFileName(files[0]) == expectedFileName)
        {
            originalFilePath = files[0];
            return true;
        }

        originalFilePath = string.Empty;
        return false; // There should be exactly one top-level file: the original image or the icon.
    }

    private static bool HasExpectedPresetFiles(
        string imageDirectory,
        List<ImagePresetModel> effectivePresets,
        bool containsIcon)
    {
        string[] actualDirectories = Directory.GetDirectories(imageDirectory)
            .Select(directory => Path.GetFileName(directory)!)
            .ToArray();
        string[] expectedDirectories = containsIcon
            ? []
            : effectivePresets.Select(preset => preset.Type.ToString()).ToArray();

        if (!NamesMatch(actualDirectories, expectedDirectories))
            return false; // Directories must match the requested presets.

        if (containsIcon)
            return true;

        string[] formats = ["avif", "webp", "jpg"];
        string[] purposes = [ImageVariantPurpose.Large.ToString(), ImageVariantPurpose.Small.ToString()];

        foreach (ImagePresetModel preset in effectivePresets)
        {
            string presetDirectory = Path.Combine(imageDirectory, preset.Type.ToString());
            string[] expectedFiles = purposes
                .SelectMany(purpose => formats.Select(format => $"{purpose}.{format}"))
                .ToArray();
            string[] actualFiles = Directory.GetFiles(presetDirectory)
                .Select(file => Path.GetFileName(file)!)
                .ToArray();

            if (!NamesMatch(actualFiles, expectedFiles) || Directory.GetDirectories(presetDirectory).Length != 0)
                return false; // Each preset needs both sizes in every format and no nested directories.
        }

        return true;
    }

    private static bool NamesMatch(string[] actualNames, string[] expectedNames) =>
        actualNames.OrderBy(name => name, StringComparer.Ordinal)
            .SequenceEqual(expectedNames.OrderBy(name => name, StringComparer.Ordinal));

    private static bool OriginalMatchesFile(ImageOriginalEntity imageOriginal, string originalFilePath, bool containsIcon)
    {
        ImageFormatType expectedFormat = containsIcon ? ImageFormatType.Svg : ImageFormatType.Jpeg;
        return imageOriginal.Format == expectedFormat &&
            imageOriginal.SizeBytes == new FileInfo(originalFilePath).Length;
    }

    private static Dictionary<VariantKey, ExpectedVariant> CreateExpectedVariants(
        List<ImagePresetModel> effectivePresets,
        bool containsIcon)
    {
        if (containsIcon)
        {
            ImagePresetModel iconPreset = effectivePresets.Single();
            return new Dictionary<VariantKey, ExpectedVariant>
            {
                [new(ImagePresetType.Icon, ImageVariantPurpose.Default, ImageFormatType.Svg)] =
                    new(iconPreset.Width, iconPreset.Height, "icon.svg")
            };
        }

        Dictionary<VariantKey, ExpectedVariant> expectedVariants = [];
        (ImageFormatType Format, string Extension)[] formats =
        [
            (ImageFormatType.Avif, "avif"),
            (ImageFormatType.Webp, "webp"),
            (ImageFormatType.Jpeg, "jpg")
        ];

        foreach (ImagePresetModel preset in effectivePresets)
        {
            AddExpectedVariantsForPurpose(preset, ImageVariantPurpose.Large, preset.Width, formats, expectedVariants);

            int smallWidth = (int)Math.Floor((double)preset.Width / 2);
            AddExpectedVariantsForPurpose(preset, ImageVariantPurpose.Small, smallWidth, formats, expectedVariants);
        }

        return expectedVariants;
    }

    private static void AddExpectedVariantsForPurpose(
        ImagePresetModel preset,
        ImageVariantPurpose purpose,
        int width,
        (ImageFormatType Format, string Extension)[] formats,
        Dictionary<VariantKey, ExpectedVariant> expectedVariants)
    {
        int height = (int)Math.Round(width * (double)preset.Height / preset.Width);

        foreach ((ImageFormatType format, string extension) in formats)
        {
            VariantKey key = new(preset.Type, purpose, format);
            string relativePath = Path.Combine(preset.Type.ToString(), $"{purpose}.{extension}");
            expectedVariants.Add(key, new(width, height, relativePath));
        }
    }

    private static bool VariantsMatchFiles(
        ICollection<ImageVariantEntity> actualVariants,
        string imageDirectory,
        Dictionary<VariantKey, ExpectedVariant> expectedVariants)
    {
        if (actualVariants.Count != expectedVariants.Count)
            return false; // The database must contain exactly the expected variants.

        foreach (ImageVariantEntity variant in actualVariants)
        {
            VariantKey key = new(variant.Type, variant.Purpose, variant.Format);
            if (!expectedVariants.TryGetValue(key, out ExpectedVariant expected) ||
                variant.Width != expected.Width ||
                variant.Height != expected.Height)
                return false; // Each database record must describe an expected variant with the correct dimensions.

            string filePath = Path.Combine(imageDirectory, expected.RelativePath);
            if (!File.Exists(filePath) || variant.SizeBytes != new FileInfo(filePath).Length)
                return false; // Each variant file must exist and match the recorded file size.
        }

        return true;
    }

    private readonly record struct VariantKey(
        ImagePresetType Type,
        ImageVariantPurpose Purpose,
        ImageFormatType Format);

    private readonly record struct ExpectedVariant(int Width, int Height, string RelativePath);
}
