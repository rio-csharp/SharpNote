using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SharpNote.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RefactorPages : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Pages_NotebookId_ParentId_SortKey",
                table: "Pages");

            migrationBuilder.DropIndex(
                name: "IX_Pages_NotebookId_TrashedAtUtc",
                table: "Pages");

            migrationBuilder.DropIndex(
                name: "IX_Pages_NotebookId_TrashedRootId",
                table: "Pages");

            migrationBuilder.DropColumn(
                name: "IsArchived",
                table: "Pages");

            migrationBuilder.DropColumn(
                name: "Kind",
                table: "Pages");

            migrationBuilder.AddColumn<string>(
                name: "Icon",
                table: "Pages",
                type: "text",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Pages_NotebookId_TrashRoots",
                table: "Pages",
                columns: new[] { "NotebookId", "TrashedAtUtc", "Id" },
                descending: new[] { false, true, true },
                filter: "\"TrashedAtUtc\" IS NOT NULL AND \"TrashedRootId\" = \"Id\"");

            migrationBuilder.CreateIndex(
                name: "IX_Pages_ParentId_NotebookId_SortKey_Id",
                table: "Pages",
                columns: new[] { "ParentId", "NotebookId", "SortKey", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_Pages_TrashedRootId",
                table: "Pages",
                column: "TrashedRootId",
                filter: "\"TrashedRootId\" IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Pages_NotSelfParent",
                table: "Pages",
                sql: "\"ParentId\" IS DISTINCT FROM \"Id\"");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Pages_TrashMarkersTogether",
                table: "Pages",
                sql: "(\"TrashedAtUtc\" IS NULL) = (\"TrashedRootId\" IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Pages_TrashRootParent",
                table: "Pages",
                sql: "\"TrashedRootId\" IS NULL OR ((\"TrashedRootId\" = \"Id\") = (\"ParentId\" IS NULL))");

            migrationBuilder.AddForeignKey(
                name: "FK_Pages_Pages_ParentId",
                table: "Pages",
                column: "ParentId",
                principalTable: "Pages",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Pages_Pages_ParentId",
                table: "Pages");

            migrationBuilder.DropIndex(
                name: "IX_Pages_NotebookId_TrashRoots",
                table: "Pages");

            migrationBuilder.DropIndex(
                name: "IX_Pages_ParentId_NotebookId_SortKey_Id",
                table: "Pages");

            migrationBuilder.DropIndex(
                name: "IX_Pages_TrashedRootId",
                table: "Pages");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Pages_NotSelfParent",
                table: "Pages");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Pages_TrashMarkersTogether",
                table: "Pages");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Pages_TrashRootParent",
                table: "Pages");

            migrationBuilder.DropColumn(
                name: "Icon",
                table: "Pages");

            migrationBuilder.AddColumn<bool>(
                name: "IsArchived",
                table: "Pages",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "Kind",
                table: "Pages",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateIndex(
                name: "IX_Pages_NotebookId_ParentId_SortKey",
                table: "Pages",
                columns: new[] { "NotebookId", "ParentId", "SortKey" });

            migrationBuilder.CreateIndex(
                name: "IX_Pages_NotebookId_TrashedAtUtc",
                table: "Pages",
                columns: new[] { "NotebookId", "TrashedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_Pages_NotebookId_TrashedRootId",
                table: "Pages",
                columns: new[] { "NotebookId", "TrashedRootId" });
        }
    }
}
