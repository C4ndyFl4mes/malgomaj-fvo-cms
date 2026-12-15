using Server.Enums;

namespace Server.Models;

public record VariantModel
{
    public required Guid ImageId;
    public Guid? VariantId;
    public required ImagePresetModel PresetConfig;
    public required ImageVariantPurpose Purpose;
    public required ImageFormatType Format;
    public required VariantAction Action;
}