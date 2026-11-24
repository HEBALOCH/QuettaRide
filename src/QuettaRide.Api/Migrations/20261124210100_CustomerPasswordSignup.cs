using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace QuettaRide.Migrations
{
    /// <inheritdoc />
    public partial class CustomerPasswordSignup : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CustomerCredential",
                columns: table => new
                {
                    AccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    PasswordHash = table.Column<string>(type: "text", nullable: false),
                    Cnic = table.Column<string>(type: "text", nullable: true),
                    Email = table.Column<string>(type: "text", nullable: true),
                    ResetCode = table.Column<string>(type: "text", nullable: true),
                    ResetUntil = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ResetAttempts = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomerCredential", x => x.AccountId);
                    table.ForeignKey(
                        name: "FK_CustomerCredential_Account_AccountId",
                        column: x => x.AccountId,
                        principalTable: "Account",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CustomerCredential");
        }
    }
}
