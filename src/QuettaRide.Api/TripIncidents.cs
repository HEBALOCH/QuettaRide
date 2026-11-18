using System.Security.Claims;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace QuettaRide;

public sealed class IncidentDetail
{
    public Guid TicketId { get; set; }
    public Guid Operation { get; set; }
    public string Kind { get; set; } = "";
    public DateTime Occurred { get; set; }
    public long? ExpensesPaisa { get; set; }
    public string? PolicyJson { get; set; }
    public string? InsurerReference { get; set; }
}

public sealed record ClaimContact(string Insurer, string PolicyReference, string ClaimsPhone, string TermsUrl, string Disclosure);
public sealed record IncidentInput(Guid Operation, string Kind, DateTimeOffset Occurred, string Summary,
    bool RequestInsurerReview=false, bool ConsentToShare=false, long? ExpensesPaisa=null, string? PolicyReference=null);

public static class TripIncidents
{
    public static void Configure(ModelBuilder model)
    {
        var row=model.Entity<IncidentDetail>();
        row.ToTable("IncidentDetail");
        row.HasKey(x=>x.TicketId);
        row.HasOne<Ticket>().WithOne().HasForeignKey<IncidentDetail>(x=>x.TicketId).OnDelete(DeleteBehavior.Restrict);
        row.HasIndex(x=>x.Operation).IsUnique();
    }

    public static Task PrepareSqlite(RideDb db)=>db.Database.ExecuteSqlRawAsync("""
        CREATE TABLE IF NOT EXISTS "IncidentDetail" ("TicketId" TEXT PRIMARY KEY NOT NULL REFERENCES "Ticket"("Id") ON DELETE RESTRICT,
            "Operation" TEXT NOT NULL,"Kind" TEXT NOT NULL,"Occurred" TEXT NOT NULL,"ExpensesPaisa" INTEGER,
            "PolicyJson" TEXT,"InsurerReference" TEXT);
        CREATE UNIQUE INDEX IF NOT EXISTS "IX_IncidentDetail_Operation" ON "IncidentDetail" ("Operation");
        """);

    static ClaimContact? Policy(IConfiguration cfg, Trip trip, string service)
    {
        var section=cfg.GetSection("InsuranceIntake");
        if(!bool.TryParse(section["Enabled"],out var enabled) || !enabled) return null;
        if(!DateTimeOffset.TryParse(section["EffectiveFromUtc"],out var start) || !DateTimeOffset.TryParse(section["EffectiveUntilUtc"],out var end)
            || trip.Created<start.UtcDateTime || trip.Created>=end.UtcDateTime
            || !section.GetSection("ServiceTypes").GetChildren().Any(x=>x.Value==service)) return null;
        var policy=new ClaimContact(section["Insurer"]?.Trim()??"",section["PolicyReference"]?.Trim()??"",
            section["ClaimsPhone"]?.Trim()??"",section["TermsUrl"]?.Trim()??"",section["Disclosure"]?.Trim()??"");
        if (policy.Insurer.Length is <1 or >180 || policy.PolicyReference.Length is <1 or >120
            || policy.Disclosure.Length is <1 or >1800 || !Uri.TryCreate(policy.TermsUrl,UriKind.Absolute,out var url)
            || url.Scheme!=Uri.UriSchemeHttps || url.UserInfo.Length!=0
            || !System.Text.RegularExpressions.Regex.IsMatch(policy.ClaimsPhone,@"^\+[1-9][0-9]{7,14}$")) return null;
        return policy;
    }

    static async Task<(Trip trip,ClaimContact? policy)> Context(RideDb db,Guid tripId,Guid user,IConfiguration cfg)
    {
        var trip=await db.Set<Trip>().AsNoTracking().SingleOrDefaultAsync(x=>x.Id==tripId&&(x.CustomerId==user||x.RiderId==user))
            ??throw new RuleError("Trip unavailable.",404);
        var service=await db.Set<Quote>().Where(q=>q.Id==trip.QuoteId).Select(q=>q.ServiceType).SingleAsync();
        return (trip,Policy(cfg,trip,service));
    }

    public static void Map(RouteGroupBuilder mobile)
    {
        mobile.MapGet("/trips/{tripId:guid}/incidents",async(Guid tripId, ClaimsPrincipal principal,RideDb db,IConfiguration cfg)=>{
            var user=principal.Id();
            var (_,policy)=await Context(db,tripId,user,cfg);
            var reports=await (from detail in db.Set<IncidentDetail>() join ticket in db.Set<Ticket>() on detail.TicketId equals ticket.Id
                where ticket.TripId==tripId && ticket.AccountId==user orderby ticket.Created descending
                select new{ticket.Id,ticket.Status,ticket.Created,detail.Kind,detail.Occurred,
                    insurerReviewRequested=detail.PolicyJson!=null,detail.InsurerReference}).Take(30).ToListAsync();
            return new{policy,reports};
        });
        mobile.MapPost("/trips/{tripId:guid}/incidents",async(Guid tripId,IncidentInput input,ClaimsPrincipal principal,RideDb db,IConfiguration cfg)=>{
            var user=principal.Id();
            var (trip,policy)=await Context(db,tripId,user,cfg);
            var summary=Rules.Required(input.Summary,1200);
            if(input.Operation==Guid.Empty || input.Kind is not ("Collision" or "SafetyConcern" or "ParcelLoss" or "ParcelDamage" or "Other"))
                throw new RuleError("Choose an incident category.",400);
            var occurred=new DateTime(input.Occurred.UtcTicks-input.Occurred.UtcTicks%10,DateTimeKind.Utc);
            if(occurred<trip.Created.AddMinutes(-1) || occurred>DateTime.UtcNow.AddMinutes(1))
                throw new RuleError("Enter an incident time between booking and now.",400);
            if(input.ExpensesPaisa is <0 || (!input.RequestInsurerReview && (input.ExpensesPaisa!=null||input.ConsentToShare||input.PolicyReference!=null)))
                throw new RuleError("Enter valid expenses only for insurer review.",400);
            var previous=await (from d in db.Set<IncidentDetail>() join t in db.Set<Ticket>() on d.TicketId equals t.Id
                where d.Operation==input.Operation select new{d,t}).SingleOrDefaultAsync();
            if(previous!=null)
            {
                var priorPolicy=previous.d.PolicyJson==null?null:JsonSerializer.Deserialize<ClaimContact>(previous.d.PolicyJson);
                if(previous.t.AccountId!=user || previous.t.TripId!=tripId || previous.t.Message!=summary || previous.d.Kind!=input.Kind
                   || previous.d.Occurred!=occurred || previous.d.ExpensesPaisa!=input.ExpensesPaisa || (priorPolicy!=null)!=input.RequestInsurerReview
                   || (priorPolicy!=null && (!input.ConsentToShare || priorPolicy.PolicyReference!=input.PolicyReference)))
                    throw new RuleError("This report reference is already in use.");
                return Results.Ok(new{previous.t.Id,previous.t.Status});
            }
            if(input.RequestInsurerReview && (policy==null || !input.ConsentToShare || input.PolicyReference!=policy.PolicyReference))
                throw new RuleError("Review the available policy and confirm consent before requesting insurer review.",409);
            var ticket=new Ticket{AccountId=user,TripId=tripId,Message=summary,Status="Open",Created=DateTime.UtcNow};
            db.Add(ticket);
            db.Add(new IncidentDetail{TicketId=ticket.Id,Operation=input.Operation,Kind=input.Kind,Occurred=occurred,
                ExpensesPaisa=input.ExpensesPaisa,PolicyJson=input.RequestInsurerReview?JsonSerializer.Serialize(policy):null});
            return Results.Ok(new{ticket.Id,ticket.Status});
        });
    }
}
