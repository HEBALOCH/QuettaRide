using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace QuettaRide.Migrations
{
    /// <inheritdoc />
    public partial class MapZones : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MapZone",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    Kind = table.Column<string>(type: "text", nullable: false),
                    Geometry = table.Column<string>(type: "text", nullable: false),
                    Radius = table.Column<int>(type: "integer", nullable: false),
                    Enabled = table.Column<bool>(type: "boolean", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    Vehicle = table.Column<string>(type: "text", nullable: false),
                    RiderId = table.Column<Guid>(type: "uuid", nullable: true),
                    Online = table.Column<bool>(type: "boolean", nullable: false),
                    Pickup = table.Column<bool>(type: "boolean", nullable: false),
                    Dropoff = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MapZone", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MapZone_Enabled",
                table: "MapZone",
                column: "Enabled");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MapZone");
        }
    }
}
