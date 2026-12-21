// Назначение: Миграция схемы базы данных: 20261218113021_ExchangeTrading.
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InvestmentPortfolio.Data.Migrations
{
    /// <inheritdoc />
    public partial class ExchangeTrading : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "CashBalance",
                table: "Users",
                type: "TEXT",
                precision: 18,
                scale: 6,
                nullable: false,
                defaultValue: 1000000m);

            migrationBuilder.AddColumn<int>(
                name: "OrderId",
                table: "Transactions",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ExchangeOrders",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    UserId = table.Column<int>(type: "INTEGER", nullable: false),
                    AssetId = table.Column<int>(type: "INTEGER", nullable: false),
                    Side = table.Column<string>(type: "TEXT", maxLength: 10, nullable: false),
                    Type = table.Column<string>(type: "TEXT", maxLength: 10, nullable: false),
                    Status = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    Quantity = table.Column<decimal>(type: "TEXT", precision: 18, scale: 6, nullable: false),
                    RemainingQuantity = table.Column<decimal>(type: "TEXT", precision: 18, scale: 6, nullable: false),
                    LimitPrice = table.Column<decimal>(type: "TEXT", precision: 18, scale: 6, nullable: true),
                    ExecutedValue = table.Column<decimal>(type: "TEXT", precision: 18, scale: 6, nullable: false),
                    CommissionPaid = table.Column<decimal>(type: "TEXT", precision: 18, scale: 6, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExchangeOrders", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ExchangeOrders_Assets_AssetId",
                        column: x => x.AssetId,
                        principalTable: "Assets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ExchangeOrders_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Transactions_OrderId",
                table: "Transactions",
                column: "OrderId");

            migrationBuilder.CreateIndex(
                name: "IX_ExchangeOrders_AssetId_Side_Status_CreatedAt",
                table: "ExchangeOrders",
                columns: new[] { "AssetId", "Side", "Status", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ExchangeOrders_UserId",
                table: "ExchangeOrders",
                column: "UserId");

            migrationBuilder.AddForeignKey(
                name: "FK_Transactions_ExchangeOrders_OrderId",
                table: "Transactions",
                column: "OrderId",
                principalTable: "ExchangeOrders",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Transactions_ExchangeOrders_OrderId",
                table: "Transactions");

            migrationBuilder.DropTable(
                name: "ExchangeOrders");

            migrationBuilder.DropIndex(
                name: "IX_Transactions_OrderId",
                table: "Transactions");

            migrationBuilder.DropColumn(
                name: "CashBalance",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "OrderId",
                table: "Transactions");
        }
    }
}
