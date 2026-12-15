using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;
using Server.Enums;

namespace Server.API.Entities;

[Index(nameof(OriginalImageId), nameof(Type), nameof(Purpose), nameof(Format), IsUnique = true)]
public sealed class ImageVariantEntity
{
    public Guid Id { get; set; }
    public Guid OriginalImageId { get; set; }

    [Required]
    [ForeignKey(nameof(OriginalImageId))]
    public required ImageOriginalEntity OriginalImage { get; set; }

    public ImagePresetType Type { get; set; }
    public ImageFormatType Format { get; set; }
    public ImageVariantPurpose Purpose { get; set; }

    [Range(1, int.MaxValue)]
    public int Width { get; set; }

    [Range(1, int.MaxValue)]
    public int Height { get; set; }

    [Range(0, long.MaxValue)]
    public long SizeBytes { get; set; }
}