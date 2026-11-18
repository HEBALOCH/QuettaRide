using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace QuettaRide.Migrations
{
    /// <inheritdoc />
    public partial class StaffPermissionsAndServiceSwitches : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ServiceSwitches",
                columns: table => new
                {
                    Code = table.Column<string>(type: "text", nullable: false),
                    Enabled = table.Column<bool>(type: "boolean", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ServiceSwitches", x => x.Code);
                });

            migrationBuilder.CreateTable(
                name: "StaffPermissions",
                columns: table => new
                {
                    Code = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StaffPermissions", x => x.Code);
                });

            migrationBuilder.CreateTable(
                name: "StaffRolePermissions",
                columns: table => new
                {
                    RoleId = table.Column<string>(type: "text", nullable: false),
                    Code = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StaffRolePermissions", x => new { x.RoleId, x.Code });
                    table.ForeignKey(
                        name: "FK_StaffRolePermissions_AspNetRoles_RoleId",
                        column: x => x.RoleId,
                        principalTable: "AspNetRoles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_StaffRolePermissions_StaffPermissions_Code",
                        column: x => x.Code,
                        principalTable: "StaffPermissions",
                        principalColumn: "Code",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "StaffUserPermissions",
                columns: table => new
                {
                    UserId = table.Column<string>(type: "text", nullable: false),
                    Code = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StaffUserPermissions", x => new { x.UserId, x.Code });
                    table.ForeignKey(
                        name: "FK_StaffUserPermissions_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_StaffUserPermissions_StaffPermissions_Code",
                        column: x => x.Code,
                        principalTable: "StaffPermissions",
                        principalColumn: "Code",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_StaffRolePermissions_Code",
                table: "StaffRolePermissions",
                column: "Code");

            migrationBuilder.CreateIndex(
                name: "IX_StaffUserPermissions_Code",
                table: "StaffUserPermissions",
                column: "Code");

            migrationBuilder.Sql("""
                INSERT INTO "AspNetRoles" ("Id","Name","NormalizedName","ConcurrencyStamp") VALUES
                    ('qr-staff-administrator','Administrator','ADMINISTRATOR','qr-staff-initial'),
                    ('qr-staff-dispatcher','Dispatcher','DISPATCHER','qr-staff-initial'),
                    ('qr-staff-support','Support','SUPPORT','qr-staff-initial'),
                    ('qr-staff-finance','Finance','FINANCE','qr-staff-initial'),
                    ('qr-staff-scopedadmin','ScopedAdmin','SCOPEDADMIN','qr-staff-initial')
                ON CONFLICT ("NormalizedName") DO NOTHING;
                INSERT INTO "StaffPermissions" ("Code") VALUES ('bookings'), ('dispatch'), ('riders'), ('merchants'), ('catalogue'), ('orders'), ('commutes'), ('support'), ('finance'), ('wallet'), ('companies'), ('bonuses'), ('instalments'), ('settings'), ('features');
                INSERT INTO "StaffRolePermissions" ("RoleId","Code")
                    SELECT r."Id", g.code FROM (VALUES ('bookings','Dispatcher'), ('bookings','Finance'), ('bookings','Support'), ('dispatch','Dispatcher'), ('riders','Dispatcher'), ('merchants','Dispatcher'), ('orders','Dispatcher'), ('commutes','Dispatcher'), ('support','Support'), ('finance','Finance'), ('wallet','Finance'), ('companies','Finance'), ('bonuses','Finance'), ('instalments','Finance')) AS g(code,name)
                    JOIN "AspNetRoles" r ON r."NormalizedName" = upper(g.name);
                INSERT INTO "ServiceSwitches" ("Code","Enabled","Version")
                    SELECT f.code, TRUE, 0 FROM (VALUES ('CustomerSignup'), ('PartnerSignup'), ('RiderChoice'), ('Ratings'), ('Bonus'), ('Ride'), ('Rental'), ('Parcel'), ('Shop'), ('Bike'), ('Rickshaw'), ('Car'), ('Batch'), ('Commute'), ('Sharing'), ('COD'), ('Company'), ('Deposit'), ('Withdrawal'), ('WalletPay'), ('Instalment')) AS f(code);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ServiceSwitches");

            migrationBuilder.DropTable(
                name: "StaffRolePermissions");

            migrationBuilder.DropTable(
                name: "StaffUserPermissions");

            migrationBuilder.DropTable(
                name: "StaffPermissions");
        }
    }
}
