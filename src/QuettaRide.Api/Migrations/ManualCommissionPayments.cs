using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace QuettaRide.Migrations;

[DbContext(typeof(RideDb))]
[Migration("20261124210000_ManualCommissionPayments")]
public sealed class ManualCommissionPayments : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(ManualPayments.Schema);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Restore a verified backup to roll back commission payment records.");
}
