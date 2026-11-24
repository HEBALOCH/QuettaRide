using System.Security.Claims;
using Microsoft.EntityFrameworkCore;

namespace QuettaRide;

public sealed class WalletEntry : Row
{
    public Guid AccountId { get; set; }
    public Guid? TripId { get; set; }
    public string Kind { get; set; } = "";
    public long Amount { get; set; }
    public string State { get; set; } = "Pending";
    public string Operation { get; set; } = "";
    public string Reference { get; set; } = "";
    public string? BankReference { get; set; }
    public DateTime Created { get; set; } = DateTime.UtcNow;
}

public sealed record WalletRequest(long Amount, string Operation, string? Reference);

public static class Wallet
{
    public static void Configure(ModelBuilder model)
    {
        var e = model.Entity<WalletEntry>().ToTable("WalletEntry");
        e.HasOne<Account>().WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne<Trip>().WithMany().HasForeignKey(x => x.TripId).OnDelete(DeleteBehavior.Restrict);
        e.HasIndex(x => new { x.AccountId, x.Operation }).IsUnique();
        e.HasIndex(x => new { x.TripId, x.Kind }).IsUnique().HasFilter("\"TripId\" IS NOT NULL");
        e.HasIndex(x => x.BankReference).IsUnique().HasFilter("\"BankReference\" IS NOT NULL");
    }

    public static Task UpgradeSqlite(RideDb db) => db.Database.ExecuteSqlRawAsync("""
        CREATE TABLE IF NOT EXISTS "WalletEntry" (
          "Id" TEXT PRIMARY KEY NOT NULL, "AccountId" TEXT NOT NULL REFERENCES "Account"("Id") ON DELETE RESTRICT,
          "TripId" TEXT REFERENCES "Trip"("Id") ON DELETE RESTRICT, "Kind" TEXT NOT NULL, "Amount" INTEGER NOT NULL,
          "State" TEXT NOT NULL, "Operation" TEXT NOT NULL, "Reference" TEXT NOT NULL, "BankReference" TEXT, "Created" TEXT NOT NULL);
        CREATE UNIQUE INDEX IF NOT EXISTS "IX_WalletEntry_AccountId_Operation" ON "WalletEntry" ("AccountId","Operation");
        CREATE UNIQUE INDEX IF NOT EXISTS "IX_WalletEntry_TripId_Kind" ON "WalletEntry" ("TripId","Kind") WHERE "TripId" IS NOT NULL;
        CREATE UNIQUE INDEX IF NOT EXISTS "IX_WalletEntry_BankReference" ON "WalletEntry" ("BankReference") WHERE "BankReference" IS NOT NULL;
        """);

    static string Instructions(IConfiguration config) => config["Wallet:DepositInstructions"]?.Trim() is {Length: > 0} instructions
        ? instructions : config.GetValue<bool>("Development:Simulation") ? "Development test transfers only. Submit a test reference for finance review." : "";
    public static Task<long> Available(RideDb db, Guid account) => db.Set<WalletEntry>().Where(e => e.AccountId == account &&
        (e.State == "Posted" || (e.State == "Pending" && e.Kind == "Withdrawal"))).SumAsync(e => e.Amount);

    public static void Map(RouteGroupBuilder api)
    {
        var w = api.MapGroup("/wallet").RequireAuthorization("mobile");
        w.MapGet("", async (ClaimsPrincipal user, RideDb db, IConfiguration config) => {
            var entries = db.Set<WalletEntry>().Where(x => x.AccountId == user.Id());
            return new { available = await Available(db, user.Id()), balance = await entries.Where(x=>x.State=="Posted").SumAsync(x=>x.Amount),
                depositInstructions = Instructions(config), history = await entries.OrderByDescending(x=>x.Created).Take(50)
                    .Select(x=>new {x.Id,x.Kind,x.Amount,x.State,x.Created,x.TripId,x.Reference}).ToListAsync() };
        });
        w.MapPost("/deposit", async (WalletRequest r, ClaimsPrincipal u, RideDb db, IConfiguration cfg) => {
            if (Instructions(cfg).Length == 0 && !(await db.Set<RideChannels>().AnyAsync(x=>x.JazzCash!="" || x.Easypaisa!="" || x.Bank!=""))) throw new RuleError("Deposit instructions are unavailable.", 409);
            return await Request(db, u.Id(), "Deposit", r);
        });
        w.MapPost("/withdraw", (WalletRequest r, ClaimsPrincipal u, RideDb db) => Request(db, u.Id(), "Withdrawal", r));
        w.MapPost("/trips/{id:guid}/pay", Pay).RequireAuthorization("Customer");
    }

    static async Task<object> Request(RideDb db, Guid account, string kind, WalletRequest request)
    {
        if (request.Amount is <= 0 or > 10_000_000) throw new RuleError("Enter an amount up to PKR 100,000.",400);
        string operation = kind + ":" + Rules.Required(request.Operation, 80);
        var reference = kind == "Deposit" ? Rules.Required(request.Reference, 100).ToUpperInvariant() : "";
        long value = kind == "Deposit" ? request.Amount : -request.Amount;
        var entry = await db.Set<WalletEntry>().SingleOrDefaultAsync(x => x.AccountId == account && x.Operation == operation);
        if (entry != null && (entry.Amount != value || entry.Reference != reference)) throw new RuleError("This request was already used for a different transfer.");
        if (entry == null)
        {
            await ServiceControls.Require(db,kind);
            if (kind == "Withdrawal" && await Available(db, account) < request.Amount) throw new RuleError("Insufficient available balance.");
            if (kind == "Deposit" && await db.Set<WalletEntry>().AnyAsync(x=>x.AccountId==account && x.Kind==kind &&
                x.Reference==reference && x.State!="Rejected")) throw new RuleError("You already submitted this transfer.");
            entry = new() { AccountId=account, Kind=kind, Amount=value, Operation=operation, Reference=reference };
            db.Add(entry);
        }
        return new {entry.Id, entry.State};
    }

    static async Task<object> Pay(Guid id, ClaimsPrincipal u, RideDb db, Rides rides)
    {
        var trip = await db.Set<Trip>().SingleOrDefaultAsync(t=>t.Id==id && t.CustomerId==u.Id()) ?? throw new RuleError("Trip unavailable.",404);
        if (trip.CompanyId.HasValue || trip.State!="Completed" || trip.RiderId==null) throw new RuleError("This fare cannot be paid from your wallet.");
        if (await db.Set<TripPaymentTerms>().FindAsync(id) != null)
            throw new RuleError("The rider collects this fare directly.");
        var existing = await db.Set<WalletEntry>().SingleOrDefaultAsync(x=>x.TripId==id && x.Kind=="Fare");
        if (existing != null) return new { paidPaisa = -existing.Amount };
        await ServiceControls.Require(db,"WalletPay");
        if (await db.Set<Cash>().AnyAsync(x=>x.TripId==id)) throw new RuleError("Cash was already recorded for this fare.");
        var quote = (await db.Set<Quote>().FindAsync(trip.QuoteId))!;
        if (await Available(db, u.Id()) < quote.Fare) throw new RuleError("Insufficient available balance.");
        string operation = "trip:" + id.ToString("N");
        db.Add(new WalletEntry {AccountId=trip.CustomerId, TripId=id, Kind="Fare", State="Posted", Amount=-quote.Fare, Operation=operation});
        db.Add(new WalletEntry {AccountId=trip.RiderId.Value, TripId=id, Kind="Earning", State="Posted", Amount=quote.Fare-quote.Commission, Operation=operation});
        rides.Event(trip,"WalletPayment",Rules.Pkr(quote.Fare),u.Id());
        return new { paidPaisa = quote.Fare };
    }
}
