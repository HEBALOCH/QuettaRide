using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;

namespace QuettaRide;

public sealed class TripShare
{
    public Guid TripId { get; set; }
    public Guid RiderId { get; set; }
    public string Digest { get; set; } = "";
    public DateTime Until { get; set; }
}

public sealed record SharedLink(string Token);

public static class TripSharing
{
    public static void Configure(ModelBuilder model)
    {
        var e = model.Entity<TripShare>().ToTable("TripShare");
        e.HasKey(x=>x.TripId);
        e.HasIndex(x=>x.Digest).IsUnique();
        e.HasOne<Trip>().WithOne().HasForeignKey<TripShare>(x=>x.TripId);
    }
    public static Task UpgradeSqlite(RideDb db) => db.Database.ExecuteSqlRawAsync("""
        CREATE TABLE IF NOT EXISTS "TripShare" ("TripId" TEXT NOT NULL PRIMARY KEY REFERENCES "Trip"("Id") ON DELETE CASCADE,
          "RiderId" TEXT NOT NULL, "Digest" TEXT NOT NULL, "Until" TEXT NOT NULL);
        CREATE UNIQUE INDEX IF NOT EXISTS "IX_TripShare_Digest" ON "TripShare"("Digest");
        """);

    public static Uri? BaseUrl(IConfiguration cfg)
    {
        if (!Uri.TryCreate(cfg["Sharing:PublicBaseUrl"],UriKind.Absolute,out var url) ||
            url.UserInfo!="" || url.Query!="" || url.Fragment!="" || url.AbsolutePath!="/") return null;
        return url.Scheme=="https" || (url.Scheme=="http" && url.IsLoopback && cfg.GetValue<bool>("Development:Simulation")) ? url : null;
    }

    public static void Map(WebApplication app, RouteGroupBuilder api)
    {
        var group = api.MapGroup("/customer/trips/{id:guid}/sharing").RequireAuthorization("Customer");
        group.MapPost("",async(Guid id, ClaimsPrincipal user, RideDb db, IConfiguration config) =>
        {
            await ServiceControls.Require(db,"Sharing");
            var url = BaseUrl(config) ?? throw new RuleError("Trip sharing requires a configured public link.",409);
            var trip = await db.Set<Trip>().SingleOrDefaultAsync(t=>t.Id==id && t.CustomerId==user.Id()) ?? throw new RuleError("Trip unavailable.",404);
            if (!Rules.Assigned(trip.State) || trip.RiderId==null) throw new RuleError("Sharing is available during an assigned trip.");
            var share = await db.Set<TripShare>().FindAsync(id);
            if (share==null) { share=new() {TripId=id}; db.Add(share); }
            var secret = RandomNumberGenerator.GetBytes(32);
            share.Digest=Convert.ToHexString(SHA256.HashData(secret));
            share.RiderId=trip.RiderId.Value;
            share.Until=DateTime.UtcNow.AddHours(2);
            return new { url=new Uri(url,"shared-trip.html#"+WebEncoders.Base64UrlEncode(secret)).AbsoluteUri, expires=share.Until };
        });
        group.MapPost("/stop",async(Guid id, ClaimsPrincipal user, RideDb db) =>
        {
            if (!await db.Set<Trip>().AnyAsync(t=>t.Id==id && t.CustomerId==user.Id())) throw new RuleError("Trip unavailable.",404);
            await db.Set<TripShare>().Where(s=>s.TripId==id).ExecuteDeleteAsync();
            return Results.NoContent();
        });
        app.MapPost("/shared-trip/status", async (SharedLink input, RideDb db) =>
        {
            if (input.Token is not { Length:43 } || input.Token.Any(c=>!(char.IsAsciiLetterOrDigit(c)||c=='-'||c=='_'))) return Results.NotFound();
            var digest = Convert.ToHexString(SHA256.HashData(WebEncoders.Base64UrlDecode(input.Token)));
            var now=DateTime.UtcNow;
            var trip=await (from s in db.Set<TripShare>() join t in db.Set<Trip>() on s.TripId equals t.Id
                where s.Digest==digest && s.Until>now && s.RiderId==t.RiderId && (t.State=="Assigned"||t.State=="Arrived"||t.State=="InProgress")
                select new { t.State, s.RiderId }).SingleOrDefaultAsync();
            if(trip==null)return Results.NotFound();
            var pos=await db.Set<Position>().SingleOrDefaultAsync(p=>p.RiderId==trip.RiderId && !p.Suspect && p.Observed>now.AddMinutes(-2));
            return Results.Ok(new {trip.State, location=pos==null?null:new {lat=Math.Round(pos.Lat,3),lng=Math.Round(pos.Lng,3),pos.Observed}});
        }).RequireRateLimiting("shared-location");
    }
}
