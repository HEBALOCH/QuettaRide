using Microsoft.EntityFrameworkCore;

namespace QuettaRide;

public sealed class Company : Row
{
    public string Name { get; set; } = "";
    public bool Approved { get; set; }
}

public sealed class CompanyMember
{
    public Guid CompanyId { get; set; }
    public Guid CustomerId { get; set; }
}

public sealed class CompanyCharge
{
    public Guid TripId { get; set; }
    public Guid CompanyId { get; set; }
    public Guid RiderId { get; set; }
    public long Amount { get; set; }
    public long Commission { get; set; }
    public DateTime Created { get; set; }
}

public static class CompanyBilling
{
    public static void Configure(ModelBuilder m)
    {
        m.Entity<Company>().ToTable("Company");
        var members = m.Entity<CompanyMember>().ToTable("CompanyMember");
        members.HasKey(x => new { x.CompanyId, x.CustomerId });
        members.HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Restrict);
        members.HasOne<Account>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
        m.Entity<Trip>().HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Restrict);
        var charges = m.Entity<CompanyCharge>().ToTable("CompanyCharge");
        charges.HasKey(x => x.TripId);
        charges.HasOne<Trip>().WithMany().HasForeignKey(x => x.TripId).OnDelete(DeleteBehavior.Restrict);
        charges.HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Restrict);
        charges.HasOne<Account>().WithMany().HasForeignKey(x => x.RiderId).OnDelete(DeleteBehavior.Restrict);
        charges.HasIndex(x => new { x.CompanyId, x.Created });
        charges.HasIndex(x => new { x.RiderId, x.Created });
    }

    public static async Task PrepareSqlite(RideDb db)
    {
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS "Company" ("Id" TEXT NOT NULL PRIMARY KEY, "Name" TEXT NOT NULL, "Approved" INTEGER NOT NULL);
            CREATE TABLE IF NOT EXISTS "CompanyMember" (
                "CompanyId" TEXT NOT NULL REFERENCES "Company"("Id") ON DELETE RESTRICT,
                "CustomerId" TEXT NOT NULL REFERENCES "Account"("Id") ON DELETE RESTRICT,
                PRIMARY KEY ("CompanyId","CustomerId"));
            CREATE INDEX IF NOT EXISTS "IX_CompanyMember_CustomerId" ON "CompanyMember" ("CustomerId");
            CREATE TABLE IF NOT EXISTS "CompanyCharge" (
                "TripId" TEXT NOT NULL PRIMARY KEY REFERENCES "Trip"("Id") ON DELETE RESTRICT,
                "CompanyId" TEXT NOT NULL REFERENCES "Company"("Id") ON DELETE RESTRICT,
                "RiderId" TEXT NOT NULL REFERENCES "Account"("Id") ON DELETE RESTRICT,
                "Amount" INTEGER NOT NULL, "Commission" INTEGER NOT NULL, "Created" TEXT NOT NULL);
            CREATE INDEX IF NOT EXISTS "IX_CompanyCharge_CompanyId_Created" ON "CompanyCharge" ("CompanyId","Created");
            CREATE INDEX IF NOT EXISTS "IX_CompanyCharge_RiderId_Created" ON "CompanyCharge" ("RiderId","Created");
            """);
        if (await db.Database.SqlQueryRaw<int>("SELECT count(*) AS Value FROM pragma_table_info('Trip') WHERE name='CompanyId'").SingleAsync() == 0)
            await db.Database.ExecuteSqlRawAsync("""ALTER TABLE "Trip" ADD COLUMN "CompanyId" TEXT REFERENCES "Company"("Id") ON DELETE RESTRICT""");
        await db.Database.ExecuteSqlRawAsync("""CREATE INDEX IF NOT EXISTS "IX_Trip_CompanyId" ON "Trip" ("CompanyId")""");
    }

    public static IQueryable<Company> Choices(RideDb db, Guid customer) =>
        from member in db.Set<CompanyMember>()
        join company in db.Set<Company>() on member.CompanyId equals company.Id
        where member.CustomerId == customer && company.Approved
        select company;

    public static async Task Charge(RideDb db, Trip trip)
    {
        if (trip.CompanyId is not Guid company) return;
        var quote = await db.Set<Quote>().SingleAsync(q => q.Id == trip.QuoteId);
        db.Add(new CompanyCharge { TripId = trip.Id, CompanyId = company, RiderId = trip.RiderId!.Value,
            Amount = quote.Fare, Commission = quote.Commission, Created = trip.Completed!.Value });
    }

    public static async Task<object> Payment(RideDb db, Trip trip)
    {
        if (trip.CompanyId is not Guid id) return new { method = "Cash" };
        var company = await db.Set<Company>().SingleAsync(x => x.Id == id);
        var charge = await db.Set<CompanyCharge>().FindAsync(trip.Id);
        return new { method = "Company", companyName = company.Name, charged = charge != null,
            amount = charge?.Amount, partnerNet = charge?.Amount - charge?.Commission };
    }
}
