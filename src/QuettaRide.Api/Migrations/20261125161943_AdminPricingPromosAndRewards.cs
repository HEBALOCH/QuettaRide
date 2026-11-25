using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace QuettaRide.Migrations
{
    /// <inheritdoc />
    public partial class AdminPricingPromosAndRewards : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CategoryFare",
                columns: table => new
                {
                    Vehicle = table.Column<string>(type: "text", nullable: false),
                    Base = table.Column<long>(type: "bigint", nullable: false),
                    Km = table.Column<long>(type: "bigint", nullable: false),
                    Minute = table.Column<long>(type: "bigint", nullable: false),
                    Minimum = table.Column<long>(type: "bigint", nullable: false),
                    FuelKm = table.Column<long>(type: "bigint", nullable: false),
                    PeakFrom = table.Column<int>(type: "integer", nullable: false),
                    PeakTo = table.Column<int>(type: "integer", nullable: false),
                    PeakPercent = table.Column<int>(type: "integer", nullable: false),
                    Peak = table.Column<bool>(type: "boolean", nullable: false),
                    TaxBps = table.Column<int>(type: "integer", nullable: false),
                    CommissionBps = table.Column<int>(type: "integer", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CategoryFare", x => x.Vehicle);
                });

            migrationBuilder.CreateTable(
                name: "CustomerRating",
                columns: table => new
                {
                    TripId = table.Column<Guid>(type: "uuid", nullable: false),
                    Stars = table.Column<int>(type: "integer", nullable: false),
                    Comment = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomerRating", x => x.TripId);
                });

            migrationBuilder.CreateTable(
                name: "PromoRule",
                columns: table => new
                {
                    Code = table.Column<string>(type: "text", nullable: false),
                    Kind = table.Column<string>(type: "text", nullable: false),
                    Value = table.Column<int>(type: "integer", nullable: false),
                    Minimum = table.Column<long>(type: "bigint", nullable: false),
                    Cap = table.Column<long>(type: "bigint", nullable: false),
                    Limit = table.Column<int>(type: "integer", nullable: false),
                    Used = table.Column<int>(type: "integer", nullable: false),
                    Active = table.Column<bool>(type: "boolean", nullable: false),
                    Ends = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PromoRule", x => x.Code);
                });

            migrationBuilder.CreateTable(
                name: "RideTarget",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Period = table.Column<string>(type: "text", nullable: false),
                    Metric = table.Column<string>(type: "text", nullable: false),
                    Threshold = table.Column<long>(type: "bigint", nullable: false),
                    Reward = table.Column<long>(type: "bigint", nullable: false),
                    Automatic = table.Column<bool>(type: "boolean", nullable: false),
                    Starts = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RideTarget", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "TargetAward",
                columns: table => new
                {
                    Operation = table.Column<string>(type: "text", nullable: false),
                    RiderId = table.Column<Guid>(type: "uuid", nullable: false),
                    TargetId = table.Column<Guid>(type: "uuid", nullable: false),
                    PeriodStart = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Posted = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TargetAward", x => x.Operation);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CategoryFare");

            migrationBuilder.DropTable(
                name: "CustomerRating");

            migrationBuilder.DropTable(
                name: "PromoRule");

            migrationBuilder.DropTable(
                name: "RideTarget");

            migrationBuilder.DropTable(
                name: "TargetAward");
        }
    }
}
