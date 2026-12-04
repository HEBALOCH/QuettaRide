using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace QuettaRide;

public sealed class MapZone : Row
{
    public string Name { get; set; } = "";
    public string Kind { get; set; } = "Road";
    public string Geometry { get; set; } = "[]";
    public int Radius { get; set; } = 25;
    public bool Enabled { get; set; }
    public int Version { get; set; }
    public string Vehicle { get; set; } = "";
    public Guid? RiderId { get; set; }
    public bool Online { get; set; } = true;
    public bool Pickup { get; set; } = true;
    public bool Dropoff { get; set; } = true;
    ZonePoint[]? points;
    [NotMapped] public ZonePoint[] Points => points ??= JsonSerializer.Deserialize<ZonePoint[]>(Geometry)!;
    public bool Territory => Kind=="Territory";
}

public static class MapZones
{
    public const string Schema = """
        CREATE TABLE IF NOT EXISTS MapZone (Id TEXT NOT NULL PRIMARY KEY, Name TEXT NOT NULL, Kind TEXT NOT NULL,
        Geometry TEXT NOT NULL, Radius INTEGER NOT NULL, Enabled INTEGER NOT NULL, Version INTEGER NOT NULL,
        Vehicle TEXT NOT NULL, RiderId TEXT, Online INTEGER NOT NULL, Pickup INTEGER NOT NULL, Dropoff INTEGER NOT NULL);
        """;
    public static Task<List<MapZone>> Active(RideDb db) =>
        db.Set<MapZone>().AsNoTracking().Where(z=>z.Enabled).OrderBy(z=>z.Name).ThenBy(z=>z.Id).ToListAsync();

    public static double Distance(MapZone z,double lat,double lng) => ZoneGeometry.Distance(z.Points,z.Kind,z.Radius,lat,lng);

    public static string? Blocked(List<MapZone> zones,string action,double lat,double lng,string vehicle,Guid? rider=null)
    {
        var applicable=zones.Where(z=>(z.Vehicle=="" || z.Vehicle==vehicle) && (z.RiderId==null || z.RiderId==rider) &&
            (action=="pickup"?z.Pickup:action=="drop-off"?z.Dropoff:z.Online)).ToList();
        var closed=applicable.FirstOrDefault(z=>!z.Territory && Distance(z,lat,lng)==0);
        if(closed!=null)return $"{closed.Name} is restricted. Choose a different {action} location.";
        if(!SiteDesk.AreasEnforced()) return null;
        foreach(var scope in applicable.Where(z=>z.Territory).GroupBy(z=>(z.RiderId,z.Vehicle)))
            if(!scope.Any(z=>Distance(z,lat,lng)==0))return $"Outside the permitted {action} area.";
        return null;
    }
    public static void CheckStops(List<MapZone> zones,string vehicle,double a,double b,double c,double d)
    {
        var reason=Blocked(zones,"pickup",a,b,vehicle)??Blocked(zones,"drop-off",c,d,vehicle);
        if(reason!=null)throw new RuleError(reason,422);
    }
    public static bool CanOffer(List<MapZone> zones,Quote q,Position p,bool preview=false) =>
        Blocked(zones,"online",p.Lat,p.Lng,q.VehicleType,p.RiderId)==null &&
        Blocked(zones,"pickup",q.PickLat,q.PickLng,q.VehicleType,p.RiderId)==null &&
        (preview || Blocked(zones,"drop-off",q.DropLat,q.DropLng,q.VehicleType,p.RiderId)==null);
    public static ZonePoint[] ReadPoints(string json,string kind)
    {
        if(json.Length>16000)throw new RuleError("The drawing is too large.",400);
        ZonePoint[] points;
        try {
            using var doc=JsonDocument.Parse(json);
            points=doc.RootElement.EnumerateArray().Select(p=>new ZonePoint(p.GetProperty("lat").GetDouble(),p.GetProperty("lng").GetDouble())).ToArray();
        }
        catch(Exception e) when(e is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        { throw new RuleError("Draw the boundary on the map.",400); }
        if(points.Length<(kind=="Road"?2:3) || points.Length>120 || points.Distinct().Count()!=points.Length)
            throw new RuleError("Use distinct points: at least two for a road or three for an area, up to 120.",400);
        foreach(var p in points)new Place("Point",p.Lat,p.Lng).Validate();
        if(kind!="Road")
        {
            double cross(ZonePoint a,ZonePoint b,ZonePoint c)=>(b.Lng-a.Lng)*(c.Lat-a.Lat)-(b.Lat-a.Lat)*(c.Lng-a.Lng);
            bool overlap(double a,double b,double c,double d)=>Math.Max(Math.Min(a,b),Math.Min(c,d))<=Math.Min(Math.Max(a,b),Math.Max(c,d));
            var n=points.Length;
            double area=0;
            for(int i=0;i<n;i++){
                var a=points[i]; var b=points[(i+1)%n]; area+=cross(points[0],a,b);
                for(int j=i+2;j<n;j++){
                    if(i==0 && j==n-1)continue;
                    var c=points[j];var d=points[(j+1)%n];
                    if(overlap(a.Lat,b.Lat,c.Lat,d.Lat)&&overlap(a.Lng,b.Lng,c.Lng,d.Lng)&&
                       cross(a,b,c)*cross(a,b,d)<=0 && cross(c,d,a)*cross(c,d,b)<=0)
                        throw new RuleError("The boundary crosses itself. Move a point to untangle it.",400);
                }
            }
            if(Math.Abs(area)<1e-10)throw new RuleError("Draw an area with a visible interior.",400);
        }
        return points;
    }
}
