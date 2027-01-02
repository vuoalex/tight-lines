using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace TightLines.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddModeration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "is_banned",
                table: "users",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "image_rejection_id",
                table: "posts",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "moderation_status",
                table: "comments",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "Active");

            migrationBuilder.CreateTable(
                name: "moderation_actions",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    admin_id = table.Column<int>(type: "integer", nullable: false),
                    kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    reason = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    reverses_action_id = table.Column<int>(type: "integer", nullable: true),
                    target_type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    target_id = table.Column<int>(type: "integer", nullable: false),
                    reviewed_image_key = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_moderation_actions", x => x.id);
                    table.ForeignKey(
                        name: "fk_moderation_actions_moderation_actions_reverses_action_id",
                        column: x => x.reverses_action_id,
                        principalTable: "moderation_actions",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "fk_moderation_actions_users_admin_id",
                        column: x => x.admin_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "reports",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    reporter_id = table.Column<int>(type: "integer", nullable: false),
                    post_id = table.Column<int>(type: "integer", nullable: true),
                    comment_id = table.Column<int>(type: "integer", nullable: true),
                    reason = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    closing_action_id = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_reports", x => x.id);
                    table.CheckConstraint("ck_reports_closing_action", "(status = 'Open' AND closing_action_id IS NULL) OR\n(status IN ('Dismissed', 'Resolved') AND closing_action_id IS NOT NULL)");
                    table.CheckConstraint("ck_reports_one_target", "(post_id IS NULL) <> (comment_id IS NULL)");
                    table.ForeignKey(
                        name: "fk_reports_comments_comment_id",
                        column: x => x.comment_id,
                        principalTable: "comments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_reports_moderation_actions_closing_action_id",
                        column: x => x.closing_action_id,
                        principalTable: "moderation_actions",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "fk_reports_posts_post_id",
                        column: x => x.post_id,
                        principalTable: "posts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_reports_users_reporter_id",
                        column: x => x.reporter_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_posts_image_rejection_id",
                table: "posts",
                column: "image_rejection_id");

            migrationBuilder.AddCheckConstraint(
                name: "ck_posts_image_rejection",
                table: "posts",
                sql: "image_rejection_id IS NULL OR image_review_status = 'Rejected'");

            migrationBuilder.CreateIndex(
                name: "ix_moderation_actions_admin_id",
                table: "moderation_actions",
                column: "admin_id");

            migrationBuilder.CreateIndex(
                name: "ix_moderation_actions_created_at_id",
                table: "moderation_actions",
                columns: new[] { "created_at", "id" },
                descending: new bool[0]);

            migrationBuilder.CreateIndex(
                name: "ix_moderation_actions_reverses_action_id",
                table: "moderation_actions",
                column: "reverses_action_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_moderation_actions_target_type_target_id_id",
                table: "moderation_actions",
                columns: new[] { "target_type", "target_id", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_reports_closing_action_id",
                table: "reports",
                column: "closing_action_id");

            migrationBuilder.CreateIndex(
                name: "ix_reports_comment_id_reporter_id",
                table: "reports",
                columns: new[] { "comment_id", "reporter_id" },
                unique: true,
                filter: "comment_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_reports_post_id_comment_id_created_at_id",
                table: "reports",
                columns: new[] { "post_id", "comment_id", "created_at", "id" },
                filter: "status = 'Open'");

            migrationBuilder.CreateIndex(
                name: "ix_reports_post_id_reporter_id",
                table: "reports",
                columns: new[] { "post_id", "reporter_id" },
                unique: true,
                filter: "post_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_reports_reporter_id",
                table: "reports",
                column: "reporter_id");

            migrationBuilder.AddForeignKey(
                name: "fk_posts_moderation_actions_image_rejection_id",
                table: "posts",
                column: "image_rejection_id",
                principalTable: "moderation_actions",
                principalColumn: "id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_posts_moderation_actions_image_rejection_id",
                table: "posts");

            migrationBuilder.DropTable(
                name: "reports");

            migrationBuilder.DropTable(
                name: "moderation_actions");

            migrationBuilder.DropIndex(
                name: "ix_posts_image_rejection_id",
                table: "posts");

            migrationBuilder.DropCheckConstraint(
                name: "ck_posts_image_rejection",
                table: "posts");

            migrationBuilder.DropColumn(
                name: "is_banned",
                table: "users");

            migrationBuilder.DropColumn(
                name: "image_rejection_id",
                table: "posts");

            migrationBuilder.DropColumn(
                name: "moderation_status",
                table: "comments");
        }
    }
}
