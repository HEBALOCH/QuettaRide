using System.Text.Json;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;

namespace QuettaRide;

public static partial class AdminEndpoints
{
    static void MapZoneEditor(RouteGroupBuilder admin)
    {
        var zones=admin.MapGroup("/zones").RequireAuthorization(p=>p.RequireAssertion(c=>StaffAccess.Has(c.User,"zones")));
        zones.MapGet("",ZonePage);
        zones.MapGet("/places",(string q,IAddresses places)=>places.Search(Rules.Required(q,100)));
        zones.MapPost("/save",SaveZone);
    }

    static async Task<IResult> ZonePage(HttpContext ctx,RideDb db,IAntiforgery af,Guid? edit,bool? saved)
    {
        var all=await db.Set<MapZone>().AsNoTracking().OrderBy(z=>z.Name).ToListAsync();
        var row=edit==null?new MapZone{Enabled=true}:all.Find(z=>z.Id==edit)??throw new RuleError("Zone unavailable.",404);
        var area=await db.Set<Area>().FirstAsync();
        var riders=await (from r in db.Set<Rider>() join a in db.Set<Account>() on r.AccountId equals a.Id
                          orderby a.Name select new {a.Id,a.Name,r.Plate}).ToListAsync();
        string Option(string value,string caption,string current) =>
            $"<option value='{E(value)}' {(value==current?"selected":"")}>{E(caption)}</option>";
        var index=all.Count==0?Empty("No map zones yet","Draw a road or neighbourhood below to get started."):
            "<div class=table-scroll><table><thead><tr><th>Zone</th><th>Type</th><th>Status</th></tr></thead><tbody>"+
            string.Concat(all.Select(z=>$"<tr><td><a href='/admin/zones?edit={z.Id}#editor'>{E(z.Name)}</a></td><td>{E(z.Kind)}</td><td>{(z.Enabled?"Active":"Paused")}</td></tr>"))+"</tbody></table></div>";
        var fields=Hidden("id",row.Id)+Hidden("version",row.Version)+Hidden("geometry","")+
            Input("name","Zone name",value:row.Name,attributes:"maxlength=80 placeholder='e.g. Market Road closure'")+
            "<label>Map rule<select name=kind>"+Option("Road","Restricted road",row.Kind)+Option("Area","Restricted area",row.Kind)+
            Option("Territory","Rider service territory",row.Kind)+"</select></label>"+
            Input("radius","Road buffer on each side (metres)","number",row.Radius.ToString(),"min=5 max=250")+
            "<fieldset id=territory-options class=grant-box><legend>Territory rules</legend><div class=grant-grid>"+
            "<label>Vehicle<select name=vehicle>"+Option("","All vehicles",row.Vehicle)+string.Concat(ServicePricing.Vehicles.Select(v=>Option(v,v,row.Vehicle)))+"</select></label>"+
            "<label>Rider<select name=rider>"+Option("","All riders",row.RiderId?.ToString()??"")+string.Concat(riders.Select(r=>Option(r.Id.ToString(),r.Name+" · "+r.Plate,row.RiderId?.ToString()??"")))+"</select></label>"+
            Check("online","Must be inside to receive work",row.Online)+Check("pickup","Pickup must be inside",row.Pickup)+Check("dropoff","Drop-off must be inside",row.Dropoff)+"</div></fieldset>"+
            "<div class=map-workbench><div class=map-tools><label>Find a road or landmark<input type=search id=zone-search maxlength=100 placeholder='Search Quetta'></label><button type=button id=find-place>Find on map</button><span id=place-results role=status></span></div><p id=drawing-hint>Tap along the road or around the area. Drag to pan and use + to zoom in.</p>"+
            "<iframe title='Zone drawing map' id=zone-map src='/street-map.html#editor=1'></iframe>"+
            "<div class=map-tools><button type=button id=undo-point>Undo</button><label>Point to move<select id=move-point><option value=''>Add next point</option></select></label>"+
            "<button type=button id=remove-point>Remove selected point</button><button type=button id=fit-zone>Fit drawing</button></div><p id=point-count role=status></p></div>"+
            Check("enabled","Zone active",row.Enabled)+Input("reason","Reason for publishing",attributes:"maxlength=180");
        var data=new {center=new {lat=area.Lat,lng=area.Lng},points=row.Points,others=all.Where(z=>z.Enabled&&z.Id!=row.Id).Select(z=>new {z.Kind,z.Radius,z.Points})};
        var editor="<section class=panel id=editor><h2>"+(edit==null?"Draw a new zone":"Edit "+E(row.Name))+"</h2>"+
            Form("/admin/zones/save",Token(ctx,af),fields,"Publish zone","zone-form")+"</section>"+
            "<script id=zone-data type=application/json>"+JsonSerializer.Serialize(data,JsonSerializerOptions.Web)+"</script><script src='/zone-editor.js' defer></script>";
        return ConsolePage(ctx,"Map zones","Mark closed roads and areas in red, or draw service territories for riders.",
            (saved==true?"<p class=feedback role=status>Zone saved.</p>":"")+Panel("Published zones",index)+editor,"<a class=action href='/admin/zones#editor'>New zone</a>");
    }

    static async Task<IResult> SaveZone(HttpContext ctx,RideDb db)
    {
        var f=await ctx.Request.ReadFormAsync();
        if(!Guid.TryParse(f["id"],out var id)||!int.TryParse(f["version"],out var version))throw new RuleError("Reopen the zone editor.",400);
        var row=await db.Set<MapZone>().FindAsync(id);
        if((row?.Version??0)!=version)throw new RuleError("Another administrator updated this zone. Reopen it before publishing.",409);
        var kind=f["kind"].ToString();
        if(kind is not ("Area" or "Road" or "Territory"))throw new RuleError("Choose a map rule.",400);
        var points=MapZones.ReadPoints(f["geometry"].ToString(),kind);
        int radius=25;
        if(kind=="Road" && (!int.TryParse(f["radius"],out radius)||radius is <5 or >250))throw new RuleError("Use a road buffer between 5 and 250 metres.",400);
        var name=Rules.Required(f["name"],80);var reason=Rules.Required(f["reason"],180);
        var vehicle=kind=="Territory"?f["vehicle"].ToString():"";
        if(vehicle!="")ServicePricing.Vehicle(vehicle);
        Guid? rider=null;
        if(kind=="Territory" && f["rider"].ToString()!=""){
            if(!Guid.TryParse(f["rider"],out var rid)||!await db.Set<Rider>().AnyAsync(r=>r.AccountId==rid))throw new RuleError("Select a registered rider.",400);
            rider=rid;
        }
        if(row==null){row=new MapZone{Id=id};db.Add(row);}
        row.Kind=kind;row.Name=name;row.Geometry=JsonSerializer.Serialize(points);row.Radius=radius;
        row.Vehicle=vehicle;row.RiderId=rider;row.Enabled=f.ContainsKey("enabled");
        row.Online=kind!="Territory" || f.ContainsKey("online");
        row.Pickup=kind!="Territory" || f.ContainsKey("pickup");
        row.Dropoff=kind!="Territory" || f.ContainsKey("dropoff");
        if(!row.Online&&!row.Pickup&&!row.Dropoff)throw new RuleError("Select at least one territory rule.",400);
        row.Version++;
        Audit(db,ctx.User,"Published map zone",id.ToString(),$"{name} · {kind} · {(row.Enabled?"Active":"Paused")} · version {row.Version} · {reason}");
        return Results.Redirect("/admin/zones?saved=true&edit="+id);
    }
}
