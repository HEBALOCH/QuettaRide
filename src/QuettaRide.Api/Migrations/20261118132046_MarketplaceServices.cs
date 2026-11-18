using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace QuettaRide.Migrations
{
    /// <inheritdoc />
    public partial class MarketplaceServices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "CompanyId",
                table: "Trip",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "VehicleType",
                table: "Rider",
                type: "text",
                nullable: false,
                defaultValue: "Bike");

            migrationBuilder.AddColumn<long>(
                name: "HourlyRatePaisa",
                table: "Quote",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<int>(
                name: "RentalHours",
                table: "Quote",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "ServiceType",
                table: "Quote",
                type: "text",
                nullable: false,
                defaultValue: "Ride");

            migrationBuilder.AddColumn<string>(
                name: "VehicleType",
                table: "Quote",
                type: "text",
                nullable: false,
                defaultValue: "Bike");

            migrationBuilder.CreateTable(
                name: "BonusProgram",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    WeekStartUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    RequiredTrips = table.Column<int>(type: "integer", nullable: false),
                    RewardPaisa = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BonusProgram", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Company",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    Approved = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Company", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "DeliveryBatch",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CustomerId = table.Column<Guid>(type: "uuid", nullable: false),
                    Operation = table.Column<Guid>(type: "uuid", nullable: false),
                    PayloadHash = table.Column<string>(type: "text", nullable: false),
                    Pickup = table.Column<string>(type: "text", nullable: false),
                    Lat = table.Column<double>(type: "double precision", nullable: false),
                    Lng = table.Column<double>(type: "double precision", nullable: false),
                    Created = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DeliveryBatch", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DeliveryBatch_Account_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "Account",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "IncidentDetail",
                columns: table => new
                {
                    TicketId = table.Column<Guid>(type: "uuid", nullable: false),
                    Operation = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "text", nullable: false),
                    Occurred = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ExpensesPaisa = table.Column<long>(type: "bigint", nullable: true),
                    PolicyJson = table.Column<string>(type: "text", nullable: true),
                    InsurerReference = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IncidentDetail", x => x.TicketId);
                    table.ForeignKey(
                        name: "FK_IncidentDetail_Ticket_TicketId",
                        column: x => x.TicketId,
                        principalTable: "Ticket",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "InstalmentApplication",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CustomerId = table.Column<Guid>(type: "uuid", nullable: false),
                    QuoteId = table.Column<Guid>(type: "uuid", nullable: false),
                    Store = table.Column<string>(type: "text", nullable: false),
                    GoodsPaisa = table.Column<long>(type: "bigint", nullable: false),
                    Provider = table.Column<string>(type: "text", nullable: false),
                    ApplicationUrl = table.Column<string>(type: "text", nullable: false),
                    AcceptedTerms = table.Column<string>(type: "text", nullable: false),
                    ConsentedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Status = table.Column<string>(type: "text", nullable: false),
                    DecisionReference = table.Column<string>(type: "text", nullable: false),
                    ReviewedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InstalmentApplication", x => x.Id);
                    table.ForeignKey(
                        name: "FK_InstalmentApplication_Account_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "Account",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_InstalmentApplication_Quote_QuoteId",
                        column: x => x.QuoteId,
                        principalTable: "Quote",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Parcel",
                columns: table => new
                {
                    TripId = table.Column<Guid>(type: "uuid", nullable: false),
                    RecipientName = table.Column<string>(type: "text", nullable: false),
                    RecipientPhone = table.Column<string>(type: "text", nullable: false),
                    Description = table.Column<string>(type: "text", nullable: false),
                    CodPaisa = table.Column<long>(type: "bigint", nullable: false),
                    CollectedPaisa = table.Column<long>(type: "bigint", nullable: true),
                    CodeCipher = table.Column<string>(type: "text", nullable: true),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    DeliveredAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Parcel", x => x.TripId);
                    table.ForeignKey(
                        name: "FK_Parcel_Trip_TripId",
                        column: x => x.TripId,
                        principalTable: "Trip",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ShopBasket",
                columns: table => new
                {
                    QuoteId = table.Column<Guid>(type: "uuid", nullable: false),
                    StoreId = table.Column<string>(type: "text", nullable: false, defaultValue: ""),
                    Store = table.Column<string>(type: "text", nullable: false),
                    ItemsJson = table.Column<string>(type: "text", nullable: false),
                    GoodsPaisa = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ShopBasket", x => x.QuoteId);
                    table.ForeignKey(
                        name: "FK_ShopBasket_Quote_QuoteId",
                        column: x => x.QuoteId,
                        principalTable: "Quote",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ShopMerchant",
                columns: table => new
                {
                    Id = table.Column<string>(type: "text", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    Pickup = table.Column<string>(type: "text", nullable: false),
                    Lat = table.Column<double>(type: "double precision", nullable: false),
                    Lng = table.Column<double>(type: "double precision", nullable: false),
                    Listed = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ShopMerchant", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "TrainingCompletion",
                columns: table => new
                {
                    RiderId = table.Column<Guid>(type: "uuid", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    Score = table.Column<int>(type: "integer", nullable: false),
                    Total = table.Column<int>(type: "integer", nullable: false),
                    Completed = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TrainingCompletion", x => new { x.RiderId, x.Version });
                    table.ForeignKey(
                        name: "FK_TrainingCompletion_Account_RiderId",
                        column: x => x.RiderId,
                        principalTable: "Account",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "TripShare",
                columns: table => new
                {
                    TripId = table.Column<Guid>(type: "uuid", nullable: false),
                    RiderId = table.Column<Guid>(type: "uuid", nullable: false),
                    Digest = table.Column<string>(type: "text", nullable: false),
                    Until = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TripShare", x => x.TripId);
                    table.ForeignKey(
                        name: "FK_TripShare_Trip_TripId",
                        column: x => x.TripId,
                        principalTable: "Trip",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "WalletEntry",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    TripId = table.Column<Guid>(type: "uuid", nullable: true),
                    Kind = table.Column<string>(type: "text", nullable: false),
                    Amount = table.Column<long>(type: "bigint", nullable: false),
                    State = table.Column<string>(type: "text", nullable: false),
                    Operation = table.Column<string>(type: "text", nullable: false),
                    Reference = table.Column<string>(type: "text", nullable: false),
                    BankReference = table.Column<string>(type: "text", nullable: true),
                    Created = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WalletEntry", x => x.Id);
                    table.ForeignKey(
                        name: "FK_WalletEntry_Account_AccountId",
                        column: x => x.AccountId,
                        principalTable: "Account",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WalletEntry_Trip_TripId",
                        column: x => x.TripId,
                        principalTable: "Trip",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CommuteDeparture",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SeriesId = table.Column<Guid>(type: "uuid", nullable: false),
                    RiderId = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: true),
                    Pickup = table.Column<string>(type: "text", nullable: false),
                    Destination = table.Column<string>(type: "text", nullable: false),
                    StartUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    EndUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Capacity = table.Column<int>(type: "integer", nullable: false),
                    SeatFarePaisa = table.Column<long>(type: "bigint", nullable: false),
                    State = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CommuteDeparture", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CommuteDeparture_Account_RiderId",
                        column: x => x.RiderId,
                        principalTable: "Account",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CommuteDeparture_Company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "Company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CompanyCharge",
                columns: table => new
                {
                    TripId = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    RiderId = table.Column<Guid>(type: "uuid", nullable: false),
                    Amount = table.Column<long>(type: "bigint", nullable: false),
                    Commission = table.Column<long>(type: "bigint", nullable: false),
                    Created = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CompanyCharge", x => x.TripId);
                    table.ForeignKey(
                        name: "FK_CompanyCharge_Account_RiderId",
                        column: x => x.RiderId,
                        principalTable: "Account",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CompanyCharge_Company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "Company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CompanyCharge_Trip_TripId",
                        column: x => x.TripId,
                        principalTable: "Trip",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CompanyMember",
                columns: table => new
                {
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    CustomerId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CompanyMember", x => new { x.CompanyId, x.CustomerId });
                    table.ForeignKey(
                        name: "FK_CompanyMember_Account_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "Account",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CompanyMember_Company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "Company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DeliveryDrop",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    BatchId = table.Column<Guid>(type: "uuid", nullable: false),
                    Ordinal = table.Column<int>(type: "integer", nullable: false),
                    Destination = table.Column<string>(type: "text", nullable: false),
                    Lat = table.Column<double>(type: "double precision", nullable: false),
                    Lng = table.Column<double>(type: "double precision", nullable: false),
                    ParcelCipher = table.Column<string>(type: "text", nullable: false),
                    QuoteId = table.Column<Guid>(type: "uuid", nullable: true),
                    TripId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DeliveryDrop", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DeliveryDrop_DeliveryBatch_BatchId",
                        column: x => x.BatchId,
                        principalTable: "DeliveryBatch",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_DeliveryDrop_Quote_QuoteId",
                        column: x => x.QuoteId,
                        principalTable: "Quote",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DeliveryDrop_Trip_TripId",
                        column: x => x.TripId,
                        principalTable: "Trip",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ShopProduct",
                columns: table => new
                {
                    StoreId = table.Column<string>(type: "text", nullable: false),
                    Sku = table.Column<string>(type: "text", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    UnitPaisa = table.Column<long>(type: "bigint", nullable: false),
                    Available = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ShopProduct", x => new { x.StoreId, x.Sku });
                    table.ForeignKey(
                        name: "FK_ShopProduct_ShopMerchant_StoreId",
                        column: x => x.StoreId,
                        principalTable: "ShopMerchant",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CommuteSeat",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DepartureId = table.Column<Guid>(type: "uuid", nullable: false),
                    CustomerId = table.Column<Guid>(type: "uuid", nullable: false),
                    Reserved = table.Column<bool>(type: "boolean", nullable: false),
                    Updated = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CommuteSeat", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CommuteSeat_Account_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "Account",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CommuteSeat_CommuteDeparture_DepartureId",
                        column: x => x.DepartureId,
                        principalTable: "CommuteDeparture",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Trip_CompanyId",
                table: "Trip",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_BonusProgram_WeekStartUtc",
                table: "BonusProgram",
                column: "WeekStartUtc",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CommuteDeparture_CompanyId",
                table: "CommuteDeparture",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_CommuteDeparture_RiderId_StartUtc",
                table: "CommuteDeparture",
                columns: new[] { "RiderId", "StartUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_CommuteDeparture_SeriesId_StartUtc",
                table: "CommuteDeparture",
                columns: new[] { "SeriesId", "StartUtc" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CommuteSeat_CustomerId",
                table: "CommuteSeat",
                column: "CustomerId");

            migrationBuilder.CreateIndex(
                name: "IX_CommuteSeat_DepartureId_CustomerId",
                table: "CommuteSeat",
                columns: new[] { "DepartureId", "CustomerId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CompanyCharge_CompanyId_Created",
                table: "CompanyCharge",
                columns: new[] { "CompanyId", "Created" });

            migrationBuilder.CreateIndex(
                name: "IX_CompanyCharge_RiderId_Created",
                table: "CompanyCharge",
                columns: new[] { "RiderId", "Created" });

            migrationBuilder.CreateIndex(
                name: "IX_CompanyMember_CustomerId",
                table: "CompanyMember",
                column: "CustomerId");

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryBatch_CustomerId_Created",
                table: "DeliveryBatch",
                columns: new[] { "CustomerId", "Created" });

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryBatch_CustomerId_Operation",
                table: "DeliveryBatch",
                columns: new[] { "CustomerId", "Operation" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryDrop_BatchId_Ordinal",
                table: "DeliveryDrop",
                columns: new[] { "BatchId", "Ordinal" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryDrop_QuoteId",
                table: "DeliveryDrop",
                column: "QuoteId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryDrop_TripId",
                table: "DeliveryDrop",
                column: "TripId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_IncidentDetail_Operation",
                table: "IncidentDetail",
                column: "Operation",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_InstalmentApplication_CustomerId_ConsentedAt",
                table: "InstalmentApplication",
                columns: new[] { "CustomerId", "ConsentedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_InstalmentApplication_QuoteId",
                table: "InstalmentApplication",
                column: "QuoteId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TripShare_Digest",
                table: "TripShare",
                column: "Digest",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WalletEntry_AccountId_Operation",
                table: "WalletEntry",
                columns: new[] { "AccountId", "Operation" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WalletEntry_BankReference",
                table: "WalletEntry",
                column: "BankReference",
                unique: true,
                filter: "\"BankReference\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_WalletEntry_TripId_Kind",
                table: "WalletEntry",
                columns: new[] { "TripId", "Kind" },
                unique: true,
                filter: "\"TripId\" IS NOT NULL");

            migrationBuilder.AddForeignKey(
                name: "FK_Trip_Company_CompanyId",
                table: "Trip",
                column: "CompanyId",
                principalTable: "Company",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Trip_Company_CompanyId",
                table: "Trip");

            migrationBuilder.DropTable(
                name: "BonusProgram");

            migrationBuilder.DropTable(
                name: "CommuteSeat");

            migrationBuilder.DropTable(
                name: "CompanyCharge");

            migrationBuilder.DropTable(
                name: "CompanyMember");

            migrationBuilder.DropTable(
                name: "DeliveryDrop");

            migrationBuilder.DropTable(
                name: "IncidentDetail");

            migrationBuilder.DropTable(
                name: "InstalmentApplication");

            migrationBuilder.DropTable(
                name: "Parcel");

            migrationBuilder.DropTable(
                name: "ShopBasket");

            migrationBuilder.DropTable(
                name: "ShopProduct");

            migrationBuilder.DropTable(
                name: "TrainingCompletion");

            migrationBuilder.DropTable(
                name: "TripShare");

            migrationBuilder.DropTable(
                name: "WalletEntry");

            migrationBuilder.DropTable(
                name: "CommuteDeparture");

            migrationBuilder.DropTable(
                name: "DeliveryBatch");

            migrationBuilder.DropTable(
                name: "ShopMerchant");

            migrationBuilder.DropTable(
                name: "Company");

            migrationBuilder.DropIndex(
                name: "IX_Trip_CompanyId",
                table: "Trip");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                table: "Trip");

            migrationBuilder.DropColumn(
                name: "VehicleType",
                table: "Rider");

            migrationBuilder.DropColumn(
                name: "HourlyRatePaisa",
                table: "Quote");

            migrationBuilder.DropColumn(
                name: "RentalHours",
                table: "Quote");

            migrationBuilder.DropColumn(
                name: "ServiceType",
                table: "Quote");

            migrationBuilder.DropColumn(
                name: "VehicleType",
                table: "Quote");
        }
    }
}
