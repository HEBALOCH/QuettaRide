using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;

namespace QuettaRide;

public static partial class AdminEndpoints
{
    static void MapBonuses(RouteGroupBuilder admin)
    {
        var group = admin.MapGroup("/bonuses").RequireAuthorization(policy => policy.RequireAssertion(c => StaffAccess.Has(c.User,"bonuses")));
        group.MapGet("", async (HttpContext ctx,IAntiforgery af,RideDb db) =>
        {
            var current = PartnerBonuses.WeekStart(DateTime.UtcNow);
            string monday = current.AddHours(5).ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
            var programs = await db.Set<BonusProgram>().OrderByDescending(x=>x.WeekStartUtc).ToListAsync();
            var token = Token(ctx,af);
            var fields = Input("week","Monday in Quetta","date",monday,$"min='{monday}'")+
                Input("threshold","Paid rides required","number",attributes:"min=1 max=10000")+
                Input("reward","Bonus per qualifying partner (PKR)","number",attributes:"min=0.01 max=100000 step=0.01");
            var body = Panel("Publish weekly terms","<p>Each qualifying partner earns one wallet credit. Admin can update the current or a future week until the first bonus is credited. Fully paid rides and rentals count.</p>"+
                Form("/admin/bonuses",token,fields,"Publish bonus"));
            body += Panel("Published weeks",programs.Count==0 ? "<p>No bonus programs published.</p>" : "<ul>"+string.Concat(programs.Select(p=>
                $"<li><a href='/admin/bonuses/{p.Id}'>Week of {PartnerBonuses.Monday(p)}</a> · {p.RequiredTrips} paid rides · {Rules.Pkr(p.RewardPaisa)}</li>"))+"</ul>");
            return ConsolePage(ctx,"Partner bonuses","Publish a weekly offer and credit qualifying partners.",body);
        });
        group.MapPost("",async (HttpContext ctx,RideDb db) =>
        {
            var f=await ctx.Request.ReadFormAsync();
            await ServiceControls.Require(db,"Bonus");
            if (!DateTime.TryParseExact(f["week"],"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out var local) ||
                local.DayOfWeek!=DayOfWeek.Monday || local.Year is <2000 or >9998)
                throw new RuleError("Choose a Monday in Quetta.",400);
            var start = DateTime.SpecifyKind(local.AddHours(-5),DateTimeKind.Utc);
            if(start<PartnerBonuses.WeekStart(DateTime.UtcNow)) throw new RuleError("Choose this week or a future week.",400);
            if(!int.TryParse(f["threshold"],out var threshold) || threshold is <1 or >10000 ||
                !decimal.TryParse(f["reward"],NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var reward) ||
                reward<=0 || reward>100000 || decimal.Round(reward,2)!=reward) throw new RuleError("Enter a valid threshold and PKR reward.",400);
            if(await db.Set<BonusProgram>().AnyAsync(x=>x.WeekStartUtc==start)) throw new RuleError("This week already has published terms.");
            var program=new BonusProgram { WeekStartUtc=start,RequiredTrips=threshold,RewardPaisa=(long)(reward*100) };
            db.Add(program);
            Audit(db,ctx.User,"Published partner bonus",program.Id.ToString(),$"{threshold} paid rides; {Rules.Pkr(program.RewardPaisa)}");
            return Results.Redirect($"/admin/bonuses/{program.Id}");
        });
        group.MapGet("/{id:guid}", async (Guid id,HttpContext ctx,IAntiforgery af,RideDb db) =>
        {
            var program=await db.Set<BonusProgram>().FindAsync(id)??throw new RuleError("Bonus program unavailable.",404);
            var scores=await PartnerBonuses.PaidTrips(db,program).GroupBy(t=>t.RiderId!.Value)
                .Select(g=>new{Partner=g.Key,Count=g.Count()}).ToDictionaryAsync(s=>s.Partner,s=>s.Count);
            string prefix=$"bonus:{program.Id:N}:";
            var posted=(await db.Set<WalletEntry>().Where(w=>w.Kind=="Bonus" && w.State=="Posted" && w.Operation.StartsWith(prefix))
                .Select(w=>w.AccountId).ToListAsync()).ToHashSet();
            var partnerIds=scores.Keys.Union(posted).ToList();
            var people=await db.Set<Account>().Where(a=>partnerIds.Contains(a.Id)).Select(a=>new{a.Id,a.Name}).ToListAsync();
            var token=Token(ctx,af);
            var rows=new StringBuilder();
            foreach(var person in people.OrderByDescending(p=>scores.GetValueOrDefault(p.Id)).ThenBy(p=>p.Name).ThenBy(p=>p.Id))
            {
                var count=scores.GetValueOrDefault(person.Id);
                var action=posted.Contains(person.Id)?"Wallet credit posted":count<program.RequiredTrips?"In progress":
                    Form($"/admin/bonuses/{id}/post",token,Hidden("partner",person.Id),"Post wallet bonus");
                rows.Append($"<tr><td>{E(person.Name)}</td><td>{count}</td><td>{action}</td></tr>");
            }
            var body=Panel("Partner progress",rows.Length==0?"<p>No qualifying rides recorded.</p>":
                "<div class=table-wrap><table><thead><tr><th>Partner</th><th>Paid rides</th><th>Wallet credit</th></tr></thead><tbody>"+rows+"</tbody></table></div>");
            if (program.WeekStartUtc >= PartnerBonuses.WeekStart(DateTime.UtcNow) && posted.Count == 0)
                body = Panel("Adjust target and bonus", Form($"/admin/bonuses/{id}/edit",token,
                    Input("threshold","Paid rides required","number",program.RequiredTrips.ToString(CultureInfo.InvariantCulture),"min=1 max=10000 required")+
                    Input("reward","Bonus per qualifying rider (PKR)","number",(program.RewardPaisa/100m).ToString(CultureInfo.InvariantCulture),"min=0.01 max=100000 step=0.01 required"),
                    "Save target and bonus"))+body;
            return ConsolePage(ctx,"Week of "+PartnerBonuses.Monday(program),$"{program.RequiredTrips} fully paid rides earn {Rules.Pkr(program.RewardPaisa)} per partner.",body);
        });
        group.MapPost("/{id:guid}/edit", async (Guid id,HttpContext ctx,RideDb db) =>
        {
            var program=await db.Set<BonusProgram>().FindAsync(id)??throw new RuleError("Bonus program unavailable.",404);
            string prefix=$"bonus:{id:N}:";
            if (program.WeekStartUtc < PartnerBonuses.WeekStart(DateTime.UtcNow) ||
                await db.Set<WalletEntry>().AnyAsync(w=>w.Kind=="Bonus" && w.State=="Posted" && w.Operation.StartsWith(prefix)))
                throw new RuleError("Bonus terms are locked after the first credit or the end of the week.");
            var form=await ctx.Request.ReadFormAsync();
            if (!int.TryParse(form["threshold"],out var target) || target is <1 or >10000 ||
                !decimal.TryParse(form["reward"],NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var reward) ||
                reward is <=0 or >100000 || decimal.Round(reward,2)!=reward)
                throw new RuleError("Enter a valid paid-ride target and PKR reward.",400);
            string previous=$"{program.RequiredTrips} rides / {Rules.Pkr(program.RewardPaisa)}";
            program.RequiredTrips=target;
            program.RewardPaisa=(long)(reward*100);
            Audit(db,ctx.User,"Updated partner bonus",id.ToString(),$"{previous} → {target} rides / {Rules.Pkr(program.RewardPaisa)}");
            return Results.Redirect($"/admin/bonuses/{id}");
        });
        group.MapPost("/{id:guid}/post",async (Guid id,HttpContext ctx,RideDb db) =>
        {
            var program=await db.Set<BonusProgram>().FindAsync(id)??throw new RuleError("Bonus program unavailable.",404);
            if(!Guid.TryParse((await ctx.Request.ReadFormAsync())["partner"],out var partner))throw new RuleError("Choose a partner.",400);
            if(await PartnerBonuses.Post(db,program,partner))
                Audit(db,ctx.User,"Posted partner bonus",partner.ToString(),program.Id.ToString());
            return Results.Redirect($"/admin/bonuses/{id}");
        });
    }
}
