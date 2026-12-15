using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Server.Migrations
{
    /// <inheritdoc />
    public partial class IncludeTypeInImageVariantUniqueIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP INDEX IF EXISTS "IX_ImageVariants_OriginalImageId_Purpose_Format";
                CREATE UNIQUE INDEX IF NOT EXISTS "IX_ImageVariants_OriginalImageId_Type_Purpose_Format"
                    ON "ImageVariants" ("OriginalImageId", "Type", "Purpose", "Format");
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP INDEX IF EXISTS "IX_ImageVariants_OriginalImageId_Type_Purpose_Format";
                CREATE UNIQUE INDEX IF NOT EXISTS "IX_ImageVariants_OriginalImageId_Purpose_Format"
                    ON "ImageVariants" ("OriginalImageId", "Purpose", "Format");
                """);
        }
    }
}
