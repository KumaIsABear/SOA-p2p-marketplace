using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventory.API.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MultiGameAndTransferReceipt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_InventoryItems_Inventories_OwnerId",
                table: "InventoryItems");

            migrationBuilder.DropIndex(
                name: "IX_InventoryItems_OwnerId",
                table: "InventoryItems");

            migrationBuilder.DropPrimaryKey(
                name: "PK_Inventories",
                table: "Inventories");

            migrationBuilder.DropColumn(
                name: "Rarity",
                table: "ItemTemplates");

            migrationBuilder.RenameColumn(
                name: "Category",
                table: "ItemTemplates",
                newName: "ExternalItemCode");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "DeliveredAt",
                table: "ItemTransfers",
                type: "datetimeoffset",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

            migrationBuilder.AddColumn<Guid>(
                name: "GameId",
                table: "ItemTransfers",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<string>(
                name: "ReceiptSignature",
                table: "ItemTransfers",
                type: "nvarchar(128)",
                maxLength: 128,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<Guid>(
                name: "TransferId",
                table: "ItemTransfers",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "GameId",
                table: "ItemTemplates",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "GameId",
                table: "ItemLocks",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "GameId",
                table: "InventoryItems",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<string>(
                name: "ItemMetadataJson",
                table: "InventoryItems",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<Guid>(
                name: "GameId",
                table: "Inventories",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddPrimaryKey(
                name: "PK_Inventories",
                table: "Inventories",
                columns: new[] { "UserId", "GameId" });

            migrationBuilder.CreateTable(
                name: "Games",
                columns: table => new
                {
                    GameId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    GameCode = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false, defaultValue: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Games", x => x.GameId);
                });

            migrationBuilder.CreateIndex(
                name: "UX_ItemTransfers_TransferId",
                table: "ItemTransfers",
                column: "TransferId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_ItemTemplates_Game_ExternalCode",
                table: "ItemTemplates",
                columns: new[] { "GameId", "ExternalItemCode" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_InventoryItems_OwnerId_GameId",
                table: "InventoryItems",
                columns: new[] { "OwnerId", "GameId" });

            migrationBuilder.CreateIndex(
                name: "IX_Inventories_GameId",
                table: "Inventories",
                column: "GameId");

            migrationBuilder.CreateIndex(
                name: "UX_Games_GameCode",
                table: "Games",
                column: "GameCode",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Inventories_Games_GameId",
                table: "Inventories",
                column: "GameId",
                principalTable: "Games",
                principalColumn: "GameId",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_InventoryItems_Inventories_OwnerId_GameId",
                table: "InventoryItems",
                columns: new[] { "OwnerId", "GameId" },
                principalTable: "Inventories",
                principalColumns: new[] { "UserId", "GameId" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ItemTemplates_Games_GameId",
                table: "ItemTemplates",
                column: "GameId",
                principalTable: "Games",
                principalColumn: "GameId",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Inventories_Games_GameId",
                table: "Inventories");

            migrationBuilder.DropForeignKey(
                name: "FK_InventoryItems_Inventories_OwnerId_GameId",
                table: "InventoryItems");

            migrationBuilder.DropForeignKey(
                name: "FK_ItemTemplates_Games_GameId",
                table: "ItemTemplates");

            migrationBuilder.DropTable(
                name: "Games");

            migrationBuilder.DropIndex(
                name: "UX_ItemTransfers_TransferId",
                table: "ItemTransfers");

            migrationBuilder.DropIndex(
                name: "UX_ItemTemplates_Game_ExternalCode",
                table: "ItemTemplates");

            migrationBuilder.DropIndex(
                name: "IX_InventoryItems_OwnerId_GameId",
                table: "InventoryItems");

            migrationBuilder.DropPrimaryKey(
                name: "PK_Inventories",
                table: "Inventories");

            migrationBuilder.DropIndex(
                name: "IX_Inventories_GameId",
                table: "Inventories");

            migrationBuilder.DropColumn(
                name: "DeliveredAt",
                table: "ItemTransfers");

            migrationBuilder.DropColumn(
                name: "GameId",
                table: "ItemTransfers");

            migrationBuilder.DropColumn(
                name: "ReceiptSignature",
                table: "ItemTransfers");

            migrationBuilder.DropColumn(
                name: "TransferId",
                table: "ItemTransfers");

            migrationBuilder.DropColumn(
                name: "GameId",
                table: "ItemTemplates");

            migrationBuilder.DropColumn(
                name: "GameId",
                table: "ItemLocks");

            migrationBuilder.DropColumn(
                name: "GameId",
                table: "InventoryItems");

            migrationBuilder.DropColumn(
                name: "ItemMetadataJson",
                table: "InventoryItems");

            migrationBuilder.DropColumn(
                name: "GameId",
                table: "Inventories");

            migrationBuilder.RenameColumn(
                name: "ExternalItemCode",
                table: "ItemTemplates",
                newName: "Category");

            migrationBuilder.AddColumn<string>(
                name: "Rarity",
                table: "ItemTemplates",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddPrimaryKey(
                name: "PK_Inventories",
                table: "Inventories",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_InventoryItems_OwnerId",
                table: "InventoryItems",
                column: "OwnerId");

            migrationBuilder.AddForeignKey(
                name: "FK_InventoryItems_Inventories_OwnerId",
                table: "InventoryItems",
                column: "OwnerId",
                principalTable: "Inventories",
                principalColumn: "UserId",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
