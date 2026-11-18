using System.Security.Claims;
using Microsoft.EntityFrameworkCore;

namespace QuettaRide;

public sealed class CommuteDeparture : Row
{
    public Guid SeriesId { get; set; }
    public Guid RiderId { get; set; }
    public Guid? CompanyId { get; set; }
    public string Pickup { get; set; } = "";
    public string Destination { get; set; } = "";
    public DateTime StartUtc { get; set; }
    public DateTime EndUtc { get; set; }
    public int Capacity { get; set; }
    public long SeatFarePaisa { get; set; }
    public string State { get; set; } = "Scheduled";
}

public sealed class CommuteSeat : Row
{
    public Guid DepartureId { get; set; }
    public Guid CustomerId { get; set; }
    public bool Reserved { get; set; }
    public DateTime Updated { get; set; }
}

public record CommuteSelection(bool Series = false);
public sealed record CommuteSchedule(Guid SeriesId,Guid RiderId,Guid? CompanyId,string Pickup,string Destination,
    DateOnly First,DateOnly Last,TimeOnly Time,string Repeat,int DurationMinutes,int Capacity,long SeatFarePaisa);
public static class Commutes
{
    public static void Configure(ModelBuilder model)
    {
        var departure=model.Entity<CommuteDeparture>().ToTable("CommuteDeparture");
        departure.HasOne<Account>().WithMany().HasForeignKey(d=>d.RiderId).OnDelete(DeleteBehavior.Restrict);
        departure.HasOne<Company>().WithMany().HasForeignKey(d=>d.CompanyId).OnDelete(DeleteBehavior.Restrict);
        departure.HasIndex(d=>new{d.SeriesId,d.StartUtc}).IsUnique();
        departure.HasIndex(d=>new{d.RiderId,d.StartUtc});
        var seat=model.Entity<CommuteSeat>().ToTable("CommuteSeat");
        seat.HasOne<CommuteDeparture>().WithMany().HasForeignKey(s=>s.DepartureId).OnDelete(DeleteBehavior.Restrict);
        seat.HasOne<Account>().WithMany().HasForeignKey(s=>s.CustomerId).OnDelete(DeleteBehavior.Restrict);
        seat.HasIndex(s=>new{s.DepartureId,s.CustomerId}).IsUnique();
    }

    public static Task PrepareSqlite(RideDb db)=>db.Database.ExecuteSqlRawAsync("""
        CREATE TABLE IF NOT EXISTS "CommuteDeparture" (
            "Id" TEXT NOT NULL PRIMARY KEY, "SeriesId" TEXT NOT NULL,
            "RiderId" TEXT NOT NULL REFERENCES "Account"("Id") ON DELETE RESTRICT,
            "CompanyId" TEXT REFERENCES "Company"("Id") ON DELETE RESTRICT,
            "Pickup" TEXT NOT NULL, "Destination" TEXT NOT NULL, "StartUtc" TEXT NOT NULL, "EndUtc" TEXT NOT NULL,
            "Capacity" INTEGER NOT NULL, "SeatFarePaisa" INTEGER NOT NULL, "State" TEXT NOT NULL);
        CREATE UNIQUE INDEX IF NOT EXISTS "IX_CommuteDeparture_SeriesId_StartUtc" ON "CommuteDeparture" ("SeriesId","StartUtc");
        CREATE INDEX IF NOT EXISTS "IX_CommuteDeparture_RiderId_StartUtc" ON "CommuteDeparture" ("RiderId","StartUtc");
        CREATE INDEX IF NOT EXISTS "IX_CommuteDeparture_CompanyId" ON "CommuteDeparture" ("CompanyId");
        CREATE TABLE IF NOT EXISTS "CommuteSeat" (
            "Id" TEXT NOT NULL PRIMARY KEY, "DepartureId" TEXT NOT NULL REFERENCES "CommuteDeparture"("Id") ON DELETE RESTRICT,
            "CustomerId" TEXT NOT NULL REFERENCES "Account"("Id") ON DELETE RESTRICT, "Reserved" INTEGER NOT NULL, "Updated" TEXT NOT NULL);
        CREATE UNIQUE INDEX IF NOT EXISTS "IX_CommuteSeat_DepartureId_CustomerId" ON "CommuteSeat" ("DepartureId","CustomerId");
        CREATE INDEX IF NOT EXISTS "IX_CommuteSeat_CustomerId" ON "CommuteSeat" ("CustomerId");
        """);

    public static async Task Schedule(RideDb db,CommuteSchedule request)
    {
        var pickup=Rules.Required(request.Pickup,100);
        var destination=Rules.Required(request.Destination,100);
        if(pickup.Equals(destination,StringComparison.OrdinalIgnoreCase))throw new RuleError("Enter different pickup and destination stops.",400);
        var today=DateOnly.FromDateTime(DateTime.UtcNow.AddHours(5));
        if(request.SeriesId==Guid.Empty||request.First<today||request.First>today.AddDays(90)||
            request.Last<request.First||request.Last>request.First.AddDays(30)||request.DurationMinutes is <10 or >240||
            request.SeatFarePaisa is <0 or >1_000_000||request.Repeat is not ("Once" or "Weekdays" or "Weekends" or "Daily"))
            throw new RuleError("Choose a future schedule of up to 31 days, a 10–240 minute journey and a valid seat fare.",400);
        var rider=await (from r in db.Set<Rider>() join a in db.Set<Account>() on r.AccountId equals a.Id
                         where a.Id==request.RiderId&&a.Enabled&&r.Approved select r).SingleOrDefaultAsync();
        if(rider==null)throw new RuleError("Choose an approved driver.");
        var max=rider.VehicleType switch{"Car"=>4,"Rickshaw"=>3,_=>1};
        if(request.Capacity<1||request.Capacity>max)throw new RuleError($"This vehicle allows at most {max} passenger seats.",400);
        if(request.CompanyId is Guid company&&!await db.Set<Company>().AnyAsync(c=>c.Id==company&&c.Approved))
            throw new RuleError("Choose an active company.",400);
        var starts=new List<DateTime>();
        for(var day=request.First;day<=request.Last;day=day.AddDays(1))
        {
            bool weekend=day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
            if(request.Repeat=="Weekdays"&&weekend||request.Repeat=="Weekends"&&!weekend)continue;
            var utc=DateTime.SpecifyKind(day.ToDateTime(request.Time).AddHours(-5),DateTimeKind.Utc);
            if(utc<=DateTime.UtcNow)throw new RuleError("The departure has already passed.",400);
            starts.Add(utc);
            if(request.Repeat=="Once")break;
        }
        if(starts.Count==0)throw new RuleError("No dates match the selected repeat pattern.",400);
        var existing=await db.Set<CommuteDeparture>().Where(d=>d.SeriesId==request.SeriesId).OrderBy(d=>d.StartUtc).ToListAsync();
        if(existing.Count>0){
            if(!existing.Select(d=>d.StartUtc).SequenceEqual(starts)||existing.Any(d=>d.RiderId!=request.RiderId||d.CompanyId!=request.CompanyId||
                d.Capacity!=request.Capacity||d.SeatFarePaisa!=request.SeatFarePaisa||d.Pickup!=pickup||d.Destination!=destination||
                d.EndUtc!=d.StartUtc.AddMinutes(request.DurationMinutes)))throw new RuleError("Schedule reference already used.");
            return;
        }
        var windowEnd=starts[^1].AddMinutes(request.DurationMinutes);
        var conflicts=await db.Set<CommuteDeparture>().Where(d=>d.RiderId==request.RiderId&&d.State!="Cancelled"&&d.StartUtc<windowEnd&&d.EndUtc>starts[0])
            .Select(d=>new{d.StartUtc,d.EndUtc}).ToListAsync();
        if(starts.Any(s=>conflicts.Any(d=>d.StartUtc<s.AddMinutes(request.DurationMinutes)&&d.EndUtc>s)))throw new RuleError("The driver already has a departure at that time.");
        var busy=await (from trip in db.Set<Trip>() join quote in db.Set<Quote>() on trip.QuoteId equals quote.Id
            where trip.RiderId==request.RiderId&&(trip.State=="Assigned"||trip.State=="Arrived"||trip.State=="InProgress")
            select new{trip.Id,trip.State,quote.Seconds,quote.RentalHours}).SingleOrDefaultAsync();
        if(busy!=null)
        {
            var now=DateTime.UtcNow;
            var started=busy.State=="InProgress"?await db.Set<TripEvent>().Where(e=>e.TripId==busy.Id&&e.Kind=="InProgress")
                .Select(e=>(DateTime?)e.At).MaxAsync():null;
            var duration=busy.RentalHours>0?busy.RentalHours*3600:busy.Seconds;
            var expected=(started??now.AddMinutes(10)).AddSeconds(duration);
            var occupiedUntil=expected>now.AddMinutes(10)?expected:now.AddMinutes(10);
            if(starts.Any(s=>s<occupiedUntil))throw new RuleError("The driver is already on a booking during this departure.");
        }
        foreach(var start in starts)
            db.Add(new CommuteDeparture{SeriesId=request.SeriesId,RiderId=request.RiderId,CompanyId=request.CompanyId,Pickup=pickup,Destination=destination,
                StartUtc=start,EndUtc=start.AddMinutes(request.DurationMinutes),Capacity=request.Capacity,SeatFarePaisa=request.SeatFarePaisa});
    }

    static IQueryable<CommuteDeparture> Accessible(RideDb db,Guid customer)
    {
        var companies=CompanyBilling.Choices(db,customer);
        return db.Set<CommuteDeparture>().Where(d=>!d.CompanyId.HasValue||companies.Any(c=>c.Id==d.CompanyId)||
            db.Set<CommuteSeat>().Any(s=>s.DepartureId==d.Id&&s.CustomerId==customer&&s.Reserved));
    }

    public static void Map(RouteGroupBuilder api)
    {
        var customers=api.MapGroup("/customer/commutes").RequireAuthorization("Customer");
        var partners=api.MapGroup("/partner/commutes").RequireAuthorization("Partner");
        customers.MapGet("",(ClaimsPrincipal u,RideDb db,int? page)=>List(db,u.Id(),false,page??0));
        partners.MapGet("",(ClaimsPrincipal u,RideDb db,int? page)=>List(db,u.Id(),true,page??0));
        customers.MapPost("/{id:guid}/reserve",(Guid id,CommuteSelection request,ClaimsPrincipal u,RideDb db)=>Seats(db,u.Id(),id,request.Series,true));
        customers.MapPost("/{id:guid}/cancel",(Guid id,CommuteSelection request,ClaimsPrincipal u,RideDb db)=>Seats(db,u.Id(),id,request.Series,false));
        partners.MapGet("/{id:guid}/manifest",async(Guid id,ClaimsPrincipal u,RideDb db)=>{
            var d=await db.Set<CommuteDeparture>().SingleOrDefaultAsync(d=>d.Id==id&&d.RiderId==u.Id());
            if(d==null||d.State=="Cancelled"||d.EndUtc<DateTime.UtcNow.AddDays(-1))throw new RuleError("Departure unavailable.",404);
            if(!await db.Set<Rider>().AnyAsync(r=>r.AccountId==d.RiderId&&r.Approved))throw new RuleError("Driver approval is required.",403);
            return await Manifest(db,id);
        });
    }

    static async Task<object> List(RideDb db,Guid account,bool partner,int page)
    {
        var now=DateTime.UtcNow;
        var query=partner?db.Set<CommuteDeparture>().Where(d=>d.RiderId==account):Accessible(db,account);
        return await (from d in query join r in db.Set<Account>() on d.RiderId equals r.Id
            join vehicle in db.Set<Rider>() on d.RiderId equals vehicle.AccountId
            where d.EndUtc>=now&&(partner||d.State!="Cancelled"||db.Set<CommuteSeat>().Any(s=>s.DepartureId==d.Id&&s.CustomerId==account&&s.Reserved))
            orderby d.StartUtc,d.Id
            select new{d.Id,d.SeriesId,d.Pickup,d.Destination,d.StartUtc,d.EndUtc,d.Capacity,d.SeatFarePaisa,
                state=d.State=="Scheduled"&&(!vehicle.Approved||!r.Enabled)?"Driver unavailable":d.State,
                driver=r.Name,companyOnly=d.CompanyId!=null,available=d.Capacity-db.Set<CommuteSeat>().Count(s=>s.DepartureId==d.Id&&s.Reserved),
                reserved=db.Set<CommuteSeat>().Any(s=>s.DepartureId==d.Id&&s.CustomerId==account&&s.Reserved)})
            .Skip(Math.Clamp(page,0,10000)*30).Take(30).ToListAsync();
    }

    static async Task<object> Seats(RideDb db,Guid account,Guid id,bool series,bool reserve)
    {
        if(reserve) await ServiceControls.Require(db,"Commute");
        var selected=await Accessible(db,account).SingleOrDefaultAsync(d=>d.Id==id)??throw new RuleError("Departure unavailable.",404);
        var now=DateTime.UtcNow;
        if(selected.StartUtc<=now||selected.State!="Scheduled")throw new RuleError("This departure is closed.");
        var dates=await db.Set<CommuteDeparture>().Where(d=>d.SeriesId==selected.SeriesId&&d.StartUtc>=selected.StartUtc&&
            (series||d.Id==id)&&d.State=="Scheduled").OrderBy(d=>d.StartUtc).ToListAsync();
        if(reserve&&selected.CompanyId is Guid company&&!await CompanyBilling.Choices(db,account).AnyAsync(c=>c.Id==company))
            throw new RuleError("Company membership is required.",403);
        if(reserve&&!await (from r in db.Set<Rider>() join a in db.Set<Account>() on r.AccountId equals a.Id
            where a.Id==selected.RiderId&&a.Enabled&&r.Approved select a.Id).AnyAsync())
            throw new RuleError("Reservations are paused while the driver is unavailable.");
        var ids=dates.Select(d=>d.Id).ToList();
        var existing=await db.Set<CommuteSeat>().Where(s=>s.CustomerId==account&&ids.Contains(s.DepartureId)).ToDictionaryAsync(s=>s.DepartureId);
        if(reserve){
            var counts=await db.Set<CommuteSeat>().Where(s=>s.Reserved&&ids.Contains(s.DepartureId))
                .GroupBy(s=>s.DepartureId).Select(g=>new{Id=g.Key,Count=g.Count()}).ToDictionaryAsync(g=>g.Id,g=>g.Count);
            if(dates.Any(d=>existing.GetValueOrDefault(d.Id)?.Reserved!=true&&counts.GetValueOrDefault(d.Id)>=d.Capacity))
                throw new RuleError("A selected departure is full. Choose another date.");
            var other=await (from d in db.Set<CommuteDeparture>() join s in db.Set<CommuteSeat>() on d.Id equals s.DepartureId
                where !ids.Contains(d.Id)&&s.CustomerId==account&&s.Reserved&&d.State=="Scheduled"&&d.EndUtc>selected.StartUtc&&d.StartUtc<dates.Last().EndUtc
                select new{d.StartUtc,d.EndUtc}).ToListAsync();
            if(dates.Any(d=>other.Any(o=>o.StartUtc<d.EndUtc&&o.EndUtc>d.StartUtc)))throw new RuleError("You already have an overlapping commute.");
        }
        foreach(var d in dates)
        {
            if(!existing.TryGetValue(d.Id,out var seat)){
                if(!reserve)continue;
                seat=new CommuteSeat{DepartureId=d.Id,CustomerId=account};db.Add(seat);
            }
            if(seat.Reserved!=reserve){seat.Reserved=reserve;seat.Updated=now;}
        }
        return new{selected=dates.Count,reserved=reserve};
    }

    public static async Task<List<string>> Manifest(RideDb db,Guid id)=>await (from s in db.Set<CommuteSeat>()
        join a in db.Set<Account>() on s.CustomerId equals a.Id where s.DepartureId==id&&s.Reserved orderby a.Name,a.Id
        select a.Name).ToListAsync();
}
