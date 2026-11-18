using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace QuettaRide.Migrations
{
    /// <inheritdoc />
    public partial class CashCorrectionsAndReoffers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Offer_TripId_RiderId",
                table: "Offer");

            migrationBuilder.AddColumn<long>(
                name: "Corrected",
                table: "Cash",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "CashCorrection",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CashId = table.Column<Guid>(type: "uuid", nullable: false),
                    Before = table.Column<long>(type: "bigint", nullable: false),
                    After = table.Column<long>(type: "bigint", nullable: false),
                    Reason = table.Column<string>(type: "text", nullable: false),
                    Operator = table.Column<string>(type: "text", nullable: false),
                    Operation = table.Column<string>(type: "text", nullable: false),
                    Created = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CashCorrection", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CashCorrection_Cash_CashId",
                        column: x => x.CashId,
                        principalTable: "Cash",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Offer_TripId_RiderId",
                table: "Offer",
                columns: new[] { "TripId", "RiderId" },
                unique: true,
                filter: "\"State\" = 'Pending'");

            migrationBuilder.CreateIndex(
                name: "IX_CashCorrection_CashId",
                table: "CashCorrection",
                column: "CashId");

            migrationBuilder.CreateIndex(
                name: "IX_CashCorrection_Operation",
                table: "CashCorrection",
                column: "Operation",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CashCorrection");

            migrationBuilder.DropIndex(
                name: "IX_Offer_TripId_RiderId",
                table: "Offer");

            migrationBuilder.DropColumn(
                name: "Corrected",
                table: "Cash");

            migrationBuilder.CreateIndex(
                name: "IX_Offer_TripId_RiderId",
                table: "Offer",
                columns: new[] { "TripId", "RiderId" },
                unique: true);
        }
    }
}
