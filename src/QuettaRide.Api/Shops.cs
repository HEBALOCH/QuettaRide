using System.Security.Claims;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace QuettaRide;

public sealed class ShopBasket
{
    public Guid QuoteId { get; set; }
    public string StoreId { get; set; } = "";
    public string Store { get; set; } = "";
    public string ItemsJson { get; set; } = "";
    public long GoodsPaisa { get; set; }
}

public sealed record ShopItem(string Sku, string Name, long UnitPaisa);
public sealed record ShopStore(string Id, string Name, Place Pickup, ShopItem[] Items);
public sealed record CartItem(string Sku, int Quantity);
public sealed record BasketLine(string Sku, string Name, int Quantity, long UnitPaisa);
public sealed record ShopEstimate(string StoreId, CartItem[] Items, Place Destination);
public sealed record ShopCheckout(Guid QuoteId, string Operation, string RecipientName, string RecipientPhone, string? Note);

public static class Shops
{
    public static void Configure(ModelBuilder model)
    {
        MerchantCatalog.Configure(model);
        var basket = model.Entity<ShopBasket>().ToTable("ShopBasket");
        basket.HasKey(x => x.QuoteId);
        basket.HasOne<Quote>().WithOne().HasForeignKey<ShopBasket>(x => x.QuoteId);
    }

    public static Task UpgradeSqlite(RideDb db) => db.Database.ExecuteSqlRawAsync("""
        CREATE TABLE IF NOT EXISTS "ShopBasket" (
            "QuoteId" TEXT NOT NULL PRIMARY KEY REFERENCES "Quote"("Id") ON DELETE CASCADE,
            "Store" TEXT NOT NULL, "ItemsJson" TEXT NOT NULL, "GoodsPaisa" INTEGER NOT NULL);
        """);

    internal static ShopStore[] Configured(IConfiguration config)
    {
        var section = config.GetSection("Shopping:Stores");
        if (section.Exists()) return section.Get<ShopStore[]>() ?? [];
        if (!config.GetValue<bool>("Development:Simulation")) return [];
        return [new("station-demo", "Station Market (demo)", new("Station Market, Quetta", 30.1943, 67.0000),
            [new("milk", "Milk · 1 litre", 23000), new("rice", "Rice · 1 kg", 31000), new("tea", "Tea · 95 g", 26000)])];
    }

    static async Task<ShopStore[]> Catalog(RideDb db, IConfiguration config, string? storeId = null)
    {
        var managed = await db.Set<ShopMerchant>().AsNoTracking().Where(s => storeId == null || s.Id == storeId)
            .OrderBy(s => s.Name).ThenBy(s => s.Id).ToListAsync();
        var products = await (from p in db.Set<ShopProduct>().AsNoTracking() join s in db.Set<ShopMerchant>() on p.StoreId equals s.Id
            where s.Listed && p.Available && (storeId == null || s.Id == storeId)
            orderby p.Name, p.Sku select p).ToListAsync();
        var managedIds = managed.Select(s => s.Id).ToHashSet(StringComparer.Ordinal);
        var byShop = products.ToLookup(p => p.StoreId);
        var fallback = Configured(config).Where(s => (storeId == null || s.Id == storeId) && !managedIds.Contains(s.Id));
        return fallback.Concat(managed.Where(s => s.Listed).Select(s => new ShopStore(s.Id, s.Name, new(s.Pickup, s.Lat, s.Lng),
            byShop[s.Id].Select(p => new ShopItem(p.Sku, p.Name, p.UnitPaisa)).ToArray()))).OrderBy(s => s.Name).ThenBy(s => s.Id).ToArray();
    }

    public static void Map(RouteGroupBuilder api)
    {
        var customer = api.MapGroup("/customer/shops").RequireAuthorization("Customer");
        customer.MapGet("", (IConfiguration config, RideDb db) => Catalog(db,config));
        customer.MapPost("/estimate", Estimate);
        customer.MapPost("/checkout", Checkout);

        api.MapGet("/trips/{tripId:guid}/basket", async (Guid tripId, ClaimsPrincipal user, RideDb db) =>
        {
            var id = user.Id();
            var basket = await (from trip in db.Set<Trip>()
                join order in db.Set<ShopBasket>() on trip.QuoteId equals order.QuoteId
                where trip.Id == tripId && (trip.CustomerId == id || trip.RiderId == id)
                select order).SingleOrDefaultAsync() ?? throw new RuleError("Order unavailable.", 404);
            return new { basket.Store, items = JsonSerializer.Deserialize<BasketLine[]>(basket.ItemsJson), basket.GoodsPaisa };
        }).RequireAuthorization("mobile");
    }

    static async Task<object> Estimate(ShopEstimate input, ClaimsPrincipal user, RideDb db, Rides rides, IConfiguration config)
    {
        var store = (await Catalog(db,config,input.StoreId)).FirstOrDefault(x => x.Id == input.StoreId)
            ?? throw new RuleError("This shop is unavailable.", 404);
        if (input.Destination == null || input.Items is not { Length: >= 1 and <= 30 })
            throw new RuleError("Choose a delivery address and between 1 and 30 products.", 400);
        var lines = new List<BasketLine>();
        var seen = new HashSet<string>();
        foreach (var item in input.Items)
        {
            if (item == null || item.Quantity is < 1 or > 20 || !seen.Add(item.Sku))
                throw new RuleError("Choose each product once, with a quantity of 1 to 20.", 400);
            var product = store.Items.FirstOrDefault(x => x.Sku == item.Sku);
            if (product == null || product.UnitPaisa is <= 0 or > 10_000_000)
                throw new RuleError("A selected product is unavailable.", 422);
            lines.Add(new(product.Sku, product.Name, item.Quantity, product.UnitPaisa));
        }
        long goods = lines.Sum(x => x.UnitPaisa * x.Quantity);
        if (goods > 5_000_000) throw new RuleError("The shopping limit is PKR 50,000 per order.", 422);
        var quote = await rides.CreateQuote(user.Id(), new EstimateRequest(store.Pickup, input.Destination, VehicleType: "Bike", ServiceType: "Shop"));
        db.Add(new ShopBasket { QuoteId = quote.Id, StoreId = store.Id, Store = store.Name, GoodsPaisa = goods, ItemsJson = JsonSerializer.Serialize(lines) });
        return new { quote = Rides.QuoteView(quote), store = store.Name, items = lines, goodsPaisa = goods, totalPaisa = goods + quote.Fare,
            instalments = Instalments.ForStore(config, store.Id) };
    }

    static async Task<object> Checkout(ShopCheckout input, ClaimsPrincipal user, RideDb db, Rides rides, IConfiguration config)
    {
        var customer = user.Id();
        var basket = await (from saved in db.Set<ShopBasket>() join q in db.Set<Quote>() on saved.QuoteId equals q.Id
            where saved.QuoteId == input.QuoteId && q.CustomerId == customer select new { Basket = saved, q.PickLat, q.PickLng }).SingleOrDefaultAsync()
            ?? throw new RuleError("Shopping estimate unavailable.", 404);
        var order = basket.Basket;
        if (!await db.Set<Trip>().AnyAsync(t => t.CustomerId == customer && t.BookingKey == input.Operation)) {
            var stores = await Catalog(db, config, order.StoreId.Length == 0 ? null : order.StoreId);
            var store = stores.FirstOrDefault(s => (order.StoreId.Length == 0 ? s.Name == order.Store : s.Id == order.StoreId)
                && s.Pickup.Lat == basket.PickLat && s.Pickup.Lng == basket.PickLng)
                ?? throw new RuleError("This shop or pickup point has changed. Refresh the shop and request a new estimate.");
            var available = store.Items.Select(p => p.Sku).ToHashSet(StringComparer.Ordinal);
            if (JsonSerializer.Deserialize<BasketLine[]>(order.ItemsJson)!.Any(line => !available.Contains(line.Sku)))
                throw new RuleError("A product in your basket is unavailable. Update the basket and request a new estimate.");
        }
        var parcel = new ParcelInput(input.RecipientName, input.RecipientPhone, order.Store, order.GoodsPaisa);
        var trip = await rides.Book(customer, new Booking(order.QuoteId, input.Operation, input.Note ?? "", parcel), shopCheckout: true);
        return new { trip.Id, trip.State, order.GoodsPaisa };
    }
}
