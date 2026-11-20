using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace QuettaRide.Tests;

internal static class VehicleRouting
{
    sealed record Call(string Mode, double FromLat, double FromLng, double ToLat, double ToLng);

    sealed class Vendor : HttpMessageHandler, IHttpClientFactory
    {
        internal List<Call> Calls { get; } = [];
        internal bool Empty { get; set; }
        public HttpClient CreateClient(string name) => new(this,disposeHandler:false);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
        {
            if(request.Method!=HttpMethod.Post||request.RequestUri?.AbsoluteUri!="https://routes.googleapis.com/directions/v2:computeRoutes")
                throw new InvalidOperationException("Unexpected routing endpoint.");
            var data=await request.Content!.ReadFromJsonAsync<JsonElement>(ct);
            var from=data.GetProperty("origin").GetProperty("location").GetProperty("latLng");
            var to=data.GetProperty("destination").GetProperty("location").GetProperty("latLng");
            var mode=data.GetProperty("travelMode").GetString()!;
            Calls.Add(new(mode,from.GetProperty("latitude").GetDouble(),from.GetProperty("longitude").GetDouble(),
                to.GetProperty("latitude").GetDouble(),to.GetProperty("longitude").GetDouble()));
            Check(request.Headers.GetValues("X-Goog-FieldMask").Single().Contains("routes.polyline.encodedPolyline"),"Route shape was not requested.");
            var routes=Empty?Array.Empty<object>():[new{distanceMeters=mode=="DRIVE"?3000:2000,duration=mode=="DRIVE"?"270.2s":"180.1s",polyline=new{encodedPolyline="verified-path"}}];
            return new HttpResponseMessage(HttpStatusCode.OK){Content=JsonContent.Create(new{routes})};
        }
    }

    public static async Task Verify()
    {
        using var vendor=new Vendor();
        using var cache=new MemoryCache(new MemoryCacheOptions());
        using var sqlite=new SqliteConnection("Data Source=:memory:");
        await sqlite.OpenAsync();
        await using var db=new RideDb(new DbContextOptionsBuilder<RideDb>().UseSqlite(sqlite).Options);
        await db.Database.EnsureCreatedAsync();
        var customer=new Account{Phone="03000000001",Role="Customer"};
        db.AddRange(customer,new Area{Enabled=true},new Policy{Created=DateTime.UtcNow});
        await db.SaveChangesAsync();
        var cfg=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{
            ["Maps:ServerKey"]="local-request-capture",["Development:Simulation"]="true"}).Build();
        var maps=new GoogleMaps(vendor,cfg);
        var approach=new PickupRoute(db,maps,cache,cfg);
        var rides=new Rides(db,maps,cfg,new EphemeralDataProtectionProvider(),approach,NullLogger<Rides>.Instance);
        var pickup=new Place("Station",30.194,67.002);
        var drop=new Place("Bazaar",30.198,67.014);
        var position=new Position{RiderId=Guid.NewGuid(),Lat=30.197,Lng=67.004,Observed=DateTime.UtcNow};
        var sameQuoteId=Guid.NewGuid();

        foreach(var (vehicle,mode) in new[]{("Bike","TWO_WHEELER"),("Rickshaw","DRIVE"),("Car","DRIVE")})
        {
            var before=vendor.Calls.Count;
            var quote=await rides.CreateQuote(customer.Id,new(pickup,drop,vehicle));
            var metres=mode=="DRIVE"?3000:2000;
            var seconds=mode=="DRIVE"?271:181;
            var provider=mode=="DRIVE"?"Driving route · Google Maps":"Google two-wheeler";
            Check(quote.Metres==metres&&quote.Seconds==seconds&&quote.Provider==provider,"Quote used the wrong route.");
            Check(approach.Preview(quote.Id)=="verified-path","Route geometry lost between quote and trip preview.");
            // Deliberately reuse the same ID and GPS observation to distinguish the vehicle cache entries.
            var cachedQuote=new Quote{Id=sameQuoteId,VehicleType=vehicle,Pickup=pickup.Name,PickLat=pickup.Lat,PickLng=pickup.Lng};
            var eta=await approach.ForPosition(position,cachedQuote);
            Check(eta?.Metres==metres&&eta.Seconds==seconds&&eta.Provider==provider,"Pickup ETA used the wrong route.");
            Check(eta==await approach.ForPosition(position,cachedQuote),"Matching pickup route was not cached.");
            Check(vendor.Calls.Count==before+2,"Expected one quote call and one pickup call.");
            Check(vendor.Calls[before]==new Call(mode,pickup.Lat,pickup.Lng,drop.Lat,drop.Lng),"Incorrect quote mode or waypoints.");
            Check(vendor.Calls[before+1]==new Call(mode,position.Lat,position.Lng,pickup.Lat,pickup.Lng),"Incorrect pickup mode or waypoints.");
        }
        vendor.Empty=true;
        foreach(var (vehicle,message) in new[]{("Bike","No motorcycle route found."),("Rickshaw","No driving route found."),("Car","No driving route found.")}){
            try{await maps.Estimate(pickup,drop,vehicle);}
            catch(RuleError error) when(error.Status==422&&error.Message==message){continue;}
            throw new InvalidOperationException("Missing-route handling returned the wrong result.");
        }
        Console.WriteLine("PASS vehicle-specific Google requests, quote distance/duration, pickup ETA, cache isolation and unavailable routes");
    }

    static void Check(bool pass,string message)
    {
        if(!pass)throw new InvalidOperationException(message);
    }
}
