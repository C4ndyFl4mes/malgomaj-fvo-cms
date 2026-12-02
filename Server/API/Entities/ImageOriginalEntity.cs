using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Server.Enums;

namespace Server.API.Entities;

public sealed class ImageOriginalEntity
{
    public Guid Id { get; set; }

    [Required]
    [MaxLength(128)]
    public required string FileName { get; set; }

    public ImageFormatType Format { get; set; }

    [Required]
    [MaxLength(1000)]
    public required string Alt { get; set; }

    [Range(1, int.MaxValue)]
    public int OriginalWidth { get; set; }

    [Range(1, int.MaxValue)]
    public int OriginalHeight { get; set; }

    [Range(0, long.MaxValue)]
    public long SizeBytes { get; set; }

    public DateTime UploadedAt { get; set; }

    [InverseProperty(nameof(ImageVariantEntity.OriginalImage))]
    public ICollection<ImageVariantEntity> Variants { get; set; } = [];
}