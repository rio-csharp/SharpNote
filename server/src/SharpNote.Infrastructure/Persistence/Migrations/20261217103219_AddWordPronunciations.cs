using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SharpNote.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddWordPronunciations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PronunciationDailyUsages",
                columns: table => new
                {
                    DateUtc = table.Column<DateOnly>(type: "date", nullable: false),
                    RequestCount = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PronunciationDailyUsages", x => x.DateUtc);
                });

            migrationBuilder.CreateTable(
                name: "WordPronunciations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    NormalizedWord = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    DisplayWord = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Phonetic = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    AudioStorageKey = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    ContentType = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    SizeBytes = table.Column<long>(type: "bigint", nullable: true),
                    Sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    Provider = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WordPronunciations", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_WordPronunciations_NormalizedWord",
                table: "WordPronunciations",
                column: "NormalizedWord",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PronunciationDailyUsages");

            migrationBuilder.DropTable(
                name: "WordPronunciations");
        }
    }
}
