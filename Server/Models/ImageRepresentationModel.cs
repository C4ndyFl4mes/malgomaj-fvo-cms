using Server.Enums;

namespace Server.Models;

public record ImageRepresentationModel(
    Guid ImageId,
    int Width,
    int Height,
    long SizeBytes,
    ImageFormatType Format,
    ImageVariantPurpose Purpose,
    string? Filename = "",
    string? Alt = "",
    bool IsOriginal = false,
    ImagePresetType? PresetType = null
);