using Microsoft.EntityFrameworkCore;
using Server.API.Entities;

namespace Server.API.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<PageEntity> Pages { get; set; }
    public DbSet<PublishedPageEntity> PublishedPages { get; set; }
    public DbSet<UserEntity> Users { get; set; }
    public DbSet<RoleEntity> Roles { get; set; }
    public DbSet<ImageOriginalEntity> ImageOriginals { get; set; }
    public DbSet<ImageVariantEntity> ImageVariants { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ImageOriginalEntity>()
            .HasMany(image => image.Variants)
            .WithOne(variant => variant.OriginalImage)
            .HasForeignKey(variant => variant.OriginalImageId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<ImageOriginalEntity>()
            .Property(image => image.Format)
            .HasConversion<string>()
            .HasMaxLength(16);
        modelBuilder.Entity<ImageVariantEntity>()
            .Property(variant => variant.Type)
            .HasConversion<string>()
            .HasMaxLength(32);
        modelBuilder.Entity<ImageVariantEntity>()
            .Property(variant => variant.Format)
            .HasConversion<string>()
            .HasMaxLength(16);
        modelBuilder.Entity<ImageVariantEntity>()
            .Property(variant => variant.Purpose)
            .HasConversion<string>()
            .HasMaxLength(32);
    }
}