using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;

namespace QuettaRide;
public record RouteEstimate(int Metres,int Seconds,string Provider);
public record EstimateRequest(Place Pickup, Place? Destination, string VehicleType="Bike", string ServiceType="Ride", int RentalHours=0);
public interface IRoutes { Task<RouteEstimate> Estimate(Place pickup,Place destination,string vehicleType); }
public interface IAddresses { Task<List<Place>> Search(string query); }
public sealed class LocalMaps : IRoutes,IAddresses
{
    public static readonly Place[] Landmarks=[new("Quetta Railway Station",30.1943,67.0000),new("Liaquat Bazaar",30.1949,67.0125),new("University of Balochistan",30.1662,66.9901),new("Civil Hospital Quetta",30.1985,67.0098),new("Meezan Chowk",30.1927,67.0135)];
    public Task<List<Place>> Search(string query)=>Task.FromResult(Landmarks.Where(x=>x.Name.Contains(query,StringComparison.OrdinalIgnoreCase)).ToList());
    public Task<RouteEstimate> Estimate(Place pickup,Place destination,string vehicleType)
    {
        var m=(int)Math.Ceiling(Rules.Km(pickup.Lat,pickup.Lng,destination.Lat,destination.Lng)*1300);
        return Task.FromResult(new RouteEstimate(m,(int)Math.Ceiling(m/6.1),"Development simulation"));
    }
}
public sealed class GoogleMaps(IHttpClientFactory http,IConfiguration config): IRoutes,IAddresses
{
    async Task<JsonElement> Query(string url,object payload,string mask)
    {
        var key=config["Maps:ServerKey"];
        if(string.IsNullOrWhiteSpace(key)) throw new RuleError("Maps are unavailable.",503);
        using var req=new HttpRequestMessage(HttpMethod.Post,url){Content=JsonContent.Create(payload)};
        req.Headers.Add("X-Goog-Api-Key",key);req.Headers.Add("X-Goog-FieldMask",mask);
        using var response=await http.CreateClient("providers").SendAsync(req);
        if(!response.IsSuccessStatusCode) throw new RuleError("Maps are unavailable. Please try again.",503);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }
    public async Task<RouteEstimate> Estimate(Place pickup,Place destination,string vehicleType)
    {
        var mode=vehicleType switch{
            "Bike"=>"TWO_WHEELER",
            "Car" or "Rickshaw"=>"DRIVE",
            _=>throw new RuleError("Unsupported routing vehicle.",400)
        };
        object Waypoint(Place p)=>new{location=new{latLng=new{latitude=p.Lat,longitude=p.Lng}}};
        var data=await Query("https://routes.googleapis.com/directions/v2:computeRoutes",new{origin=Waypoint(pickup),destination=Waypoint(destination),travelMode=mode},"routes.distanceMeters,routes.duration");
        if(!data.TryGetProperty("routes",out var routes)||routes.GetArrayLength()==0)
            throw new RuleError(mode=="TWO_WHEELER"?"No motorcycle route found.":"No driving route found.",422);
        var route=routes[0];
        var provider=mode=="TWO_WHEELER"?"Google two-wheeler":"Driving route · Google Maps";
        return new(route.GetProperty("distanceMeters").GetInt32(),(int)Math.Ceiling(double.Parse(route.GetProperty("duration").GetString()!.TrimEnd('s'),CultureInfo.InvariantCulture)),provider);
    }
    public async Task<List<Place>> Search(string query)
    {
        var data=await Query("https://places.googleapis.com/v1/places:searchText",new{textQuery=query+" Quetta, Pakistan",regionCode="PK",maxResultCount=8},"places.displayName,places.location");
        if(!data.TryGetProperty("places",out var places))return [];
        return places.EnumerateArray().Select(x=>new Place(x.GetProperty("displayName").GetProperty("text").GetString()!,x.GetProperty("location").GetProperty("latitude").GetDouble(),x.GetProperty("location").GetProperty("longitude").GetDouble())).ToList();
    }
}
