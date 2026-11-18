using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;

namespace QuettaRide;

public static partial class AdminEndpoints
{
    static void MapCommutes(RouteGroupBuilder admin)
    {
        admin.MapGet("/commutes",async(HttpContext ctx,IAntiforgery af,RideDb db,int? page)=>{
            if(!StaffAccess.Has(ctx.User,"commutes"))return Results.Forbid();
            var token=Token(ctx,af);
            var riders=await (from r in db.Set<Rider>() join a in db.Set<Account>() on r.AccountId equals a.Id
                where r.Approved&&a.Enabled orderby a.Name select new{a.Id,a.Name,r.VehicleType,r.Plate}).ToListAsync();
            var companies=await db.Set<Company>().Where(c=>c.Approved).OrderBy(c=>c.Name).ToListAsync();
            var driver="<label>Assigned driver<select required name=rider>"+string.Concat(riders.Select(r=>$"<option value='{r.Id}'>{E(r.Name)} · {E(r.VehicleType)} · {E(r.Plate)}</option>"))+"</select></label>";
            var company="<label>Passenger eligibility<select name=company><option value=''>Open to everyone</option>"+string.Concat(companies.Select(c=>$"<option value='{c.Id}'>{E(c.Name)}</option>"))+"</select></label>";
            var nextDay=DateTime.UtcNow.AddHours(5).Date.AddDays(1).ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
            var fields=Hidden("series",Guid.NewGuid())+driver+company+Input("pickup","Pickup stop",attributes:"maxlength=100")+Input("destination","Destination stop",attributes:"maxlength=100")+
                Input("first","First date","date",nextDay)+Input("last","Last date","date",nextDay)+Select("repeat","Repeat",["Once","Weekdays","Weekends","Daily"])+
                Input("time","Departure time in Quetta","time","08:00")+Input("duration","Journey duration (minutes)","number","45","min=10 max=240")+
                Input("capacity","Passenger seats","number","1","min=1 max=4")+Input("fare","Cash fare per seat per departure (PKR)","number","0","min=0 max=10000 step=0.01");
            var body=new StringBuilder(Panel("Schedule a pickup",riders.Count==0?Empty("No approved drivers","Approve a driver before scheduling a route."):Form("/admin/commutes",token,fields,"Create schedule")));
            var index=Math.Clamp(page??0,0,10000);
            var cutoff=DateTime.UtcNow.AddDays(-1);
            var rows=await (from d in db.Set<CommuteDeparture>() join r in db.Set<Account>() on d.RiderId equals r.Id
                where d.EndUtc>=cutoff orderby d.StartUtc,d.Id select new{d,r.Name,used=db.Set<CommuteSeat>().Count(s=>s.DepartureId==d.Id&&s.Reserved)})
                .Skip(index*40).Take(41).ToListAsync();
            var list=rows.Count==0?Empty("No scheduled departures","Create a schedule to open seat reservations."):
                "<div class=table-scroll><table><thead><tr><th>Departure (Quetta)</th><th>Route</th><th>Driver</th><th>Reserved</th><th>Status</th></tr></thead><tbody>"+
                string.Concat(rows.Take(40).Select(x=>$"<tr><td><a href='/admin/commutes/{x.d.Id}'>{E(Time(x.d.StartUtc))}</a></td><td>{E(x.d.Pickup)} → {E(x.d.Destination)}</td><td>{E(x.Name)}</td><td>{x.used} / {x.d.Capacity}</td><td>{Badge(x.d.State)}</td></tr>"))+"</tbody></table></div>";
            body.Append(Panel("Departures",list+Pager(index,rows.Count>40,null)));
            return ConsolePage(ctx,"Scheduled commutes","Manage pickup schedules, passenger seats and driver manifests.",body.ToString());
        });
        admin.MapPost("/commutes",async(HttpContext ctx,RideDb db)=>{
            if(!StaffAccess.Has(ctx.User,"commutes"))return Results.Forbid();
            var f=await ctx.Request.ReadFormAsync();
            if(!Guid.TryParse(f["series"],out var series)||!Guid.TryParse(f["rider"],out var driver)||
                !DateOnly.TryParseExact(f["first"],"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out var first)||
                !DateOnly.TryParseExact(f["last"],"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out var last)||
                !TimeOnly.TryParseExact(f["time"],"HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.None,out var time)||
                !int.TryParse(f["duration"],out var minutes)||!int.TryParse(f["capacity"],out var seats)||
                !decimal.TryParse(f["fare"],NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var fare)||
                fare is <0 or >10000||decimal.Round(fare,2)!=fare)
                throw new RuleError("Check the driver, dates, time, seat count and fare.",400);
            Guid? company=null;
            if(!string.IsNullOrWhiteSpace(f["company"])){
                if(!Guid.TryParse(f["company"],out var chosen))throw new RuleError("Choose a company.",400);
                company=chosen;
            }
            await Commutes.Schedule(db,new(series,driver,company,f["pickup"].ToString(),f["destination"].ToString(),first,last,time,
                f["repeat"].ToString(),minutes,seats,(long)(fare*100)));
            Audit(db,ctx.User,"Scheduled commute",series.ToString(),f["repeat"].ToString());
            return Results.Redirect("/admin/commutes");
        });
        admin.MapGet("/commutes/{id:guid}",async(Guid id,HttpContext ctx,IAntiforgery af,RideDb db)=>{
            if(!StaffAccess.Has(ctx.User,"commutes"))return Results.Forbid();
            var d=await db.Set<CommuteDeparture>().FindAsync(id)??throw new RuleError("Departure unavailable.",404);
            var names=await Commutes.Manifest(db,id);
            var head="<dl class=facts>"+Fact("Pickup",d.Pickup)+Fact("Destination",d.Destination)+Fact("Departure (Quetta)",Time(d.StartUtc))+
                Fact("Seat fare",Rules.Pkr(d.SeatFarePaisa))+Fact("Reserved",names.Count+" / "+d.Capacity)+Fact("Status",d.State)+"</dl>";
            var list=names.Count==0?Empty("No reservations","Passenger names appear here when seats are reserved."):"<ol>"+string.Concat(names.Select(n=>"<li>"+E(n)+"</li>"))+"</ol>";
            var body=Panel("Departure",head)+Panel("Passenger manifest",list);
            if(d.StartUtc>DateTime.UtcNow&&d.State=="Scheduled")
                body+=Panel("Cancel departures",Form("/admin/commutes/"+id+"/cancel",Token(ctx,af),Select("scope","Cancel",["This departure","This and later departures"])+Input("reason","Reason",attributes:"maxlength=160"),"Cancel departures","danger"));
            return ConsolePage(ctx,"Commute manifest","Confirmed passengers for this departure.",body);
        });
        admin.MapPost("/commutes/{id:guid}/cancel",async(Guid id,HttpContext ctx,RideDb db)=>{
            if(!StaffAccess.Has(ctx.User,"commutes"))return Results.Forbid();
            var d=await db.Set<CommuteDeparture>().FindAsync(id)??throw new RuleError("Departure unavailable.",404);
            if(d.StartUtc<=DateTime.UtcNow)throw new RuleError("This departure has already started.");
            var f=await ctx.Request.ReadFormAsync();var reason=Rules.Required(f["reason"],160);
            var scope=f["scope"].ToString();
            if(scope is not ("This departure" or "This and later departures"))throw new RuleError("Choose a cancellation scope.",400);
            var all=scope=="This and later departures";
            await db.Set<CommuteDeparture>().Where(x=>x.SeriesId==d.SeriesId&&x.StartUtc>=d.StartUtc&&(all||x.Id==id))
                .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.State,"Cancelled"));
            Audit(db,ctx.User,"Cancelled commute",id.ToString(),reason);
            return Results.Redirect("/admin/commutes/"+id);
        });
    }
}
