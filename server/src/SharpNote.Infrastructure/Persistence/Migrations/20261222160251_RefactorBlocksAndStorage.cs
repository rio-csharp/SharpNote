using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SharpNote.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RefactorBlocksAndStorage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "UserStorageConfigs");

            migrationBuilder.DropTable(
                name: "UserVaults");

            migrationBuilder.DropIndex(
                name: "IX_MediaAssets_StorageProvider_Sha256",
                table: "MediaAssets");

            migrationBuilder.DropIndex(
                name: "IX_MediaAssets_StorageProvider_StorageKey",
                table: "MediaAssets");

            migrationBuilder.DropIndex(
                name: "IX_Blocks_PageId_ParentBlockId_SortKey",
                table: "Blocks");

            migrationBuilder.DropColumn(
                name: "ExternalUrl",
                table: "MediaAssets");

            migrationBuilder.DropColumn(
                name: "StorageProvider",
                table: "MediaAssets");

            migrationBuilder.DropColumn(
                name: "CreatedAtUtc",
                table: "Blocks");

            migrationBuilder.DropColumn(
                name: "UpdatedAtUtc",
                table: "Blocks");

            migrationBuilder.AddColumn<long>(
                name: "MaxFileSizeBytes",
                table: "Users",
                type: "bigint",
                nullable: false,
                defaultValue: 20971520L);

            migrationBuilder.AddColumn<long>(
                name: "StorageQuotaBytes",
                table: "Users",
                type: "bigint",
                nullable: false,
                defaultValue: 1073741824L);

            migrationBuilder.CreateIndex(
                name: "IX_MediaAssets_StorageKey",
                table: "MediaAssets",
                column: "StorageKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Blocks_PageId_ParentBlockId_SortKey_Id",
                table: "Blocks",
                columns: new[] { "PageId", "ParentBlockId", "SortKey", "Id" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_Blocks_ParentBlockId_NotSelf",
                table: "Blocks",
                sql: "\"ParentBlockId\" IS DISTINCT FROM \"Id\"");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_MediaAssets_StorageKey",
                table: "MediaAssets");

            migrationBuilder.DropIndex(
                name: "IX_Blocks_PageId_ParentBlockId_SortKey_Id",
                table: "Blocks");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Blocks_ParentBlockId_NotSelf",
                table: "Blocks");

            migrationBuilder.DropColumn(
                name: "MaxFileSizeBytes",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "StorageQuotaBytes",
                table: "Users");

            migrationBuilder.AddColumn<string>(
                name: "ExternalUrl",
                table: "MediaAssets",
                type: "character varying(2048)",
                maxLength: 2048,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "StorageProvider",
                table: "MediaAssets",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CreatedAtUtc",
                table: "Blocks",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "UpdatedAtUtc",
                table: "Blocks",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

            migrationBuilder.CreateTable(
                name: "UserStorageConfigs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AccessKeyId = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    Bucket = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Enabled = table.Column<bool>(type: "boolean", nullable: false),
                    EncryptedSecretAccessKey = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: false),
                    Endpoint = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    ForcePathStyle = table.Column<bool>(type: "boolean", nullable: false),
                    PublicBaseUrl = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    Region = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserStorageConfigs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_UserStorageConfigs_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "UserVaults",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Iterations = table.Column<int>(type: "integer", nullable: false),
                    KeyVerifierCiphertext = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    SaltBase64 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserVaults", x => x.Id);
                    table.ForeignKey(
                        name: "FK_UserVaults_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MediaAssets_StorageProvider_Sha256",
                table: "MediaAssets",
                columns: new[] { "StorageProvider", "Sha256" });

            migrationBuilder.CreateIndex(
                name: "IX_MediaAssets_StorageProvider_StorageKey",
                table: "MediaAssets",
                columns: new[] { "StorageProvider", "StorageKey" });

            migrationBuilder.CreateIndex(
                name: "IX_Blocks_PageId_ParentBlockId_SortKey",
                table: "Blocks",
                columns: new[] { "PageId", "ParentBlockId", "SortKey" });

            migrationBuilder.CreateIndex(
                name: "IX_UserStorageConfigs_UserId",
                table: "UserStorageConfigs",
                column: "UserId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_UserVaults_UserId",
                table: "UserVaults",
                column: "UserId",
                unique: true);
        }
    }
}
