using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace TightLines.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddPosts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "posts",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    author_id = table.Column<int>(type: "integer", nullable: false),
                    text = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    visibility = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    species = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    weight = table.Column<decimal>(type: "numeric(7,3)", precision: 7, scale: 3, nullable: true),
                    location = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    catch_date = table.Column<DateOnly>(type: "date", nullable: true),
                    image_key = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    image_alt_text = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: true),
                    image_review_status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    moderation_status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_posts", x => x.id);
                    table.CheckConstraint("ck_posts_image_alt", "(image_key IS NULL) = (image_alt_text IS NULL)");
                    table.CheckConstraint("ck_posts_image_review", "visibility IN ('Private', 'Friends', 'Followers', 'Public') AND\nCASE WHEN visibility = 'Public' AND image_key IS NOT NULL\n    THEN image_review_status IN ('Pending', 'Approved', 'Rejected')\n    ELSE image_review_status = 'NotRequired'\nEND");
                    table.CheckConstraint("ck_posts_weight", "weight > 0");
                    table.ForeignKey(
                        name: "fk_posts_users_author_id",
                        column: x => x.author_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_posts_author_id_created_at_id",
                table: "posts",
                columns: new[] { "author_id", "created_at", "id" },
                descending: new[] { false, true, true });

            migrationBuilder.CreateIndex(
                name: "ix_posts_created_at_id",
                table: "posts",
                columns: new[] { "created_at", "id" },
                descending: new bool[0]);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "posts");
        }
    }
}
