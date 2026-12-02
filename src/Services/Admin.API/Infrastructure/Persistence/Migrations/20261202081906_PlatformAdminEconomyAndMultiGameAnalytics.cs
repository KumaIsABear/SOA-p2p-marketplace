using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Admin.API.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PlatformAdminEconomyAndMultiGameAnalytics : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Price_Policy_Audits");

            migrationBuilder.DropTable(
                name: "Price_Policies");

            migrationBuilder.DropPrimaryKey(
                name: "PK_Market_Daily_Summaries",
                table: "Market_Daily_Summaries");

            migrationBuilder.DropIndex(
                name: "IX_Market_Daily_Summaries_TemplateId_Day",
                table: "Market_Daily_Summaries");

            migrationBuilder.AddColumn<Guid>(
                name: "GameId",
                table: "Trade_Facts",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "GameId",
                table: "Market_Daily_Summaries",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddPrimaryKey(
                name: "PK_Market_Daily_Summaries",
                table: "Market_Daily_Summaries",
                columns: new[] { "Day", "GameId", "TemplateId" });

            migrationBuilder.CreateTable(
                name: "Platform_Fee_Configs",
                columns: table => new
                {
                    ConfigId = table.Column<int>(type: "int", nullable: false),
                    FeeBasisPoints = table.Column<int>(type: "int", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Platform_Fee_Configs", x => x.ConfigId);
                    table.CheckConstraint("CK_Platform_Fee_Configs_FeeBps_Range", "[FeeBasisPoints] >= 0 AND [FeeBasisPoints] <= 5000");
                    table.CheckConstraint("CK_Platform_Fee_Configs_Version_Positive", "[Version] >= 1");
                });

            migrationBuilder.CreateTable(
                name: "Platform_Fee_Config_Audits",
                columns: table => new
                {
                    AuditId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ConfigId = table.Column<int>(type: "int", nullable: false),
                    ActorId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FeeBasisPoints = table.Column<int>(type: "int", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Platform_Fee_Config_Audits", x => x.AuditId);
                    table.ForeignKey(
                        name: "FK_Platform_Fee_Config_Audits_Platform_Fee_Configs_ConfigId",
                        column: x => x.ConfigId,
                        principalTable: "Platform_Fee_Configs",
                        principalColumn: "ConfigId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Trade_Facts_GameId_TemplateId_CompletedAt",
                table: "Trade_Facts",
                columns: new[] { "GameId", "TemplateId", "CompletedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Market_Daily_Summaries_GameId_TemplateId_Day",
                table: "Market_Daily_Summaries",
                columns: new[] { "GameId", "TemplateId", "Day" });

            migrationBuilder.CreateIndex(
                name: "IX_Platform_Fee_Config_Audits_ConfigId_Version",
                table: "Platform_Fee_Config_Audits",
                columns: new[] { "ConfigId", "Version" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Platform_Fee_Config_Audits");

            migrationBuilder.DropTable(
                name: "Platform_Fee_Configs");

            migrationBuilder.DropIndex(
                name: "IX_Trade_Facts_GameId_TemplateId_CompletedAt",
                table: "Trade_Facts");

            migrationBuilder.DropPrimaryKey(
                name: "PK_Market_Daily_Summaries",
                table: "Market_Daily_Summaries");

            migrationBuilder.DropIndex(
                name: "IX_Market_Daily_Summaries_GameId_TemplateId_Day",
                table: "Market_Daily_Summaries");

            migrationBuilder.DropColumn(
                name: "GameId",
                table: "Trade_Facts");

            migrationBuilder.DropColumn(
                name: "GameId",
                table: "Market_Daily_Summaries");

            migrationBuilder.AddPrimaryKey(
                name: "PK_Market_Daily_Summaries",
                table: "Market_Daily_Summaries",
                columns: new[] { "Day", "TemplateId" });

            migrationBuilder.CreateTable(
                name: "Price_Policies",
                columns: table => new
                {
                    TemplateId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BandBasisPoints = table.Column<int>(type: "int", nullable: false),
                    BasePrice = table.Column<long>(type: "bigint", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Price_Policies", x => x.TemplateId);
                    table.CheckConstraint("CK_Price_Policies_BandBasisPoints_Range", "[BandBasisPoints] >= 0 AND [BandBasisPoints] <= 9999");
                    table.CheckConstraint("CK_Price_Policies_BasePrice_Positive", "[BasePrice] >= 1");
                    table.CheckConstraint("CK_Price_Policies_Version_Positive", "[Version] >= 1");
                });

            migrationBuilder.CreateTable(
                name: "Price_Policy_Audits",
                columns: table => new
                {
                    AuditId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TemplateId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ActorId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BandBasisPoints = table.Column<int>(type: "int", nullable: false),
                    BasePrice = table.Column<long>(type: "bigint", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Price_Policy_Audits", x => x.AuditId);
                    table.ForeignKey(
                        name: "FK_Price_Policy_Audits_Price_Policies_TemplateId",
                        column: x => x.TemplateId,
                        principalTable: "Price_Policies",
                        principalColumn: "TemplateId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Market_Daily_Summaries_TemplateId_Day",
                table: "Market_Daily_Summaries",
                columns: new[] { "TemplateId", "Day" });

            migrationBuilder.CreateIndex(
                name: "IX_Price_Policy_Audits_TemplateId_CreatedAt",
                table: "Price_Policy_Audits",
                columns: new[] { "TemplateId", "CreatedAt" });
        }
    }
}
