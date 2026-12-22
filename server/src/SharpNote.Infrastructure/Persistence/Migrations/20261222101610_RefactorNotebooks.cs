using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SharpNote.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RefactorNotebooks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropPrimaryKey(
                name: "PK_NotebookShares",
                table: "NotebookShares");

            migrationBuilder.DropIndex(
                name: "IX_NotebookShares_NotebookId_RecipientId",
                table: "NotebookShares");

            migrationBuilder.DropIndex(
                name: "IX_NotebookShares_NotebookId_RecipientIdentifier",
                table: "NotebookShares");

            migrationBuilder.DropIndex(
                name: "IX_NotebookShares_Pending_RecipientIdentifier",
                table: "NotebookShares");

            migrationBuilder.DropIndex(
                name: "IX_NotebookShares_RecipientId_GrantedAtUtc",
                table: "NotebookShares");

            migrationBuilder.DropIndex(
                name: "IX_Notebooks_Description_Trgm",
                table: "Notebooks");

            migrationBuilder.DropIndex(
                name: "IX_Notebooks_OwnerId_TrashedAtUtc",
                table: "Notebooks");

            migrationBuilder.DropIndex(
                name: "IX_Notebooks_Title_Trgm",
                table: "Notebooks");

            migrationBuilder.DropIndex(
                name: "IX_Notebooks_Visibility_TrashedAtUtc_UpdatedAtUtc",
                table: "Notebooks");

            migrationBuilder.DropPrimaryKey(
                name: "PK_NotebookAccessCodes",
                table: "NotebookAccessCodes");

            migrationBuilder.DropIndex(
                name: "IX_NotebookAccessCodes_NotebookId",
                table: "NotebookAccessCodes");

            migrationBuilder.DropColumn(
                name: "Id",
                table: "NotebookShares");

            migrationBuilder.DropColumn(
                name: "RecipientIdentifier",
                table: "NotebookShares");

            migrationBuilder.DropColumn(
                name: "Role",
                table: "NotebookShares");

            migrationBuilder.DropColumn(
                name: "Id",
                table: "NotebookAccessCodes");

            migrationBuilder.DropColumn(
                name: "Enabled",
                table: "NotebookAccessCodes");

            migrationBuilder.RenameColumn(
                name: "Code",
                table: "NotebookAccessCodes",
                newName: "ProtectedCode");

            migrationBuilder.AlterColumn<Guid>(
                name: "RecipientId",
                table: "NotebookShares",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Visibility",
                table: "Notebooks",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "Private",
                oldClrType: typeof(string),
                oldType: "character varying(16)",
                oldMaxLength: 16);

            migrationBuilder.AddColumn<string>(
                name: "Icon",
                table: "Notebooks",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsPinned",
                table: "Notebooks",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AlterColumn<string>(
                name: "ProtectedCode",
                table: "NotebookAccessCodes",
                type: "text",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(128)",
                oldMaxLength: 128);

            migrationBuilder.AddPrimaryKey(
                name: "PK_NotebookShares",
                table: "NotebookShares",
                columns: new[] { "NotebookId", "RecipientId" });

            migrationBuilder.AddPrimaryKey(
                name: "PK_NotebookAccessCodes",
                table: "NotebookAccessCodes",
                column: "NotebookId");

            migrationBuilder.CreateIndex(
                name: "IX_Pages_NotebookId_Active_UpdatedAtUtc",
                table: "Pages",
                columns: new[] { "NotebookId", "UpdatedAtUtc" },
                descending: new[] { false, true },
                filter: "\"TrashedAtUtc\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_NotebookShares_RecipientId_GrantedAtUtc_NotebookId",
                table: "NotebookShares",
                columns: new[] { "RecipientId", "GrantedAtUtc", "NotebookId" },
                descending: new[] { false, true, true });

            migrationBuilder.CreateIndex(
                name: "IX_Notebooks_Public_UpdatedAtUtc_Id",
                table: "Notebooks",
                columns: new[] { "UpdatedAtUtc", "Id" },
                descending: new bool[0],
                filter: "\"Visibility\" = 'Public' AND \"TrashedAtUtc\" IS NULL");

            migrationBuilder.Sql(
                "CREATE UNIQUE INDEX \"IX_Notebooks_OwnerId_LowerTitle\" ON \"Notebooks\" (\"OwnerId\", lower(\"Title\"));"
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP INDEX IF EXISTS \"IX_Notebooks_OwnerId_LowerTitle\";");

            migrationBuilder.DropIndex(
                name: "IX_Pages_NotebookId_Active_UpdatedAtUtc",
                table: "Pages");

            migrationBuilder.DropPrimaryKey(
                name: "PK_NotebookShares",
                table: "NotebookShares");

            migrationBuilder.DropIndex(
                name: "IX_NotebookShares_RecipientId_GrantedAtUtc_NotebookId",
                table: "NotebookShares");

            migrationBuilder.DropIndex(
                name: "IX_Notebooks_Public_UpdatedAtUtc_Id",
                table: "Notebooks");

            migrationBuilder.DropPrimaryKey(
                name: "PK_NotebookAccessCodes",
                table: "NotebookAccessCodes");

            migrationBuilder.DropColumn(
                name: "Icon",
                table: "Notebooks");

            migrationBuilder.DropColumn(
                name: "IsPinned",
                table: "Notebooks");

            migrationBuilder.RenameColumn(
                name: "ProtectedCode",
                table: "NotebookAccessCodes",
                newName: "Code");

            migrationBuilder.AlterColumn<Guid>(
                name: "RecipientId",
                table: "NotebookShares",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<Guid>(
                name: "Id",
                table: "NotebookShares",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<string>(
                name: "RecipientIdentifier",
                table: "NotebookShares",
                type: "character varying(256)",
                maxLength: 256,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Role",
                table: "NotebookShares",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AlterColumn<string>(
                name: "Visibility",
                table: "Notebooks",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(16)",
                oldMaxLength: 16,
                oldDefaultValue: "Private");

            migrationBuilder.AlterColumn<string>(
                name: "Code",
                table: "NotebookAccessCodes",
                type: "character varying(128)",
                maxLength: 128,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "text");

            migrationBuilder.AddColumn<Guid>(
                name: "Id",
                table: "NotebookAccessCodes",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<bool>(
                name: "Enabled",
                table: "NotebookAccessCodes",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddPrimaryKey(
                name: "PK_NotebookShares",
                table: "NotebookShares",
                column: "Id");

            migrationBuilder.AddPrimaryKey(
                name: "PK_NotebookAccessCodes",
                table: "NotebookAccessCodes",
                column: "Id");

            migrationBuilder.CreateIndex(
                name: "IX_NotebookShares_NotebookId_RecipientId",
                table: "NotebookShares",
                columns: new[] { "NotebookId", "RecipientId" },
                unique: true,
                filter: "\"RecipientId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_NotebookShares_NotebookId_RecipientIdentifier",
                table: "NotebookShares",
                columns: new[] { "NotebookId", "RecipientIdentifier" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_NotebookShares_Pending_RecipientIdentifier",
                table: "NotebookShares",
                column: "RecipientIdentifier",
                filter: "\"RecipientId\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_NotebookShares_RecipientId_GrantedAtUtc",
                table: "NotebookShares",
                columns: new[] { "RecipientId", "GrantedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_Notebooks_Description_Trgm",
                table: "Notebooks",
                column: "Description")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "IX_Notebooks_OwnerId_TrashedAtUtc",
                table: "Notebooks",
                columns: new[] { "OwnerId", "TrashedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_Notebooks_Title_Trgm",
                table: "Notebooks",
                column: "Title")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "IX_Notebooks_Visibility_TrashedAtUtc_UpdatedAtUtc",
                table: "Notebooks",
                columns: new[] { "Visibility", "TrashedAtUtc", "UpdatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_NotebookAccessCodes_NotebookId",
                table: "NotebookAccessCodes",
                column: "NotebookId",
                unique: true);
        }
    }
}
