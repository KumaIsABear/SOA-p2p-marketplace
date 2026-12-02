using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Wallet.API.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class BidHoldsAndSettlementReceipts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropPrimaryKey(
                name: "PK_FundHolds",
                table: "FundHolds");

            migrationBuilder.AddColumn<Guid>(
                name: "BidId",
                table: "WalletTransactions",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "TradeId",
                table: "FundHolds",
                type: "uniqueidentifier",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier");

            migrationBuilder.AddColumn<Guid>(
                name: "HoldId",
                table: "FundHolds",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "BidId",
                table: "FundHolds",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ListingId",
                table: "FundHolds",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Purpose",
                table: "FundHolds",
                type: "nvarchar(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddPrimaryKey(
                name: "PK_FundHolds",
                table: "FundHolds",
                column: "HoldId");

            migrationBuilder.CreateTable(
                name: "SettlementReceipts",
                columns: table => new
                {
                    TradeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BuyerId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SellerId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    GrossGem = table.Column<long>(type: "bigint", nullable: false),
                    FeeGem = table.Column<long>(type: "bigint", nullable: false),
                    SellerNetGem = table.Column<long>(type: "bigint", nullable: false),
                    LedgerEntryIdsJson = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: false),
                    SettledAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Signature = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SettlementReceipts", x => x.TradeId);
                    table.CheckConstraint("CK_SettlementReceipts_FeeGem_NonNegative", "[FeeGem] >= 0");
                    table.CheckConstraint("CK_SettlementReceipts_GrossGem_Positive", "[GrossGem] > 0");
                    table.CheckConstraint("CK_SettlementReceipts_SellerNetGem_NonNegative", "[SellerNetGem] >= 0");
                });

            migrationBuilder.CreateIndex(
                name: "IX_WalletTransactions_BidId",
                table: "WalletTransactions",
                column: "BidId");

            migrationBuilder.CreateIndex(
                name: "IX_FundHolds_ListingId",
                table: "FundHolds",
                column: "ListingId");

            migrationBuilder.CreateIndex(
                name: "UX_FundHolds_BidId",
                table: "FundHolds",
                column: "BidId",
                unique: true,
                filter: "[BidId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_FundHolds_TradeId",
                table: "FundHolds",
                column: "TradeId",
                unique: true,
                filter: "[TradeId] IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_FundHolds_Purpose_Valid",
                table: "FundHolds",
                sql: "[Purpose] IN ('DirectTrade', 'AuctionBid')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_FundHolds_Reference_Valid",
                table: "FundHolds",
                sql: "([Purpose] = 'DirectTrade' AND [TradeId] IS NOT NULL) OR ([Purpose] = 'AuctionBid' AND [BidId] IS NOT NULL AND [ListingId] IS NOT NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SettlementReceipts");

            migrationBuilder.DropIndex(
                name: "IX_WalletTransactions_BidId",
                table: "WalletTransactions");

            migrationBuilder.DropPrimaryKey(
                name: "PK_FundHolds",
                table: "FundHolds");

            migrationBuilder.DropIndex(
                name: "IX_FundHolds_ListingId",
                table: "FundHolds");

            migrationBuilder.DropIndex(
                name: "UX_FundHolds_BidId",
                table: "FundHolds");

            migrationBuilder.DropIndex(
                name: "UX_FundHolds_TradeId",
                table: "FundHolds");

            migrationBuilder.DropCheckConstraint(
                name: "CK_FundHolds_Purpose_Valid",
                table: "FundHolds");

            migrationBuilder.DropCheckConstraint(
                name: "CK_FundHolds_Reference_Valid",
                table: "FundHolds");

            migrationBuilder.DropColumn(
                name: "BidId",
                table: "WalletTransactions");

            migrationBuilder.DropColumn(
                name: "HoldId",
                table: "FundHolds");

            migrationBuilder.DropColumn(
                name: "BidId",
                table: "FundHolds");

            migrationBuilder.DropColumn(
                name: "ListingId",
                table: "FundHolds");

            migrationBuilder.DropColumn(
                name: "Purpose",
                table: "FundHolds");

            migrationBuilder.AlterColumn<Guid>(
                name: "TradeId",
                table: "FundHolds",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier",
                oldNullable: true);

            migrationBuilder.AddPrimaryKey(
                name: "PK_FundHolds",
                table: "FundHolds",
                column: "TradeId");
        }
    }
}
