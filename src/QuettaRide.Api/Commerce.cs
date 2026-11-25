using Microsoft.EntityFrameworkCore;
using System.Text.Json;

namespace QuettaRide;

public sealed class CustomerRating { public Guid TripId {get;set;} public int Stars {get;set;} public string Comment {get;set;}=""; }
public sealed class PromoRule {
    public string Code {get;set;}="";
    public string Kind {get;set;}="Percentage";
    public int Value {get;set;}
    public long Minimum {get;set;}
    public long Cap {get;set;}
    public int Limit {get;set;}
    public int Used {get;set;}
    public bool Active {get;set;}
    public DateTime Ends {get;set;}
}
public sealed class CategoryFare {
    public string Vehicle {get;set;}="";
    public long Base {get;set;}
    public long Km {get;set;}
    public long Minute {get;set;}
    public long Minimum {get;set;}
    public long FuelKm {get;set;}
    public int PeakFrom {get;set;}
    public int PeakTo {get;set;}
    public int PeakPercent {get;set;}
    public bool Peak {get;set;}
    public int TaxBps {get;set;}
    public int CommissionBps {get;set;}
    public int Version {get;set;}
    public long Calculate(int metres,int seconds,DateTime utc) {
        int hour=utc.AddHours(5).Hour;
        bool peak=Peak && (PeakFrom<PeakTo ? hour>=PeakFrom && hour<PeakTo : hour>=PeakFrom || hour<PeakTo);
        decimal metered=Base+metres/1000m*(Km+FuelKm)+seconds/60m*Minute;
        return (long)decimal.Ceiling(Math.Max(Minimum,metered*(peak?PeakPercent:100)/100m)*(10000+TaxBps)/10000m);
    }
}
public sealed class RideTarget : Row {
    public string Period {get;set;}="Weekly";
    public string Metric {get;set;}="Rides";
    public long Threshold {get;set;}
    public long Reward {get;set;}
    public bool Automatic {get;set;}
    public DateTime Starts {get;set;}
}
public sealed class TargetAward {
    public string Operation {get;set;}="";
    public Guid RiderId {get;set;}
    public Guid TargetId {get;set;}
    public DateTime PeriodStart {get;set;}
    public bool Posted {get;set;}
}
public static class Commerce {
    public static void Configure(ModelBuilder m) {
        m.Entity<CustomerRating>().ToTable("CustomerRating").HasKey(x=>x.TripId);
        m.Entity<PromoRule>().ToTable("PromoRule").HasKey(x=>x.Code);
        m.Entity<CategoryFare>().ToTable("CategoryFare").HasKey(x=>x.Vehicle);
        m.Entity<RideTarget>().ToTable("RideTarget");
        m.Entity<TargetAward>().ToTable("TargetAward").HasKey(x=>x.Operation);
    }
    public static async Task UpgradeSqlite(RideDb db) {
        var ddl=db.Database.GenerateCreateScript();
        foreach(var table in new[]{"CustomerRating","PromoRule","CategoryFare","RideTarget","TargetAward"}) {
            var start=ddl.IndexOf($"CREATE TABLE \"{table}\"",StringComparison.Ordinal);
            var end=ddl.IndexOf(");",start,StringComparison.Ordinal)+2;
            await db.Database.ExecuteSqlRawAsync(ddl[start..end].Replace("CREATE TABLE","CREATE TABLE IF NOT EXISTS"));
        }
    }
    public static async Task Price(RideDb db,Quote q,EstimateRequest req,Policy policy,DateTime utc) {
        if(q.ServiceType!="Ride") return;
        var rate=await db.Set<CategoryFare>().FindAsync(q.VehicleType);
        var basis=FareBasis.Read(q)!;
        if(rate!=null){
            q.Fare=rate.Calculate(q.Metres,q.Seconds,utc);
            basis=new(rate.Base,rate.Km+rate.FuelKm,rate.Minute,rate.Minimum,1,10000,q.Fare,q.Fare,CategoryCommissionBps:rate.CommissionBps,OfferFloor:rate.Calculate(0,0,utc)>q.Fare?q.Fare:rate.Minimum);
        }
        if(!string.IsNullOrWhiteSpace(req.PromoCode)){
            var code=req.PromoCode.Trim().ToUpperInvariant();
            var promo=await db.Set<PromoRule>().FindAsync(code);
            if(promo==null || !promo.Active || utc>=promo.Ends || promo.Used>=promo.Limit || q.Fare<promo.Minimum)
                throw new RuleError("This promo is unavailable for this fare.",400);
            var discount=promo.Kind=="Fixed"?promo.Value:(long)decimal.Floor(q.Fare* (decimal)promo.Value/10000);
            if(promo.Kind=="Percentage" && promo.Cap>0)discount=Math.Min(discount,promo.Cap);
            discount=Math.Min(discount,Math.Max(0,q.Fare-1));
            basis=basis with {Promo=code,DiscountPaisa=discount,BeforeDiscountPaisa=q.Fare,OfferFloor=Math.Max(1,basis.MinimumOfferPaisa-discount)};
            q.Fare-=discount;
        }
        if(q.Fare>FareBasis.MaximumCash)throw new RuleError("Fare exceeds the supported booking amount.",422);
        q.Commission=Rules.Commission(q.Fare,basis.CategoryCommissionBps??policy.CommissionBps);
        q.FareBasisJson=JsonSerializer.Serialize(basis);
    }
    public static async Task Redeem(RideDb db,Quote quote) {
        if(FareBasis.Read(quote)?.Promo is not string code)return;
        if(await db.Set<PromoRule>().Where(x=>x.Code==code && x.Active && x.Used<x.Limit && x.Ends>DateTime.UtcNow)
            .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.Used,x=>x.Used+1))!=1)throw new RuleError("Promo expired or fully used. Request a new estimate.");
    }
    public static DateTime PeriodStart(RideTarget target, DateTime utc) {
        var day=utc.AddHours(5).Date;
        return target.Period switch {
            "Monthly"=>DateTime.SpecifyKind(new DateTime(day.Year,day.Month,1).AddHours(-5),DateTimeKind.Utc),
            "Weekly"=>PartnerBonuses.WeekStart(utc), _=>day.AddHours(-5)
        };
    }
    public static async Task<long> Progress(RideDb db,RideTarget target,Guid rider,DateTime utc,Guid? exclude=null) {
        var start=PeriodStart(target,utc);
        var end=target.Period=="Monthly"?start.AddHours(5).AddMonths(1).AddHours(-5):start.AddDays(target.Period=="Weekly"?7:1);
        var rows=from t in db.Set<Trip>() join q in db.Set<Quote>() on t.QuoteId equals q.Id
            where t.RiderId==rider && t.State=="Completed" && t.Completed>=start && t.Completed<end && t.Completed>=target.Starts && (exclude==null||t.Id!=exclude) && q.ServiceType=="Ride" select q.Fare;
        return target.Metric=="Rides"?await rows.LongCountAsync():await rows.SumAsync();
    }
    public static async Task Earn(RideDb db,Trip t) {
        var quote=(await db.Set<Quote>().FindAsync(t.QuoteId))!;
        if(quote.ServiceType!="Ride" || t.RiderId is not Guid rider)return;
        var utc=t.Completed!.Value;
        foreach(var target in await db.Set<RideTarget>().Where(x=>x.Starts<=utc).ToListAsync()){
            var start=PeriodStart(target,utc);
            var op=$"target:{target.Id:N}:{rider:N}:{start:yyyyMMdd}";
            if(await db.Set<TargetAward>().FindAsync(op)!=null)continue;
            if(await Progress(db,target,rider,utc,t.Id)+(target.Metric=="Rides"?1:quote.Fare)<target.Threshold)continue;
            var award=new TargetAward{Operation=op,TargetId=target.Id,RiderId=rider,PeriodStart=start};
            db.Add(award);
            if(target.Automatic)Post(db,award,target);
        }
    }
    public static void Post(RideDb db,TargetAward award,RideTarget target){
        if(award.Posted)return;
        db.Add(new WalletEntry{AccountId=award.RiderId,Amount=target.Reward,Kind="Bonus",State="Posted",Operation=award.Operation,Reference=target.Period+" "+target.Metric+" target"});
        award.Posted=true;
    }
}
