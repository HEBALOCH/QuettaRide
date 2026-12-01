using System.Globalization;
using Microsoft.EntityFrameworkCore;

namespace QuettaRide;

public sealed class BonusProgram : Row
{
    public DateTime WeekStartUtc { get; set; }
    public int RequiredTrips { get; set; }
    public long RewardPaisa { get; set; }
}

public static class PartnerBonuses
{
    public static void Configure(ModelBuilder model) =>
        model.Entity<BonusProgram>().ToTable("BonusProgram").HasIndex(x => x.WeekStartUtc).IsUnique();

    public static Task UpgradeSqlite(RideDb db) => db.Database.ExecuteSqlRawAsync("""
        CREATE TABLE IF NOT EXISTS "BonusProgram" ("Id" TEXT PRIMARY KEY NOT NULL, "WeekStartUtc" TEXT NOT NULL,
            "RequiredTrips" INTEGER NOT NULL, "RewardPaisa" INTEGER NOT NULL);
        CREATE UNIQUE INDEX IF NOT EXISTS "IX_BonusProgram_WeekStartUtc" ON "BonusProgram" ("WeekStartUtc");
        """);

    public static DateTime WeekStart(DateTime utc)
    {
        var local = utc.AddHours(5).Date;
        return DateTime.SpecifyKind(local.AddDays(-(((int)local.DayOfWeek + 6) % 7)).AddHours(-5),DateTimeKind.Utc);
    }

    public static string Monday(BonusProgram program) => program.WeekStartUtc.AddHours(5).ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
    public static string Operation(BonusProgram p, Guid partner) => $"bonus:{p.Id:N}:{partner:N}:{Monday(p)}";

    public static IQueryable<Trip> PaidTrips(RideDb db, BonusProgram program)
    {
        var start = program.WeekStartUtc;
        var end = start.AddDays(7);
        return from trip in db.Set<Trip>()
               join quote in db.Set<Quote>() on trip.QuoteId equals quote.Id
               where trip.State=="Completed" && trip.RiderId.HasValue && trip.Completed>=start && trip.Completed<end
                   && (quote.ServiceType=="Ride" || quote.ServiceType=="Rental") && quote.Fare>0
                   && (db.Set<Cash>().Any(c=>c.TripId==trip.Id && (c.Corrected??c.Collected)>=quote.Fare)
                       || db.Set<WalletEntry>().Any(w=>w.TripId==trip.Id && w.AccountId==trip.CustomerId && w.Kind=="Fare" &&
                           w.State=="Posted" && w.Amount == -quote.Fare))
               select trip;
    }

    public static async Task<object> Progress(RideDb db,Guid partner)
    {
        var start = WeekStart(DateTime.UtcNow);
        var program = await db.Set<BonusProgram>().SingleOrDefaultAsync(x=>x.WeekStartUtc==start);
        var next = await db.Set<BonusProgram>().Where(x=>x.WeekStartUtc>start).OrderBy(x=>x.WeekStartUtc).FirstOrDefaultAsync();
        var upcoming = next==null ? null : new { week=Monday(next),next.RequiredTrips,next.RewardPaisa };
        var receipts = await db.Set<WalletEntry>().Where(x=>x.AccountId==partner && x.Kind=="Bonus" && x.State=="Posted")
            .OrderByDescending(x=>x.Created).Take(12).Select(x=>new{x.Amount,x.Created,x.Reference}).ToListAsync();
        if (program==null) return new { program=(object?)null, upcoming, receipts };
        var operation = Operation(program,partner);
        var posted = await db.Set<WalletEntry>().AnyAsync(x=>x.AccountId==partner && x.Operation==operation && x.State=="Posted");
        var completed = await PaidTrips(db,program).CountAsync(t=>t.RiderId==partner);
        return new { program=new { week=Monday(program),program.RequiredTrips,program.RewardPaisa,completed,posted }, upcoming, receipts };
    }

    public static async Task<bool> Post(RideDb db, BonusProgram program, Guid partner)
    {
        string operation = Operation(program,partner);
        if (await db.Set<WalletEntry>().AnyAsync(x=>x.AccountId==partner && x.Operation==operation)) return false;
        if (await PaidTrips(db,program).CountAsync(t=>t.RiderId==partner) < program.RequiredTrips)
            throw new RuleError("This partner has not reached the paid ride threshold.");
        db.Add(new WalletEntry { AccountId=partner, Kind="Bonus", Amount=program.RewardPaisa, State="Posted", Operation=operation,
            Reference="Weekly ride bonus · " + Monday(program) });
        return true;
    }
}
