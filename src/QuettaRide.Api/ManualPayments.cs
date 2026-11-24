using System.Security.Claims;
using Microsoft.EntityFrameworkCore;

namespace QuettaRide;

public sealed class CommissionSettings
{
    public int Id { get; set; } = 1;
    public string Mode { get; set; } = "Legacy";
    public long Limit { get; set; } = 200_000;
    public string JazzCash { get; set; } = "";
    public string Easypaisa { get; set; } = "";
    public bool RiderJazzCashEnabled { get; set; } = true;
    public bool RiderEasypaisaEnabled { get; set; } = true;
}

public sealed class RiderReceiving
{
    public Guid RiderId { get; set; }
    public string JazzCash { get; set; } = "";
    public string Easypaisa { get; set; } = "";
}

public sealed class CommissionTransfer : Row
{
    public Guid RiderId { get; set; }
    public string Mode { get; set; } = "";
    public string Method { get; set; } = "";
    public string Receiver { get; set; } = "";
    public string Reference { get; set; } = "";
    public long Amount { get; set; }
    public string State { get; set; } = "Pending";
    public string Reason { get; set; } = "";
    public byte[] Slip { get; set; } = [];
    public DateTime Created { get; set; } = DateTime.UtcNow;
}

public sealed class TripPaymentTerms
{
    public Guid TripId { get; set; }
    public string Mode { get; set; } = "";
    public string Method { get; set; } = "";
    public string Receiver { get; set; } = "";
    public bool Ready { get; set; }
}

public static class ManualPayments
{
    public static void Configure(ModelBuilder model)
    {
        model.Entity<CommissionSettings>().ToTable("CommissionSettings").HasKey(x => x.Id);
        model.Entity<CommissionSettings>().Property(x => x.Id).ValueGeneratedNever();
        model.Entity<RiderReceiving>().ToTable("RiderReceiving").HasKey(x => x.RiderId);
        model.Entity<RiderReceiving>().HasOne<Account>().WithOne().HasForeignKey<RiderReceiving>(x=>x.RiderId).OnDelete(DeleteBehavior.NoAction);
        model.Entity<TripPaymentTerms>().ToTable("TripPaymentTerms").HasKey(x => x.TripId);
        model.Entity<TripPaymentTerms>().HasOne<Trip>().WithOne().HasForeignKey<TripPaymentTerms>(x=>x.TripId).OnDelete(DeleteBehavior.NoAction);
        model.Entity<CommissionTransfer>().ToTable("CommissionTransfer")
            .HasIndex(x => new { x.Method, x.Reference }).IsUnique().HasFilter("\"State\" <> 'Rejected'");
        model.Entity<CommissionTransfer>().HasIndex(x => new { x.RiderId, x.Created });
        model.Entity<CommissionTransfer>().HasOne<Account>().WithMany().HasForeignKey(x=>x.RiderId).OnDelete(DeleteBehavior.NoAction);
    }

    public const string Schema = """
        CREATE TABLE IF NOT EXISTS "CommissionSettings" (
            "Id" integer CONSTRAINT "PK_CommissionSettings" PRIMARY KEY, "Mode" text NOT NULL,
            "Limit" bigint NOT NULL, "JazzCash" text NOT NULL, "Easypaisa" text NOT NULL,
            "RiderJazzCashEnabled" boolean NOT NULL, "RiderEasypaisaEnabled" boolean NOT NULL);
        CREATE TABLE IF NOT EXISTS "RiderReceiving" (
            "RiderId" uuid NOT NULL CONSTRAINT "PK_RiderReceiving" PRIMARY KEY, "JazzCash" text NOT NULL, "Easypaisa" text NOT NULL,
            CONSTRAINT "FK_RiderReceiving_Account_RiderId" FOREIGN KEY ("RiderId") REFERENCES "Account"("Id"));
        CREATE TABLE IF NOT EXISTS "TripPaymentTerms" (
            "TripId" uuid NOT NULL CONSTRAINT "PK_TripPaymentTerms" PRIMARY KEY, "Mode" text NOT NULL,
            "Method" text NOT NULL, "Receiver" text NOT NULL, "Ready" boolean NOT NULL,
            CONSTRAINT "FK_TripPaymentTerms_Trip_TripId" FOREIGN KEY ("TripId") REFERENCES "Trip"("Id"));
        CREATE TABLE IF NOT EXISTS "CommissionTransfer" (
            "Id" uuid NOT NULL CONSTRAINT "PK_CommissionTransfer" PRIMARY KEY, "RiderId" uuid NOT NULL,
            "Mode" text NOT NULL, "Method" text NOT NULL, "Receiver" text NOT NULL, "Reference" text NOT NULL,
            "Amount" bigint NOT NULL, "State" text NOT NULL, "Reason" text NOT NULL, "Slip" bytea NOT NULL,
            "Created" timestamp with time zone NOT NULL,
            CONSTRAINT "FK_CommissionTransfer_Account_RiderId" FOREIGN KEY ("RiderId") REFERENCES "Account"("Id"));
        CREATE UNIQUE INDEX IF NOT EXISTS "IX_CommissionTransfer_Method_Reference" ON "CommissionTransfer" ("Method", "Reference") WHERE "State" <> 'Rejected';
        CREATE INDEX IF NOT EXISTS "IX_CommissionTransfer_RiderId_Created" ON "CommissionTransfer" ("RiderId", "Created");
        """;

    public static async Task<CommissionSettings> Settings(RideDb db) =>
        await db.Set<CommissionSettings>().FindAsync(1) ?? new();

    public static string Number(string? value) =>
        string.IsNullOrWhiteSpace(value) ? "" : Rules.Phone(value);

    public static string Receiver(string method, string jazzCash, string easypaisa) =>
        method switch { "JazzCash" => jazzCash, "Easypaisa" => easypaisa, _ => "" };

    public static string[] RideMethods(CommissionSettings settings) =>
        new[] { "Cash", settings.RiderJazzCashEnabled ? "JazzCash" : "", settings.RiderEasypaisaEnabled ? "Easypaisa" : "" }
            .Where(m => m.Length > 0).ToArray();

    public static IQueryable<Cash> CommissionCash(RideDb db, Guid rider) =>
        db.Set<Cash>().Where(x => x.RiderId == rider &&
            !db.Set<TripPaymentTerms>().Any(t => t.TripId == x.TripId && t.Mode == "Before"));

    public static async Task<long> Due(RideDb db, Guid rider) =>
        await CommissionCash(db, rider).SumAsync(x => x.Commission) -
        await db.Set<Settlement>().Where(x => x.RiderId == rider).SumAsync(x => x.Amount);

    static async Task<long> Credit(RideDb db, Guid rider) =>
        await db.Set<CommissionTransfer>().Where(x => x.RiderId == rider && x.State == "Approved" && x.Mode == "Before").SumAsync(x => x.Amount) -
        await db.Set<Cash>().Where(x => x.RiderId == rider && db.Set<TripPaymentTerms>()
            .Any(t => t.TripId == x.TripId && t.Mode == "Before")).SumAsync(x => x.Commission);

    public static async Task<string?> Ineligible(RideDb db, Guid rider, long commission,
        string mode, string method, long limit)
    {
        if (await Due(db, rider) >= limit) return "Clear your commission dues to take new rides.";
        if (mode == "Before" && await Credit(db, rider) < commission)
            return "Top up your commission credit to take this ride.";
        if (method != "Cash" && (await RiderNumber(db, rider, method)).Length == 0)
            return "This rider has no receiving number for the selected payment method.";
        return null;
    }

    public static async Task<string> RiderNumber(RideDb db, Guid rider, string method)
    {
        if (method == "Cash") return "";
        var receiving = await db.Set<RiderReceiving>().FindAsync(rider);
        return Receiver(method, receiving?.JazzCash ?? "", receiving?.Easypaisa ?? "");
    }

    public static void Map(RouteGroupBuilder partners)
    {
        partners.MapGet("/commission", async (ClaimsPrincipal user, RideDb db) =>
        {
            var settings = await Settings(db);
            var rider = user.Id();
            var receiving = await db.Set<RiderReceiving>().FindAsync(rider);
            var transfers = await db.Set<CommissionTransfer>().Where(t => t.RiderId == rider)
                .OrderByDescending(t => t.Created).Take(30)
                .Select(t => new { t.Method, t.Reference, t.Amount, t.Mode, t.State, t.Reason }).ToListAsync();
            return new { settings.Mode, settings.Limit, settings.JazzCash, settings.Easypaisa,
                credit = await Credit(db, rider), due = await Due(db, rider),
                riderJazzCash = receiving?.JazzCash, riderEasypaisa = receiving?.Easypaisa, transfers };
        });
        partners.MapPost("/receiving", async (RiderReceiving input, ClaimsPrincipal user, RideDb db) =>
        {
            var row = await db.Set<RiderReceiving>().FindAsync(user.Id());
            if (row == null) db.Add(row = new() { RiderId = user.Id() });
            row.JazzCash = Number(input.JazzCash);
            row.Easypaisa = Number(input.Easypaisa);
            return Results.NoContent();
        });
        partners.MapPost("/commission/slip", Submit);
    }

    static async Task<IResult> Submit(string method, string reference, long amount, string receiver, string mode,
        ClaimsPrincipal user, HttpRequest request, RideDb db, CancellationToken ct)
    {
        reference = Rules.Required(reference, 100).ToUpperInvariant();
        receiver = Number(receiver);
        var existing = await db.Set<CommissionTransfer>().SingleOrDefaultAsync(x => x.Method == method &&
            x.Reference == reference && x.State != "Rejected", ct);
        if (existing != null)
        {
            if (existing.RiderId != user.Id() || existing.Amount != amount || existing.Mode != mode || existing.Receiver != receiver)
                throw new RuleError("That transfer reference is already in use.");
            return Results.Ok(new { existing.Id, existing.State });
        }
        var settings = await Settings(db);
        if (settings.Mode == "Legacy" || (mode != settings.Mode && mode != "After") ||
            receiver.Length == 0 || Receiver(method, settings.JazzCash, settings.Easypaisa) != receiver)
            throw new RuleError("Payment settings changed. Refresh your commission screen.");
        if (amount <= 0 || (mode == "Before" && amount > FareBasis.MaximumCash))
            throw new RuleError("Enter a valid payment amount.", 400);
        if (mode == "After" && amount != await Due(db, user.Id()))
            throw new RuleError("Submit the full outstanding dues shown in the app.");
        if (request.ContentLength is not (> 0 and <= 5_000_000))
            throw new RuleError("Upload a JPEG or PNG under 5 MB.", 400);
        using var image = new MemoryStream();
        await PrivateImages.Store(request.Body, image, false, ct);
        var transfer = new CommissionTransfer { RiderId = user.Id(), Mode = mode, Method = method,
            Receiver = receiver, Reference = reference, Amount = amount, Slip = image.ToArray() };
        db.Add(transfer);
        return Results.Ok(new { transfer.Id, transfer.State });
    }
}
