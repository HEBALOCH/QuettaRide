using System.Text.Json;

namespace QuettaRide;

public sealed record FareBasis(long BasePaisa, long PerKmPaisa, long PerMinutePaisa, long MinimumPaisa,
    long RoundingPaisa, int VehicleMultiplierBps, long MeteredFarePaisa, long BeforeDiscountPaisa)
{
    public static string Capture(Policy policy, VehicleRate vehicle, long metered, long beforeDiscount) =>
        JsonSerializer.Serialize(new FareBasis(policy.Base, policy.PerKm, policy.PerMinute, policy.Minimum,
            policy.RoundTo, vehicle.FareMultiplierBps, metered, beforeDiscount));

    public static FareBasis? Read(Quote quote) => quote.FareBasisJson is { Length: > 0 } snapshot
        ? JsonSerializer.Deserialize<FareBasis>(snapshot) : null;
}
