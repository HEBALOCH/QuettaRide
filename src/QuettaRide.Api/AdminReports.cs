using System.Text;
using Microsoft.EntityFrameworkCore;

namespace QuettaRide;

public static partial class AdminEndpoints
{
    static string DataTable(string[] headings,IEnumerable<string[]> rows){
        var b=new StringBuilder("<div class=table-scroll><table class=report-table><thead><tr>");
        foreach(var h in headings)b.Append($"<th>{E(h)}</th>");
        b.Append("</tr></thead><tbody>");bool any=false;
        foreach(var row in rows){any=true;b.Append("<tr>");foreach(var cell in row)b.Append($"<td>{E(cell)}</td>");b.Append("</tr>");}
        if(!any)b.Append($"<tr><td colspan='{headings.Length}'>No matching records.</td></tr>");
        return b.Append("</tbody></table></div>").ToString();
    }
    static async Task<IResult> ReportsPage(HttpContext ctx,RideDb db,string? type,string? start,string? end,string? vehicle,string? status){
        var types=new List<string>();
        if(StaffAccess.Has(ctx.User,"riders"))types.Add("Rider performance");
        if(StaffAccess.Has(ctx.User,"bookings"))types.AddRange(["Customer activity","Date-wise completed rides"]);
        if(StaffAccess.Has(ctx.User,"finance"))types.Add("Financial summary");
        if(ctx.User.IsInRole(StaffAccess.Owner))types.Add("System audit logs");
        type??=types.FirstOrDefault();
        if(type==null||!types.Contains(type))return Results.Forbid();
        var today=DateTime.UtcNow.AddHours(5);
        start??=today.AddDays(-29).ToString("yyyy-MM-dd");end??=today.ToString("yyyy-MM-dd");
        var from=LocalDate(start);var until=LocalDate(end).AddDays(1);
        if(until<=from || until>from.AddDays(366))throw new RuleError("Choose a date range of 1 to 366 days.",400);
        vehicle??="All";status??="All";
        var filters=Select("type","Report",types,type)+Input("start","Start date","date",start)+Input("end","End date","date",end);
        string table;
        if(type=="System audit logs"){
            var audit=await db.Set<Audit>().Where(a=>a.At>=from&&a.At<until).OrderByDescending(a=>a.At).ToListAsync();
            table=DataTable(["Quetta time","Staff","Action","Subject","Reason"],audit.Select(a=>new[]{a.At.AddHours(5).ToString("yyyy-MM-dd HH:mm"),a.Actor,a.Action,a.Subject,a.Reason}));
        }else{
            var states=new[]{"All","Searching","Assigned","Arrived","InProgress","Completed","Cancelled","NoRiderFound"};
            if(!states.Contains(status)||vehicle!="All"&&!ServicePricing.Vehicles.Contains(vehicle))throw new RuleError("Unknown report filter.",400);
            bool completed=type is "Date-wise completed rides" or "Financial summary";
            if(completed)status="Completed";
            filters+=Select("vehicle","Vehicle type",new[]{"All"}.Concat(ServicePricing.Vehicles),vehicle)+Select("status","Ride status",completed?["Completed"]:states,status);
            var trips=from t in db.Set<Trip>() join q in db.Set<Quote>() on t.QuoteId equals q.Id
                join customer in db.Set<Account>() on t.CustomerId equals customer.Id
                join rider in db.Set<Account>() on t.RiderId equals (Guid?)rider.Id into riders
                from rider in riders.DefaultIfEmpty()
                let date=completed?t.Completed:t.Created
                where date>=(@from) && date<until && (vehicle=="All"||vehicle==q.VehicleType) && (status=="All"||status==t.State)
                select new{t.CustomerId,t.RiderId,Customer=customer.Name,Rider=rider==null?"Unassigned":rider.Name,t.State,q.Fare,q.Commission,Date=date};
            var rows=await trips.ToListAsync();
            if(type=="Rider performance")table=DataTable(["Rider","Assigned trips","Completed","Completed fares"],rows.Where(r=>r.RiderId!=null).GroupBy(r=>new{r.RiderId,r.Rider}).OrderByDescending(g=>g.Count()).Select(g=>new[]{g.Key.Rider,g.Count().ToString(),g.Count(r=>r.State=="Completed").ToString(),Rules.Pkr(g.Where(r=>r.State=="Completed").Sum(r=>r.Fare))}));
            else if(type=="Customer activity")table=DataTable(["Customer","Bookings","Completed","Completed fares"],rows.GroupBy(r=>new{r.CustomerId,r.Customer}).OrderByDescending(g=>g.Count()).Select(g=>new[]{g.Key.Customer,g.Count().ToString(),g.Count(r=>r.State=="Completed").ToString(),Rules.Pkr(g.Where(r=>r.State=="Completed").Sum(r=>r.Fare))}));
            else table=DataTable(type=="Financial summary"?["Completion date","Rides","Gross fares","Commission","Fare less commission"]:["Completion date","Completed rides","Gross fares"],rows.GroupBy(r=>r.Date!.Value.AddHours(5).Date).OrderBy(g=>g.Key).Select(g=>type=="Financial summary"?new[]{g.Key.ToString("yyyy-MM-dd"),g.Count().ToString(),Rules.Pkr(g.Sum(r=>r.Fare)),Rules.Pkr(g.Sum(r=>r.Commission)),Rules.Pkr(g.Sum(r=>r.Fare-r.Commission))}:new[]{g.Key.ToString("yyyy-MM-dd"),g.Count().ToString(),Rules.Pkr(g.Sum(r=>r.Fare))}));
        }
        var context=$"<p>{E(start)} through {E(end)} · Quetta time"+(type=="System audit logs"?"":$" · {E(vehicle)} · {E(status)}")+"</p>";
        return ConsolePage(ctx,"Reports & exports","Choose a report and date range.",$"<form class='fields report-filter' method=get>{filters}<button>Run report</button></form>"+Panel(type,context+table)+"<button type=button onclick='window.print()'>Print / Save PDF</button>");
    }
    static bool CanSeePerson(HttpContext ctx,string role)=>role switch{"riders"=>StaffAccess.Has(ctx.User,"riders"),"customers"=>StaffAccess.Has(ctx.User,"bookings"),_=>false};
    static async Task<IResult> PeoplePage(string role,HttpContext ctx,RideDb db,string? q,int? page){
        if(!CanSeePerson(ctx,role))return Results.Forbid();
        string filter=q?.Trim()??"",accountRole=role=="riders"?"Partner":"Customer";
        int index=Math.Clamp(page??0,0,10000);
        var people=await db.Set<Account>().Where(a=>a.Role==accountRole&&(filter==""||a.Name.Contains(filter)||a.Phone.Contains(filter))).OrderBy(a=>a.Name).ThenBy(a=>a.Id).Skip(index*30).Take(31).ToListAsync();
        var links=string.Concat(people.Take(30).Select(a=>$"<p><a href='/admin/people/{role}/{a.Id}'>{E(a.Name)}</a> · {E(a.Phone)}</p>"));
        return ConsolePage(ctx,role=="riders"?"Rider ranks & profiles":"Customer profiles","Search by name or mobile number.",Panel("Find a profile",Search("Name or mobile",filter,"Search")+links+Pager(index,people.Count>30,filter)));
    }
    static async Task<IResult> PersonPage(string role,Guid id,HttpContext ctx,RideDb db,int? page){
        if(!CanSeePerson(ctx,role))return Results.Forbid();
        bool rider=role=="riders";
        var person=await db.Set<Account>().FindAsync(id);
        if(person==null||person.Role!=(rider?"Partner":"Customer"))return Results.NotFound();
        var trips=from t in db.Set<Trip>() join q in db.Set<Quote>() on t.QuoteId equals q.Id where rider?t.RiderId==id:t.CustomerId==id select new{t.Id,t.State,t.Created,q.Fare,q.VehicleType,q.FareBasisJson};
        var done=trips.Where(x=>x.State=="Completed");
        int count=await done.CountAsync();
        var stars=rider?await (from r in db.Set<Rating>() join t in db.Set<Trip>() on r.TripId equals t.Id where t.RiderId==id select (double?)r.Stars).AverageAsync():
            await (from r in db.Set<CustomerRating>() join t in db.Set<Trip>() on r.TripId equals t.Id where t.CustomerId==id select (double?)r.Stars).AverageAsync();
        var b=new StringBuilder($"<p>{E(person.Phone)} · {count} completed rides · Rating {stars?.ToString("0.0")??"Unrated"}</p>");
        if(rider){
            var offers=db.Set<Offer>().Where(o=>o.RiderId==id && o.State!="Pending" && o.State!="Cancelled");
            int total=await offers.CountAsync();
            int accepted=await offers.CountAsync(o=>o.State=="Accepted"||o.State=="Proposed"||o.State=="Selected");
            double rate=total==0?0:100d*accepted/total;
            string tier=count>=500&&rate>=90&&stars>=4.8?"Platinum":count>=150&&rate>=80&&stars>=4.5?"Gold":count>=30&&rate>=65&&stars>=4?"Silver":"Bronze";
            b.Append(Panel("Rider rank",Badge(tier)+$"<p>Acceptance {rate:0.#}% ({accepted}/{total})</p>"));
            b.Append(Panel("Wallet",Rules.Pkr(await Wallet.Available(db,id))));
            var docs=await db.Set<Document>().Where(d=>d.RiderId==id&&d.Status!="Replaced").OrderByDescending(d=>d.Created).ToListAsync();
            b.Append(Panel("Document verification",DataTable(["Document","Status"],docs.DistinctBy(x=>x.Kind).Select(d=>new[]{d.Kind,d.Status}))));
            foreach(var t in await db.Set<RideTarget>().ToListAsync()){
                var now=DateTime.UtcNow;var progress=await Commerce.Progress(db,t,id,now);var since=Commerce.PeriodStart(t,now);
                var award=await db.Set<TargetAward>().FirstOrDefaultAsync(x=>x.RiderId==id&&x.TargetId==t.Id&&x.PeriodStart==since);
                string Unit(long n)=>t.Metric=="Revenue"?Rules.Pkr(n):n.ToString();
                b.Append(Panel(t.Period+" "+t.Metric,$"<progress value='{Math.Min(progress,t.Threshold)}' max='{t.Threshold}'></progress> {Unit(progress)} / {Unit(t.Threshold)} · {Rules.Pkr(t.Reward)} · {(award==null?"In progress":award.Posted?"Paid":"Awaiting payout")}"));
            }
        }else b.Append(Panel("Total spend on completed rides",Rules.Pkr(await done.SumAsync(x=>x.Fare))));
        int index=Math.Clamp(page??0,0,10000);
        var history=await trips.OrderByDescending(x=>x.Created).ThenBy(x=>x.Id).Skip(index*40).Take(41).ToListAsync();
        b.Append(Panel("Ride history",DataTable(["Quetta date","Vehicle","State","Fare","Applied promo"],history.Take(40).Select(x=>new[]{x.Created.AddHours(5).ToString("yyyy-MM-dd"),CategoryLabel(x.VehicleType),x.State,Rules.Pkr(x.Fare),FareBasis.Read(new Quote{FareBasisJson=x.FareBasisJson})?.Promo??"—"}))+Pager(index,history.Count>40,"")));
        return ConsolePage(ctx,person.Name,rider?"Rider profile":"Customer profile",b.ToString());
    }
}
