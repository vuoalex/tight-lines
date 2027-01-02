using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TightLines.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class MakePhotoDescriptionOptional : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_posts_image_alt",
                table: "posts");

            migrationBuilder.AddCheckConstraint(
                name: "ck_posts_image_alt",
                table: "posts",
                sql: "image_key IS NOT NULL OR image_alt_text IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The previous schema requires a description for every saved photo.
            migrationBuilder.Sql("""
                UPDATE posts AS p
                SET image_alt_text = 'Photo by @' || u.user_name
                FROM users AS u
                WHERE u.id = p.author_id AND p.image_key IS NOT NULL AND p.image_alt_text IS NULL
                """);

            migrationBuilder.DropCheckConstraint(
                name: "ck_posts_image_alt",
                table: "posts");

            migrationBuilder.AddCheckConstraint(
                name: "ck_posts_image_alt",
                table: "posts",
                sql: "(image_key IS NULL) = (image_alt_text IS NULL)");
        }
    }
}
