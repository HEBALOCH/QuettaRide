using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace QuettaRide.Migrations
{
    /// <inheritdoc />
    public partial class DashboardVehicleRates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PublishedVehicleRate",
                columns: table => new
                {
                    VehicleType = table.Column<string>(type: "text", nullable: false),
                    FareMultiplierBps = table.Column<int>(type: "integer", nullable: false),
                    HourlyRatePaisa = table.Column<long>(type: "bigint", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PublishedVehicleRate", x => x.VehicleType);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PublishedVehicleRate");
        }
    }
}
