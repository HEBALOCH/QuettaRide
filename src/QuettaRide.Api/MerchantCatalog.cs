using Microsoft.EntityFrameworkCore;

namespace QuettaRide;

public sealed class ShopMerchant
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Pickup { get; set; } = "";
    public double Lat { get; set; }
    public double Lng { get; set; }
    public bool Listed { get; set; }
}

public sealed class ShopProduct
{
    public string StoreId { get; set; } = "";
    public string Sku { get; set; } = "";
    public string Name { get; set; } = "";
    public long UnitPaisa { get; set; }
    public bool Available { get; set; }
}

internal static class MerchantCatalog
{
    public static void Configure(ModelBuilder model)
    {
        var merchant = model.Entity<ShopMerchant>().ToTable("ShopMerchant");
        merchant.HasKey(s => s.Id);
        var product = model.Entity<ShopProduct>().ToTable("ShopProduct");
        product.HasKey(p => new { p.StoreId, p.Sku });
        product.HasOne<ShopMerchant>().WithMany().HasForeignKey(p => p.StoreId).OnDelete(DeleteBehavior.Restrict);
    }

    public const string SqliteSchema = """
        CREATE TABLE IF NOT EXISTS "ShopMerchant" ("Id" TEXT NOT NULL PRIMARY KEY, "Name" TEXT NOT NULL, "Pickup" TEXT NOT NULL,
            "Lat" REAL NOT NULL, "Lng" REAL NOT NULL, "Listed" INTEGER NOT NULL);
        CREATE TABLE IF NOT EXISTS "ShopProduct" ("StoreId" TEXT NOT NULL REFERENCES "ShopMerchant"("Id") ON DELETE RESTRICT,
            "Sku" TEXT NOT NULL, "Name" TEXT NOT NULL, "UnitPaisa" INTEGER NOT NULL, "Available" INTEGER NOT NULL,
            PRIMARY KEY ("StoreId", "Sku"));
        """;
}
