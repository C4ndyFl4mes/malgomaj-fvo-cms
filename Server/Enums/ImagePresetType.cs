using System.Runtime.Serialization;

namespace Server.Enums;

public enum ImagePresetType
{
    // 1:1
    [EnumMember(Value = "square")]
    Square,

    // 4:5
    [EnumMember(Value = "portrait")]
    Portrait,

    // 3:2
    [EnumMember(Value = "landscape")]
    Landscape,

    // 16:9
    [EnumMember(Value = "widescreen")]
    Widescreen, // Note: This will most likely be used for the slideshow of hero images on top of the page.

    // 16:9
    [EnumMember(Value = "thumbnail")]
    Thumbnail, // Note: Will actually not be used for the public API, but for internal use to represent the original image in a smaller size for the admin panel.

    // 3:1
    [EnumMember(Value = "banner")]
    Banner,

    // 1:1
    [EnumMember(Value = "icon")]
    Icon,
}