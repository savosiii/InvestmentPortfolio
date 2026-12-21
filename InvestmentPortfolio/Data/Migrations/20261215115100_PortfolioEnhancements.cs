// Назначение: Миграция схемы базы данных: 20261215115100_PortfolioEnhancements.
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InvestmentPortfolio.Data.Migrations
{
    /// <inheritdoc />
    public partial class PortfolioEnhancements : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                INSERT INTO Users (Username, NormalizedUsername, PasswordHash, PasswordSalt, IsAdministrator, IsBlocked, CreatedAt)
                SELECT 'admin', 'ADMIN', '8Rz+upiGaWHKSQOyVpb7eoXv6kfAt7NVJaqgaCrHCX8=', 'AAECAwQFBgcICQoLDA0ODw==', 1, 0, datetime('now')
                WHERE NOT EXISTS (SELECT 1 FROM Users WHERE NormalizedUsername = 'ADMIN');

                UPDATE Transactions
                SET UserId = (SELECT Id FROM Users WHERE NormalizedUsername = 'ADMIN')
                WHERE UserId IS NULL;
                """);

            migrationBuilder.AlterColumn<int>(
                name: "UserId",
                table: "Transactions",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "INTEGER",
                oldNullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Comment",
                table: "Transactions",
                type: "TEXT",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateTable(
                name: "PortfolioTargets",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    UserId = table.Column<int>(type: "INTEGER", nullable: false),
                    AssetId = table.Column<int>(type: "INTEGER", nullable: false),
                    TargetAllocationPercent = table.Column<decimal>(type: "TEXT", precision: 5, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PortfolioTargets", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PortfolioTargets_Assets_AssetId",
                        column: x => x.AssetId,
                        principalTable: "Assets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_PortfolioTargets_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PortfolioTargets_AssetId",
                table: "PortfolioTargets",
                column: "AssetId");

            migrationBuilder.CreateIndex(
                name: "IX_PortfolioTargets_UserId_AssetId",
                table: "PortfolioTargets",
                columns: new[] { "UserId", "AssetId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PortfolioTargets");

            migrationBuilder.DropColumn(
                name: "Comment",
                table: "Transactions");

            migrationBuilder.AlterColumn<int>(
                name: "UserId",
                table: "Transactions",
                type: "INTEGER",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "INTEGER");
        }
    }
}
