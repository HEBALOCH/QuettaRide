using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace QuettaRide;

public sealed class InstalmentApplication : Row
{
    public Guid CustomerId { get; set; }
    public Guid QuoteId { get; set; }
    public string Store { get; set; } = "";
    public long GoodsPaisa { get; set; }
    public string Provider { get; set; } = "";
    public string ApplicationUrl { get; set; } = "";
    public string AcceptedTerms { get; set; } = "";
    public DateTime ConsentedAt { get; set; }
    public string Status { get; set; } = "Awaiting provider";
    public string DecisionReference { get; set; } = "";
    public DateTime? ReviewedAt { get; set; }
}

public static class Instalments
{
    public sealed record Offer(string Provider, string ApplicationUrl, string Terms, string Revision);
    public sealed record Request(Guid QuoteId, string Revision, bool Consent);

    public static void Configure(ModelBuilder model)
    {
        var row = model.Entity<InstalmentApplication>().ToTable("InstalmentApplication");
        row.HasKey(x => x.Id);
        row.HasIndex(x => x.QuoteId).IsUnique();
        row.HasIndex(x => new { x.CustomerId, x.ConsentedAt });
        row.HasOne<Quote>().WithMany().HasForeignKey(x => x.QuoteId).OnDelete(DeleteBehavior.Restrict);
        row.HasOne<Account>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<ShopBasket>().Property(x => x.StoreId).HasDefaultValue("");
    }

    public static async Task UpgradeSqlite(RideDb db)
    {
        if (await db.Database.SqlQueryRaw<int>("SELECT count(*) AS Value FROM pragma_table_info('ShopBasket') WHERE name='StoreId'").SingleAsync() == 0)
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE ShopBasket ADD COLUMN StoreId TEXT NOT NULL DEFAULT ''");
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS "InstalmentApplication" (
                "Id" TEXT PRIMARY KEY NOT NULL, "CustomerId" TEXT NOT NULL REFERENCES "Account" ("Id") ON DELETE RESTRICT,
                "QuoteId" TEXT NOT NULL REFERENCES "Quote" ("Id") ON DELETE RESTRICT, "Store" TEXT NOT NULL,
                "GoodsPaisa" INTEGER NOT NULL, "Provider" TEXT NOT NULL, "ApplicationUrl" TEXT NOT NULL,
                "AcceptedTerms" TEXT NOT NULL, "ConsentedAt" TEXT NOT NULL, "Status" TEXT NOT NULL,
                "DecisionReference" TEXT NOT NULL, "ReviewedAt" TEXT);
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_InstalmentApplication_QuoteId" ON "InstalmentApplication" ("QuoteId");
            CREATE INDEX IF NOT EXISTS "IX_InstalmentApplication_CustomerId_ConsentedAt" ON "InstalmentApplication" ("CustomerId", "ConsentedAt");
            """);
    }

    public static Offer? ForStore(IConfiguration config, string storeId)
    {
        var section = config.GetSection("Shopping:Instalments");
        if (!(section.GetSection("StoreIds").Get<string[]>() ?? []).Contains(storeId, StringComparer.Ordinal)) return null;
        var name = section["ProviderName"]?.Trim();
        var terms = section["Terms"]?.Trim();
        if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(terms) ||
            !Uri.TryCreate(section["ApplicationUrl"]?.Trim(), UriKind.Absolute, out var url) ||
            url.Scheme != Uri.UriSchemeHttps || url.IsLoopback || url.HostNameType != UriHostNameType.Dns ||
            !url.Host.Contains('.') || url.UserInfo.Length != 0) return null;
        var revision = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new[] { storeId, name, url.AbsoluteUri, terms }))));
        return new(name, url.AbsoluteUri, terms, revision);
    }

    public static void Map(RouteGroupBuilder customer)
    {
        var applications = customer.MapGroup("/instalments");
        applications.MapGet("", (ClaimsPrincipal user, RideDb db) => db.Set<InstalmentApplication>()
            .Where(x => x.CustomerId == user.Id()).OrderByDescending(x => x.ConsentedAt).Take(80)
            .Select(x => new { x.Id, x.Store, x.Provider, x.GoodsPaisa, x.Status, x.ConsentedAt }).ToListAsync());
        applications.MapGet("/{id:guid}", async (Guid id, ClaimsPrincipal user, RideDb db, IConfiguration config) =>
        {
            var row = await db.Set<InstalmentApplication>().SingleOrDefaultAsync(x => x.Id == id && x.CustomerId == user.Id())
                ?? throw new RuleError("Application unavailable.", 404);
            var basket = await db.Set<ShopBasket>().FindAsync(row.QuoteId);
            return View(row, ForStore(config, basket?.StoreId ?? ""));
        });
        applications.MapPost("", async (Request input, ClaimsPrincipal user, RideDb db, IConfiguration config) =>
        {
            var customerId = user.Id();
            var match = await (from basket in db.Set<ShopBasket>() join quote in db.Set<Quote>() on basket.QuoteId equals quote.Id
                where quote.Id == input.QuoteId && quote.CustomerId == customerId select new { basket, quote }).SingleOrDefaultAsync()
                ?? throw new RuleError("Shopping estimate unavailable.", 404);
            if (!input.Consent) throw new RuleError("Consent is required to request a provider referral.", 400);
            var offer = ForStore(config, match.basket.StoreId) ?? throw new RuleError("This merchant is not accepting instalment referrals.", 409);
            if (offer.Revision != input.Revision) throw new RuleError("The provider terms changed. Review a new shopping estimate.", 409);
            var existing = await db.Set<InstalmentApplication>().SingleOrDefaultAsync(x => x.QuoteId == input.QuoteId);
            if (existing != null) return View(existing, offer);
            await ServiceControls.Require(db,"Instalment","Shop");
            if (match.quote.Expires <= DateTime.UtcNow || await db.Set<Trip>().AnyAsync(x => x.QuoteId == input.QuoteId))
                throw new RuleError("Review a new shopping estimate first.", 409);
            var row = new InstalmentApplication { CustomerId = customerId, QuoteId = input.QuoteId, Store = match.basket.Store,
                GoodsPaisa = match.basket.GoodsPaisa, Provider = offer.Provider, ApplicationUrl = offer.ApplicationUrl,
                AcceptedTerms = offer.Terms, ConsentedAt = DateTime.UtcNow };
            db.Add(row);
            return View(row, offer);
        });
    }

    static object View(InstalmentApplication row, Offer? current) => new
    {
        row.Id, row.Status, row.Store, row.Provider, row.GoodsPaisa, row.AcceptedTerms, row.ConsentedAt, row.ReviewedAt,
        applicationUrl = row.Status == "Awaiting provider" && current != null && current.Provider == row.Provider &&
            current.ApplicationUrl == row.ApplicationUrl && current.Terms == row.AcceptedTerms ? row.ApplicationUrl : null
    };
}
