using System.Text;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;

namespace QuettaRide;

public static partial class AdminEndpoints
{
    static void MapWallet(RouteGroupBuilder admin)
    {
        var finance = admin.MapGroup("/wallet").RequireAuthorization(policy => policy.RequireAssertion(c => StaffAccess.Has(c.User,"wallet")));
        finance.MapGet("", async (HttpContext ctx, IAntiforgery af, RideDb db, int? page) =>
        {
            int index = Math.Clamp(page ?? 0, 0, 10000);
            var rows = await (from entry in db.Set<WalletEntry>() join account in db.Set<Account>() on entry.AccountId equals account.Id
                where entry.Kind=="Deposit" || entry.Kind=="Withdrawal"
                orderby entry.State=="Pending" descending, entry.Created, entry.Id
                select new {entry, account.Name, account.Phone}).Skip(index*30).Take(31).ToListAsync();
            var html = new StringBuilder();
            var token = Token(ctx, af);
            foreach (var row in rows.Take(30))
            {
                var e = row.entry;
                var detail = $"<p>{E(row.Name)} · {E(row.Phone)} · {E(Time(e.Created))}</p><p>{E(e.State)} · {E(e.Reference)}</p>";
                if (e.State=="Pending")
                {
                    var url = "/admin/wallet/" + e.Id;
                    detail += Form(url,token, Hidden("decision","post") + Input("reference","Verified transfer reference", value:e.Reference,attributes:"maxlength=100"),"Confirm transfer");
                    detail += Form(url,token, Hidden("decision","reject") + Input("reason","Reason",attributes:"maxlength=160"),"Reject request");
                }
                else if (e.BankReference!=null) detail += $"<p>Verified transfer · {E(e.BankReference)}</p>";
                html.Append(Panel($"{e.Kind} · {Rules.Pkr(Math.Abs(e.Amount))}", detail));
            }
            if (rows.Count==0) html.Append(Empty("No transfers on this page","Customer deposits and withdrawal requests appear here."));
            if (index>0) html.Append($"<a href='/admin/wallet?page={index-1}'>Previous</a> ");
            if (rows.Count>30) html.Append($"<a href='/admin/wallet?page={index+1}'>Next</a>");
            return ConsolePage(ctx,"Wallet transfers","Verify the account holder, amount and bank reference against your records before confirming a deposit or a completed payout.",html.ToString());
        });
        finance.MapPost("/{id:guid}", async (Guid id, HttpContext ctx, RideDb db) =>
        {
            var entry = await db.Set<WalletEntry>().FindAsync(id) ?? throw new RuleError("Transfer unavailable.",404);
            if (entry.Kind is not ("Deposit" or "Withdrawal")) throw new RuleError("This entry is a trip payment.");
            var form = await ctx.Request.ReadFormAsync();
            string state = form["decision"].ToString() switch { "post" => "Posted", "reject" => "Rejected", _ => throw new RuleError("Unknown decision.",400) };
            var reason = state=="Rejected" ? Rules.Required(form["reason"],160) : Rules.Required(form["reference"],100).ToUpperInvariant();
            if (entry.State!="Pending")
            {
                if (entry.State!=state || state=="Posted" && entry.BankReference!=reason) throw new RuleError("This transfer has already been reviewed.");
                return Results.Redirect("/admin/wallet");
            }
            if (state=="Posted")
            {
                if (entry.Kind=="Deposit" && reason!=entry.Reference) throw new RuleError("The verified bank reference must match the submitted deposit.");
                if (await db.Set<WalletEntry>().AnyAsync(x=>x.BankReference==reason)) throw new RuleError("This transfer reference was already posted.");
                entry.BankReference = reason;
            }
            entry.State=state;
            Audit(db,ctx.User,$"Wallet {entry.Kind} {state}",entry.Id.ToString(),reason);
            return Results.Redirect("/admin/wallet");
        });
    }
}
