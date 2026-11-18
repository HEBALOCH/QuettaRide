namespace QuettaRide;

public sealed record ZonePoint(double Lat,double Lng);
public sealed record ClosedZone(Guid Id,string Name,string Kind,int Radius,ZonePoint[] Points);

public static class ZoneGeometry
{
    public static (ClosedZone? Zone,bool Inside) RiderWarning(ClosedZone[] zones,double lat,double lng,Guid? previous)
    {
        var near=zones.Select(z=>(zone:z,metres:Distance(z.Points,z.Kind,z.Radius,lat,lng)))
            .Where(x=>x.metres<=100 || x.zone.Id==previous && x.metres<=125)
            .OrderBy(x=>x.metres).FirstOrDefault();
        return (near.zone,near.zone!=null && near.metres==0);
    }
    // Local tangent-plane distances in metres for the city-scale road and neighbourhood editor.
    public static double Distance(ZonePoint[] pts,string kind,int radius,double lat,double lng)
    {
        double scale=111195*Math.Cos(lat*Math.PI/180), best=double.PositiveInfinity;
        bool inside=false;
        int segments=kind=="Road"?pts.Length-1:pts.Length;
        for(int i=0;i<segments;i++)
        {
            var a=pts[i]; var b=pts[(i+1)%pts.Length];
            double x=(a.Lng-lng)*scale,y=(a.Lat-lat)*111195,dx=(b.Lng-a.Lng)*scale,dy=(b.Lat-a.Lat)*111195;
            double length=dx*dx+dy*dy;
            var t=length==0?0:Math.Clamp(-(x*dx+y*dy)/length,0,1);
            best=Math.Min(best,Math.Sqrt(Math.Pow(x+t*dx,2)+Math.Pow(y+t*dy,2)));
            if((a.Lat>lat)!=(b.Lat>lat) && lng<a.Lng+(lat-a.Lat)*(b.Lng-a.Lng)/(b.Lat-a.Lat)) inside=!inside;
        }
        if(kind=="Road")return Math.Max(0,best-radius);
        return inside || best<0.01 ? 0 : best;
    }

}
