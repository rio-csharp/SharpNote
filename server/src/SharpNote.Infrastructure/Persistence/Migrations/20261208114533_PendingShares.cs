using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SharpNote.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PendingShares : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_NotebookShares_NotebookId_RecipientId",
                table: "NotebookShares");

            migrationBuilder.AlterColumn<Guid>(
                name: "RecipientId",
                table: "NotebookShares",
                type: "uniqueidentifier",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier");

            migrationBuilder.AddColumn<string>(
                name: "RecipientIdentifier",
                table: "NotebookShares",
                type: "nvarchar(256)",
                maxLength: 256,
                nullable: false,
                defaultValue: "");

            migrationBuilder.Sql("""
                UPDATE s
                SET s.RecipientIdentifier = u.UserName
                FROM NotebookShares AS s
                INNER JOIN Users AS u ON u.Id = s.RecipientId
                WHERE s.RecipientIdentifier = N'';
                """);

            migrationBuilder.CreateIndex(
                name: "IX_NotebookShares_NotebookId_RecipientId",
                table: "NotebookShares",
                columns: new[] { "NotebookId", "RecipientId" },
                unique: true,
                filter: "[RecipientId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_NotebookShares_NotebookId_RecipientIdentifier",
                table: "NotebookShares",
                columns: new[] { "NotebookId", "RecipientIdentifier" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_NotebookShares_Pending_RecipientIdentifier",
                table: "NotebookShares",
                column: "RecipientIdentifier",
                filter: "[RecipientId] IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_NotebookShares_NotebookId_RecipientId",
                table: "NotebookShares");

            migrationBuilder.DropIndex(
                name: "IX_NotebookShares_NotebookId_RecipientIdentifier",
                table: "NotebookShares");

            migrationBuilder.DropIndex(
                name: "IX_NotebookShares_Pending_RecipientIdentifier",
                table: "NotebookShares");

            migrationBuilder.DropColumn(
                name: "RecipientIdentifier",
                table: "NotebookShares");

            migrationBuilder.Sql("DELETE FROM NotebookShares WHERE RecipientId IS NULL;");

            migrationBuilder.AlterColumn<Guid>(
                name: "RecipientId",
                table: "NotebookShares",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_NotebookShares_NotebookId_RecipientId",
                table: "NotebookShares",
                columns: new[] { "NotebookId", "RecipientId" },
                unique: true);
        }
    }
}
