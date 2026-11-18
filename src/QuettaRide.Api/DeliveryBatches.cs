using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

namespace QuettaRide;

public sealed class DeliveryBatch : Row
{
    public Guid CustomerId { get; set; }
    public Guid Operation { get; set; }
    public string PayloadHash { get; set; } = "";
    public string Pickup { get; set; } = "";
    public double Lat { get; set; }
    public double Lng { get; set; }
    public DateTime Created { get; set; }
}

public sealed class DeliveryDrop : Row
{
    public Guid BatchId { get; set; }
    public int Ordinal { get; set; }
    public string Destination { get; set; } = "";
    public double Lat { get; set; }
    public double Lng { get; set; }
    public string ParcelCipher { get; set; } = "";
    public Guid? QuoteId { get; set; }
    public Guid? TripId { get; set; }
}

public sealed record BatchDropInput(Place? Destination, ParcelInput? Parcel);
public sealed record BatchInput(Guid Operation, Place? Pickup, List<BatchDropInput?>? Drops);
public sealed record DispatchDrop(Guid QuoteId);

internal static class DeliveryBatches
{
    public static void Map(RouteGroupBuilder customers)
    {
        var routes = customers.MapGroup("/batches");
        routes.MapPost("", Create);
        routes.MapGet("", async (int? page, ClaimsPrincipal user, RideDb db) =>
            await db.Set<DeliveryBatch>().Where(b => b.CustomerId == user.Id())
                .OrderByDescending(b => b.Created).ThenBy(b => b.Id).Skip(Math.Clamp(page ?? 0, 0, 10000) * 20).Take(20)
                .Select(b => new { b.Id, b.Pickup, b.Created, count = db.Set<DeliveryDrop>().Count(d => d.BatchId == b.Id) }).ToListAsync());
        routes.MapGet("/{batchId:guid}", Details);
        routes.MapPost("/{batchId:guid}/drops/{dropId:guid}/quote", QuoteDrop);
        routes.MapPost("/{batchId:guid}/drops/{dropId:guid}/dispatch", BookDrop);
    }

    static Place CheckPlace(Place? place)
    {
        if (place == null) throw new RuleError("Choose a pickup and destination for each parcel.", 400);
        place.Validate();
        return place with { Name = place.Name.Trim() };
    }

    static async Task<IResult> Create(BatchInput input, ClaimsPrincipal user, RideDb db, IDataProtectionProvider keys)
    {
        if (input.Operation == Guid.Empty || input.Drops is not { Count: >= 1 and <= 20 })
            throw new RuleError("Provide a request ID and 1 to 20 recipients.", 400);
        var pickup = CheckPlace(input.Pickup);
        var rows = input.Drops.Select((row, i) => {
            try { return (Destination: CheckPlace(row?.Destination), Parcel: ParcelFlow.Normalize(row?.Parcel)); }
            catch (RuleError error) { throw new RuleError($"Recipient {i + 1}: {error.Message}", error.Status); }
        }).ToList();
        var customer = user.Id();
        var payload = JsonSerializer.SerializeToUtf8Bytes(new { pickup, drops = rows.Select(r => new { r.Destination, r.Parcel }) });
        var hash = Convert.ToHexString(SHA256.HashData(payload));
        var existing = await db.Set<DeliveryBatch>().SingleOrDefaultAsync(b => b.CustomerId == customer && b.Operation == input.Operation);
        if (existing != null) {
            if (existing.PayloadHash != hash) throw new RuleError("This request ID was used for a different batch.");
            return Results.Ok(new { existing.Id });
        }
        await ServiceControls.Require(db,"Batch","Parcel","Bike");
        var zones=await MapZones.Active(db);
        var areas = await db.Set<Area>().Where(a => a.Enabled).ToListAsync();
        var batch = new DeliveryBatch { CustomerId = customer, Operation = input.Operation, PayloadHash = hash,
            Pickup = pickup.Name, Lat = pickup.Lat, Lng = pickup.Lng, Created = DateTime.UtcNow };
        var protector = keys.CreateProtector("bulk-parcel-recipients-v1");
        foreach (var (row, i) in rows.Select((row, i) => (row, i))) {
            var dest = row.Destination;
            MapZones.CheckStops(zones,"Bike",pickup.Lat,pickup.Lng,dest.Lat,dest.Lng);
            if (!areas.Any(a => Rides.Inside(a, pickup.Lat, pickup.Lng) && Rides.Inside(a, dest.Lat, dest.Lng)))
                throw new RuleError($"Recipient {i + 1} and the pickup must be inside the service area.", 422);
            if (dest.Lat == pickup.Lat && dest.Lng == pickup.Lng)
                throw new RuleError($"Choose a different destination for recipient {i + 1}.", 422);
            db.Add(new DeliveryDrop { BatchId = batch.Id, Ordinal = i + 1, Destination = dest.Name, Lat = dest.Lat, Lng = dest.Lng,
                ParcelCipher = protector.Protect(JsonSerializer.Serialize(row.Parcel)) });
        }
        db.Add(batch);
        return Results.Ok(new { batch.Id });
    }

    static async Task<DeliveryBatch> Owned(Guid id, Guid customer, RideDb db) =>
        await db.Set<DeliveryBatch>().SingleOrDefaultAsync(b => b.Id == id && b.CustomerId == customer)
        ?? throw new RuleError("Delivery batch unavailable.", 404);

    static async Task<DeliveryDrop> Drop(Guid id, Guid batch, RideDb db) =>
        await db.Set<DeliveryDrop>().SingleOrDefaultAsync(d => d.Id == id && d.BatchId == batch)
        ?? throw new RuleError("Delivery recipient unavailable.", 404);

    static ParcelInput ReadParcel(DeliveryDrop drop, IDataProtectionProvider keys) =>
        JsonSerializer.Deserialize<ParcelInput>(keys.CreateProtector("bulk-parcel-recipients-v1").Unprotect(drop.ParcelCipher))!;

    static async Task<IResult> Details(Guid batchId, ClaimsPrincipal user, RideDb db, IDataProtectionProvider keys)
    {
        var batch = await Owned(batchId, user.Id(), db);
        var rows = await (from d in db.Set<DeliveryDrop>() where d.BatchId == batch.Id
            join t in db.Set<Trip>() on d.TripId equals (Guid?)t.Id into trips from t in trips.DefaultIfEmpty()
            join q in db.Set<Quote>() on d.QuoteId equals (Guid?)q.Id into quotes from q in quotes.DefaultIfEmpty()
            orderby d.Ordinal select new { Drop = d, State = t == null ? null : t.State,
                Expires = q == null ? null : (DateTime?)q.Expires }).ToListAsync();
        var drops = rows.Select(row => {
            var d = row.Drop;
            return new { d.Id, d.Ordinal, destination = new Place(d.Destination, d.Lat, d.Lng),
                parcel = ReadParcel(d, keys), d.TripId, status = row.State ?? (row.Expires > DateTime.UtcNow ? "Quoted" : "Pending") };
        }).ToList();
        return Results.Ok(new { batch.Id, batch.Created, pickup = new Place(batch.Pickup, batch.Lat, batch.Lng), drops });
    }

    static async Task<IResult> QuoteDrop(Guid batchId, Guid dropId, ClaimsPrincipal user, RideDb db, Rides rides)
    {
        var batch = await Owned(batchId, user.Id(), db);
        var drop = await Drop(dropId, batch.Id, db);
        await ServiceControls.Require(db,"Batch","Parcel","Bike");
        if (drop.TripId.HasValue) throw new RuleError("This recipient already has a booked trip.");
        if (drop.QuoteId.HasValue && await db.Set<Quote>().FindAsync(drop.QuoteId.Value) is Quote prior && prior.Expires > DateTime.UtcNow)
            return Results.Ok(Rides.QuoteView(prior));
        var quote = await rides.CreateQuote(batch.CustomerId, new(new(batch.Pickup, batch.Lat, batch.Lng),
            new(drop.Destination, drop.Lat, drop.Lng), "Bike", "Parcel"));
        drop.QuoteId = quote.Id;
        return Results.Ok(Rides.QuoteView(quote));
    }

    static async Task<IResult> BookDrop(Guid batchId, Guid dropId, DispatchDrop input, ClaimsPrincipal user,
        RideDb db, Rides rides, IDataProtectionProvider keys)
    {
        var batch = await Owned(batchId, user.Id(), db);
        var drop = await Drop(dropId, batch.Id, db);
        if (drop.QuoteId != input.QuoteId) throw new RuleError("Review the current fare for this recipient.");
        if (drop.TripId.HasValue && await db.Set<Trip>().FindAsync(drop.TripId.Value) is Trip prior)
            return Results.Ok(new { prior.Id, prior.State });
        var booking = new Booking(input.QuoteId, "batch-" + drop.Id.ToString("N"), "", ReadParcel(drop, keys));
        var trip = await rides.Book(batch.CustomerId, booking, batchDispatch: true);
        drop.TripId = trip.Id;
        return Results.Ok(new { trip.Id, trip.State });
    }

    public static void Configure(ModelBuilder model)
    {
        var batch = model.Entity<DeliveryBatch>();
        batch.ToTable("DeliveryBatch");
        batch.HasOne<Account>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
        batch.HasIndex(x => new { x.CustomerId, x.Operation }).IsUnique();
        batch.HasIndex(x => new { x.CustomerId, x.Created });
        var drop = model.Entity<DeliveryDrop>();
        drop.ToTable("DeliveryDrop");
        drop.HasOne<DeliveryBatch>().WithMany().HasForeignKey(x => x.BatchId).OnDelete(DeleteBehavior.Cascade);
        drop.HasOne<Quote>().WithMany().HasForeignKey(x => x.QuoteId).OnDelete(DeleteBehavior.Restrict);
        drop.HasOne<Trip>().WithMany().HasForeignKey(x => x.TripId).OnDelete(DeleteBehavior.Restrict);
        drop.HasIndex(x => new { x.BatchId, x.Ordinal }).IsUnique();
        drop.HasIndex(x => x.QuoteId).IsUnique();
        drop.HasIndex(x => x.TripId).IsUnique();
    }

    public const string SqliteSchema = """
        CREATE TABLE IF NOT EXISTS "DeliveryBatch" ("Id" TEXT PRIMARY KEY NOT NULL, "CustomerId" TEXT NOT NULL REFERENCES "Account"("Id") ON DELETE RESTRICT,
            "Operation" TEXT NOT NULL, "PayloadHash" TEXT NOT NULL, "Pickup" TEXT NOT NULL, "Lat" REAL NOT NULL,
            "Lng" REAL NOT NULL, "Created" TEXT NOT NULL);
        CREATE UNIQUE INDEX IF NOT EXISTS "IX_DeliveryBatch_CustomerId_Operation" ON "DeliveryBatch" ("CustomerId","Operation");
        CREATE INDEX IF NOT EXISTS "IX_DeliveryBatch_CustomerId_Created" ON "DeliveryBatch" ("CustomerId","Created");
        CREATE TABLE IF NOT EXISTS "DeliveryDrop" ("Id" TEXT PRIMARY KEY NOT NULL, "BatchId" TEXT NOT NULL REFERENCES "DeliveryBatch"("Id") ON DELETE CASCADE,
            "Ordinal" INTEGER NOT NULL, "Destination" TEXT NOT NULL, "Lat" REAL NOT NULL, "Lng" REAL NOT NULL, "ParcelCipher" TEXT NOT NULL,
            "QuoteId" TEXT REFERENCES "Quote"("Id") ON DELETE RESTRICT, "TripId" TEXT REFERENCES "Trip"("Id") ON DELETE RESTRICT);
        CREATE UNIQUE INDEX IF NOT EXISTS "IX_DeliveryDrop_BatchId_Ordinal" ON "DeliveryDrop" ("BatchId","Ordinal");
        CREATE UNIQUE INDEX IF NOT EXISTS "IX_DeliveryDrop_QuoteId" ON "DeliveryDrop" ("QuoteId");
        CREATE UNIQUE INDEX IF NOT EXISTS "IX_DeliveryDrop_TripId" ON "DeliveryDrop" ("TripId");
        """;
}
