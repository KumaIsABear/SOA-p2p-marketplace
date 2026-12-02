using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Marketplace.API.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddMultiGameAuctionEscrow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "Rarity",
                table: "Listings",
                newName: "GameCode");

            migrationBuilder.RenameColumn(
                name: "PolicyVersion",
                table: "Listings",
                newName: "StartingPrice");

            migrationBuilder.RenameColumn(
                name: "Category",
                table: "Listings",
                newName: "ExternalItemCode");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ConfirmDeadlineAt",
                table: "Trade_Histories",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ConfirmedAt",
                table: "Trade_Histories",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DisputeReason",
                table: "Trade_Histories",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "DisputedAt",
                table: "Trade_Histories",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "GameId",
                table: "Trade_Histories",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<string>(
                name: "SettlementReceiptJson",
                table: "Trade_Histories",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TransferReceiptJson",
                table: "Trade_Histories",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "WinningBidId",
                table: "Trade_Histories",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ConfirmDeadlineAt",
                table: "Saga_States",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DisputeReason",
                table: "Saga_States",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "GameId",
                table: "Saga_States",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<string>(
                name: "SettlementReceiptJson",
                table: "Saga_States",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TransferReceiptJson",
                table: "Saga_States",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "WinningBidId",
                table: "Saga_States",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "BidCount",
                table: "Listings",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<long>(
                name: "CurrentHighestBid",
                table: "Listings",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "EndsAt",
                table: "Listings",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "GameId",
                table: "Listings",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<string>(
                name: "GameName",
                table: "Listings",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<Guid>(
                name: "HighestBidderId",
                table: "Listings",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ItemMetadataJson",
                table: "Listings",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<string>(
                name: "ListingType",
                table: "Listings",
                type: "nvarchar(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<long>(
                name: "MinBidIncrement",
                table: "Listings",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<Guid>(
                name: "WinningBidId",
                table: "Listings",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Bids",
                columns: table => new
                {
                    BidId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ListingId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BidderId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Amount = table.Column<long>(type: "bigint", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Bids", x => x.BidId);
                    table.ForeignKey(
                        name: "FK_Bids_Listings_ListingId",
                        column: x => x.ListingId,
                        principalTable: "Listings",
                        principalColumn: "ListingId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Trade_Histories_Status_ConfirmDeadlineAt",
                table: "Trade_Histories",
                columns: new[] { "Status", "ConfirmDeadlineAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Listings_GameId_Status",
                table: "Listings",
                columns: new[] { "GameId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_Listings_ListingType_Status_EndsAt",
                table: "Listings",
                columns: new[] { "ListingType", "Status", "EndsAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Bids_BidderId_Status",
                table: "Bids",
                columns: new[] { "BidderId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_Bids_ListingId_CreatedAt",
                table: "Bids",
                columns: new[] { "ListingId", "CreatedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Bids");

            migrationBuilder.DropIndex(
                name: "IX_Trade_Histories_Status_ConfirmDeadlineAt",
                table: "Trade_Histories");

            migrationBuilder.DropIndex(
                name: "IX_Listings_GameId_Status",
                table: "Listings");

            migrationBuilder.DropIndex(
                name: "IX_Listings_ListingType_Status_EndsAt",
                table: "Listings");

            migrationBuilder.DropColumn(
                name: "ConfirmDeadlineAt",
                table: "Trade_Histories");

            migrationBuilder.DropColumn(
                name: "ConfirmedAt",
                table: "Trade_Histories");

            migrationBuilder.DropColumn(
                name: "DisputeReason",
                table: "Trade_Histories");

            migrationBuilder.DropColumn(
                name: "DisputedAt",
                table: "Trade_Histories");

            migrationBuilder.DropColumn(
                name: "GameId",
                table: "Trade_Histories");

            migrationBuilder.DropColumn(
                name: "SettlementReceiptJson",
                table: "Trade_Histories");

            migrationBuilder.DropColumn(
                name: "TransferReceiptJson",
                table: "Trade_Histories");

            migrationBuilder.DropColumn(
                name: "WinningBidId",
                table: "Trade_Histories");

            migrationBuilder.DropColumn(
                name: "ConfirmDeadlineAt",
                table: "Saga_States");

            migrationBuilder.DropColumn(
                name: "DisputeReason",
                table: "Saga_States");

            migrationBuilder.DropColumn(
                name: "GameId",
                table: "Saga_States");

            migrationBuilder.DropColumn(
                name: "SettlementReceiptJson",
                table: "Saga_States");

            migrationBuilder.DropColumn(
                name: "TransferReceiptJson",
                table: "Saga_States");

            migrationBuilder.DropColumn(
                name: "WinningBidId",
                table: "Saga_States");

            migrationBuilder.DropColumn(
                name: "BidCount",
                table: "Listings");

            migrationBuilder.DropColumn(
                name: "CurrentHighestBid",
                table: "Listings");

            migrationBuilder.DropColumn(
                name: "EndsAt",
                table: "Listings");

            migrationBuilder.DropColumn(
                name: "GameId",
                table: "Listings");

            migrationBuilder.DropColumn(
                name: "GameName",
                table: "Listings");

            migrationBuilder.DropColumn(
                name: "HighestBidderId",
                table: "Listings");

            migrationBuilder.DropColumn(
                name: "ItemMetadataJson",
                table: "Listings");

            migrationBuilder.DropColumn(
                name: "ListingType",
                table: "Listings");

            migrationBuilder.DropColumn(
                name: "MinBidIncrement",
                table: "Listings");

            migrationBuilder.DropColumn(
                name: "WinningBidId",
                table: "Listings");

            migrationBuilder.RenameColumn(
                name: "StartingPrice",
                table: "Listings",
                newName: "PolicyVersion");

            migrationBuilder.RenameColumn(
                name: "GameCode",
                table: "Listings",
                newName: "Rarity");

            migrationBuilder.RenameColumn(
                name: "ExternalItemCode",
                table: "Listings",
                newName: "Category");
        }
    }
}
