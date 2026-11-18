using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
namespace QuettaRide.Migrations;
[DbContext(typeof(RideDb))]
[Migration("20261118052736_SpatialIntegrity")]
public class SpatialIntegrity:Migration
{
    protected override void Up(MigrationBuilder m)=>m.Sql("""
        CREATE EXTENSION IF NOT EXISTS postgis;
        ALTER TABLE "Position" ADD COLUMN "Geo" geography(Point,4326) GENERATED ALWAYS AS (ST_SetSRID(ST_MakePoint("Lng","Lat"),4326)::geography) STORED;
        CREATE INDEX "IX_Position_Geo" ON "Position" USING gist ("Geo");
        ALTER TABLE "TrackPoint" ADD COLUMN "Geo" geography(Point,4326) GENERATED ALWAYS AS (ST_SetSRID(ST_MakePoint("Lng","Lat"),4326)::geography) STORED;
        ALTER TABLE "Cash" ADD CHECK ("Collected" >= 0 AND "Expected" >= 0 AND "Commission" BETWEEN 0 AND "Expected");
        ALTER TABLE "Policy" ADD CHECK ("CommissionBps" BETWEEN 0 AND 10000 AND "RoundTo" > 0 AND "PerKm" >= 0);
        ALTER TABLE "Position" ADD CHECK ("Lat" BETWEEN -90 AND 90 AND "Lng" BETWEEN -180 AND 180 AND "Accuracy" > 0);
        ALTER TABLE "Trip" ADD CHECK ("State" IN ('Searching','Assigned','Arrived','InProgress','Completed','NoRiderFound','Cancelled'));
        """);
    protected override void Down(MigrationBuilder m)=>throw new NotSupportedException("Restore a verified backup to roll back the spatial schema.");
}
