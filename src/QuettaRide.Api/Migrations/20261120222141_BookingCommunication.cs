using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace QuettaRide.Migrations
{
    /// <inheritdoc />
    public partial class BookingCommunication : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "RideChannels",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    WhatsApp = table.Column<string>(type: "text", nullable: false),
                    JazzCash = table.Column<string>(type: "text", nullable: false),
                    Easypaisa = table.Column<string>(type: "text", nullable: false),
                    Bank = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RideChannels", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "RideMessage",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TripId = table.Column<Guid>(type: "uuid", nullable: false),
                    Sender = table.Column<Guid>(type: "uuid", nullable: false),
                    Operation = table.Column<Guid>(type: "uuid", nullable: false),
                    Text = table.Column<string>(type: "text", nullable: false),
                    Created = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RideMessage", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RideMessage_Trip_TripId",
                        column: x => x.TripId,
                        principalTable: "Trip",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "TripArrangement",
                columns: table => new
                {
                    TripId = table.Column<Guid>(type: "uuid", nullable: false),
                    PassengerName = table.Column<string>(type: "text", nullable: true),
                    PassengerPhone = table.Column<string>(type: "text", nullable: true),
                    PaymentChoice = table.Column<string>(type: "text", nullable: false),
                    FirstOffer = table.Column<long>(type: "bigint", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TripArrangement", x => x.TripId);
                    table.ForeignKey(
                        name: "FK_TripArrangement_Trip_TripId",
                        column: x => x.TripId,
                        principalTable: "Trip",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_RideMessage_TripId_Created",
                table: "RideMessage",
                columns: new[] { "TripId", "Created" });

            migrationBuilder.CreateIndex(
                name: "IX_RideMessage_TripId_Sender_Operation",
                table: "RideMessage",
                columns: new[] { "TripId", "Sender", "Operation" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "RideChannels");

            migrationBuilder.DropTable(
                name: "RideMessage");

            migrationBuilder.DropTable(
                name: "TripArrangement");
        }
    }
}
