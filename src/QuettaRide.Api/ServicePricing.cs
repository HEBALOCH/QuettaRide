using Microsoft.EntityFrameworkCore;

namespace QuettaRide;

public sealed record VehicleRate(string VehicleType, int FareMultiplierBps, long HourlyRatePaisa, bool ExampleRates);

public sealed class PublishedVehicleRate
{
    public string VehicleType { get; set; } = "";
    public int FareMultiplierBps { get; set; }
    public long HourlyRatePaisa { get; set; }
    public int Version { get; set; }
}

public static class ServicePricing
{
    public static readonly string[] Vehicles = ["Bike", "Rickshaw", "Car", "CarBusiness", "Cargo"];

    public static string Vehicle(string? value) =>
        Vehicles.Contains(value, StringComparer.Ordinal) ? value! : throw new RuleError("Choose Bike, Rickshaw or Car.", 400);

    public static VehicleRate? Effective(IConfiguration config, string vehicle, PublishedVehicleRate? published)
    {
        if (published != null)
            return new(vehicle, published.FareMultiplierBps, published.HourlyRatePaisa, false);
        // Cargo is a normal choice. Until the office publishes its own tariff it uses
        // 2.2× the bike metre and Rs 900 an hour, which they can change under Fares.
        if (vehicle == "Cargo" && !config.GetSection("ServicePricing:Cargo").Exists())
            return new(vehicle, 22_000, 90_000, false);
        if (vehicle == "CarBusiness" && !config.GetSection("ServicePricing:CarBusiness").Exists())
            return null;
        var settings = config.GetSection("ServicePricing:" + Vehicle(vehicle));
        var example = !settings.Exists() && config.GetValue<bool>("Development:Simulation");
        if (example)
        {
            // Local example fares only. Operators supply ServicePricing per vehicle outside simulation.
            return vehicle switch
            {
                "Bike" => new(vehicle, 10_000, 25_000, true),
                "Rickshaw" => new(vehicle, 16_000, 45_000, true),
                _ => new(vehicle, 25_000, 75_000, true)
            };
        }
        var multiplier = settings.GetValue("FareMultiplierBps", vehicle == "Bike" ? 10_000 : 0);
        var hourly = settings.GetValue<long>("HourlyRatePaisa");
        if (multiplier is <= 0 or > 100_000 || hourly is < 0 or > 1_000_000) return null;
        return new(vehicle, multiplier, hourly, false);
    }

    public static async Task<VehicleRate[]> Catalog(IConfiguration cfg, RideDb db)
    {
        var published = await db.Set<PublishedVehicleRate>().AsNoTracking().ToDictionaryAsync(r => r.VehicleType);
        return Vehicles.Select(v => Effective(cfg, v, published.GetValueOrDefault(v))).OfType<VehicleRate>().ToArray();
    }
}
