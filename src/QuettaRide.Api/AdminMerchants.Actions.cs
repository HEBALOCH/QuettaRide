using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;

namespace QuettaRide;

public static partial class AdminEndpoints
{
    static void MapMerchantActions(RouteGroupBuilder merchants)
    {
        var managers = merchants.MapGroup("").RequireAuthorization(policy => policy.RequireAssertion(c => StaffAccess.Has(c.User,"catalogue")));
        managers.MapPost("", async (HttpContext ctx, RideDb db, IConfiguration config) => {
            var form = await ctx.Request.ReadFormAsync();
            var id = CatalogId(form["id"].ToString());
            if (await db.Set<ShopMerchant>().AnyAsync(s => s.Id == id) || Shops.Configured(config).Any(s => s.Id == id))
                throw new RuleError("This shop ID is already in use.");
            var merchant = new ShopMerchant { Id = id };
            ReadMerchant(merchant, form);
            db.Add(merchant);
            Audit(db,ctx.User,"Created shop",id,merchant.Name);
            return Results.Redirect("/admin/merchants/"+id);
        });
        managers.MapPost("/{id}/import", async (string id, HttpContext ctx, RideDb db, IConfiguration config) => {
            if (await db.Set<ShopMerchant>().FindAsync(id) == null) {
                var store = Shops.Configured(config).SingleOrDefault(s => s.Id == id)
                    ?? throw new RuleError("Configured shop unavailable.",404);
                CatalogId(store.Id);
                store.Pickup.Validate();
                var merchant = new ShopMerchant { Id=id, Name=Rules.Required(store.Name), Pickup=store.Pickup.Name,
                    Lat=store.Pickup.Lat, Lng=store.Pickup.Lng, Listed=true };
                db.Add(merchant);
                foreach (var item in store.Items) {
                    if (item.UnitPaisa is <= 0 or > 10_000_000) throw new RuleError("The configured product price is invalid.",400);
                    db.Add(new ShopProduct { StoreId=id, Sku=CatalogId(item.Sku), Name=Rules.Required(item.Name),
                        UnitPaisa=item.UnitPaisa, Available=true });
                }
                Audit(db,ctx.User,"Imported shop catalogue",id,merchant.Name);
            }
            return Results.Redirect("/admin/merchants/"+id);
        });
        managers.MapPost("/{id}", async (string id, HttpContext ctx, RideDb db) => {
            var merchant = await FindMerchant(db,id);
            ReadMerchant(merchant, await ctx.Request.ReadFormAsync());
            Audit(db,ctx.User,"Edited shop",id,merchant.Name);
            return Results.Redirect("/admin/merchants/"+id);
        });
        managers.MapPost("/{id}/products", async (string id, HttpContext ctx, RideDb db) => {
            await FindMerchant(db,id);
            var form = await ctx.Request.ReadFormAsync();
            var sku = CatalogId(form["sku"].ToString());
            if (await db.Set<ShopProduct>().FindAsync(id,sku) != null) throw new RuleError("This shop already uses that product code.");
            var product = new ShopProduct { StoreId=id, Sku=sku };
            ReadProduct(product,form);
            db.Add(product);
            Audit(db,ctx.User,"Created product",id+"/"+sku,product.Name);
            return Results.Redirect("/admin/merchants/"+id);
        });
        managers.MapPost("/{id}/products/{sku}", async (string id,string sku,HttpContext ctx,RideDb db) => {
            var product = await FindProduct(db,id,sku);
            ReadProduct(product,await ctx.Request.ReadFormAsync());
            Audit(db,ctx.User,"Edited product",id+"/"+sku,product.Name);
            return Results.Redirect("/admin/merchants/"+id);
        });
        merchants.MapPost("/{id}/availability", async (string id,HttpContext ctx,RideDb db) => {
            var shop = await FindMerchant(db,id);
            shop.Listed = await ReadAvailability(ctx);
            Audit(db,ctx.User,"Changed shop availability",id,shop.Listed ? "Listed" : "Hidden");
            return Results.Redirect("/admin/merchants/"+id);
        });
        merchants.MapPost("/{id}/products/{sku}/availability", async (string id,string sku,HttpContext ctx,RideDb db) => {
            var item = await FindProduct(db,id,sku);
            item.Available = await ReadAvailability(ctx);
            Audit(db,ctx.User,"Changed product availability",id+"/"+sku,item.Available ? "Available" : "Unavailable");
            return Results.Redirect("/admin/merchants/"+id);
        });
    }

    static async Task<bool> ReadAvailability(HttpContext ctx)
    {
        var form = await ctx.Request.ReadFormAsync();
        return bool.TryParse(form["enabled"],out var enabled) ? enabled : throw new RuleError("Choose an availability status.",400);
    }

    static string CatalogId(string id) => Regex.IsMatch(id, @"\A[a-z0-9][a-z0-9_-]{0,47}\z")
        ? id : throw new RuleError("Use a shop or product code of 1 to 48 lowercase letters, digits, hyphens or underscores.",400);

    static async Task<ShopMerchant> FindMerchant(RideDb db,string id) =>
        await db.Set<ShopMerchant>().FindAsync(id) ?? throw new RuleError("Shop unavailable.",404);

    static async Task<ShopProduct> FindProduct(RideDb db,string id,string sku) =>
        await db.Set<ShopProduct>().FindAsync(id,sku) ?? throw new RuleError("Product unavailable.",404);

    static void ReadMerchant(ShopMerchant merchant,IFormCollection form)
    {
        if (!double.TryParse(form["lat"],NumberStyles.Float,CultureInfo.InvariantCulture,out var lat)
            || !double.TryParse(form["lng"],NumberStyles.Float,CultureInfo.InvariantCulture,out var lng))
            throw new RuleError("Enter the shop pickup coordinates.",400);
        var point = new Place(Rules.Required(form["pickup"]),lat,lng);
        point.Validate();
        merchant.Name = Rules.Required(form["name"]);
        merchant.Pickup = point.Name;
        merchant.Lat = lat;
        merchant.Lng = lng;
        merchant.Listed = form.ContainsKey("listed");
    }

    static void ReadProduct(ShopProduct item,IFormCollection form)
    {
        if (!decimal.TryParse(form["price"],NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var price)
            || price is <= 0 or > 100000 || decimal.Round(price,2) != price)
            throw new RuleError("Enter a positive price up to PKR 100,000 with at most two decimal places.",400);
        item.Name = Rules.Required(form["name"]);
        item.UnitPaisa = (long)(price*100);
        item.Available = form.ContainsKey("available");
    }
}
