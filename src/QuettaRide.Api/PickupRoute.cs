using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace QuettaRide;
public sealed record PickupEstimate(int Metres,int Seconds,string Provider,DateTime Observed);

public sealed class PickupRoute(RideDb db,IRoutes routes,IMemoryCache cache,IConfiguration config)
{
    public void RememberPreview(Guid quoteId,string? path)
    {
        if(path is {Length: >0 and <=16000}) cache.Set(("quote-road",quoteId),path,TimeSpan.FromHours(2));
    }
    public string? Preview(Guid quoteId)=>cache.Get<string>(("quote-road",quoteId));
    public async Task<PickupEstimate?> For(Guid rider,Quote quote)
    {
        var position=await db.Set<Position>().AsNoTracking().SingleOrDefaultAsync(p=>p.RiderId==rider);
        return await ForPosition(position,quote);
    }
    public async Task<PickupEstimate?> ForPosition(Position? position,Quote quote)
    {
        var fresh=DateTime.UtcNow.AddSeconds(-config.GetValue("Dispatch:FreshSeconds",90));
        if(position==null||position.Suspect||position.Observed<fresh)return null;
        return await cache.GetOrCreateAsync<PickupEstimate?>((position.RiderId,quote.Id,quote.VehicleType,position.Observed),async entry=>{
            entry.AbsoluteExpirationRelativeToNow=TimeSpan.FromSeconds(45);
            try{
                var start=new Place("Rider",position.Lat,position.Lng);
                var end=new Place(quote.Pickup,quote.PickLat,quote.PickLng);
                var route=await routes.Estimate(start,end,quote.VehicleType);
                return new PickupEstimate(route.Metres,route.Seconds,route.Provider,position.Observed);
            }catch(Exception e) when(e is RuleError or HttpRequestException or TaskCanceledException){
                return null;
            }
        });
    }
}
