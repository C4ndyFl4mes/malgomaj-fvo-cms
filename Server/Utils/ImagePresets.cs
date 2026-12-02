using Server.Enums;
using Server.Models;

namespace Server.Utils;

public static class ImagePresets
{
    public static readonly IReadOnlyDictionary<ImagePresetType, ImagePresetModel> All = new Dictionary<ImagePresetType, ImagePresetModel>
    {
        [ImagePresetType.Banner] = new(ImagePresetType.Banner, 1500, 500),

        [ImagePresetType.Square] = new(ImagePresetType.Square, 1000, 1000),

        [ImagePresetType.Portrait] = new(ImagePresetType.Portrait, 1000, 1250),

        [ImagePresetType.Landscape] = new(ImagePresetType.Landscape, 1500, 1000),

        [ImagePresetType.Widescreen] = new(ImagePresetType.Widescreen, 1600, 900),

        [ImagePresetType.Thumbnail] = new(ImagePresetType.Thumbnail, 640, 360),

        [ImagePresetType.Icon] = new(ImagePresetType.Icon, 128, 128, true)
    };
}