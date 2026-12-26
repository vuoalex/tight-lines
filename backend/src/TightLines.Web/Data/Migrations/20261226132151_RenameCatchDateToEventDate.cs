using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TightLines.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class RenameCatchDateToEventDate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "catch_date",
                table: "posts",
                newName: "event_date");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "event_date",
                table: "posts",
                newName: "catch_date");
        }
    }
}
