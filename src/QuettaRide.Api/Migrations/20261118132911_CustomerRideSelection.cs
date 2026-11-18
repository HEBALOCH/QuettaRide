using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace QuettaRide.Migrations
{
    /// <inheritdoc />
    public partial class CustomerRideSelection : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "CustomerChooses",
                table: "Trip",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "SearchRestarted",
                table: "Trip",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FareBasisJson",
                table: "Quote",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CustomerChooses",
                table: "Trip");

            migrationBuilder.DropColumn(
                name: "SearchRestarted",
                table: "Trip");

            migrationBuilder.DropColumn(
                name: "FareBasisJson",
                table: "Quote");
        }
    }
}
