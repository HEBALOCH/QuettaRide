using System.Text;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;

namespace QuettaRide;

public static partial class AdminEndpoints
{
    static void MapInstalments(RouteGroupBuilder admin)
    {
        var finance = admin.MapGroup("/instalments").RequireAuthorization(policy => policy.RequireAssertion(c => StaffAccess.Has(c.User,"instalments")));
        finance.MapGet("", async (HttpContext ctx, IAntiforgery af, RideDb db, int? page) =>
        {
            int index = Math.Clamp(page ?? 0, 0, 10000);
            var rows = await db.Set<InstalmentApplication>().OrderByDescending(x => x.ConsentedAt).ThenBy(x => x.Id)
                .Skip(index * 30).Take(31).ToListAsync();
            var body = new StringBuilder();
            string token = Token(ctx, af);
            foreach (var row in rows.Take(30))
            {
                body.Append($"<article class='panel'><div class='record-head'><h2>{E(row.Store)}</h2>{Badge(row.Status)}</div><dl class='facts'>");
                body.Append(Fact("Referral", row.Id.ToString()) + Fact("Provider", row.Provider) + Fact("Goods subtotal", Rules.Pkr(row.GoodsPaisa)) +
                    Fact("Consent (Quetta time)", Time(row.ConsentedAt)) + "</dl><details><summary>Accepted terms</summary><p>" + E(row.AcceptedTerms) + "</p></details>");
                if (row.Status == "Awaiting provider")
                {
                    var fields = Select("decision", "Provider decision", ["Choose a decision", "Provider approved", "Provider declined"]) +
                        Input("reference", "Provider decision reference", attributes: "required maxlength=80");
                    body.Append(Form("/admin/instalments/" + row.Id, token, fields, "Record provider decision"));
                }
                else body.Append("<p>" + E(row.DecisionReference) + " · " + E(Time(row.ReviewedAt!.Value)) + "</p>");
                body.Append("</article>");
            }
            if (rows.Count == 0) body.Append(Empty("No applications", "Customer referrals appear here after consent."));
            body.Append(Pager(index, rows.Count > 30, ""));
            return ConsolePage(ctx, "Instalment referrals", "Record a decision after receiving confirmation from the provider.", body.ToString());
        });
        finance.MapPost("/{id:guid}", async (Guid id, HttpContext ctx, RideDb db) =>
        {
            var record = await db.Set<InstalmentApplication>().FindAsync(id) ?? throw new RuleError("Application unavailable.", 404);
            var form = await ctx.Request.ReadFormAsync();
            var decision = form["decision"].ToString();
            if (decision is not ("Provider approved" or "Provider declined"))
                throw new RuleError("Choose the decision confirmed by the provider.", 400);
            var reference = Rules.Required(form["reference"], 80);
            if (!reference.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '/' or '_' or '.'))
                throw new RuleError("Enter the provider reference using letters, numbers, dashes, underscores, slashes or periods.", 400);
            if (record.Status == decision && record.DecisionReference == reference) return Results.Redirect("/admin/instalments");
            if (record.Status != "Awaiting provider") throw new RuleError("A decision was already recorded.");
            record.Status = decision;
            record.DecisionReference = reference;
            record.ReviewedAt = DateTime.UtcNow;
            Audit(db, ctx.User, "Recorded instalment decision", id.ToString(), decision + " · " + reference);
            return Results.Redirect("/admin/instalments");
        });
    }
}