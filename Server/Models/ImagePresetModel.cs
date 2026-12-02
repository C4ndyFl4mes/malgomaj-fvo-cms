using Server.Enums;

namespace Server.Models;

public record ImagePresetModel
(
    ImagePresetType Type,
    int Width,
    int Height,
    bool SvgOnly = false
);