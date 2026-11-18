using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;

namespace QuettaRide;

public static partial class AdminEndpoints
{
    static void MapCompanies(RouteGroupBuilder admin)
    {
        var companies = admin.MapGroup("/companies").RequireAuthorization(policy => policy.RequireAssertion(c => StaffAccess.Has(c.User,"companies")));
        companies.MapGet("", async (HttpContext ctx, IAntiforgery af, RideDb db) =>
        {
            var rows = await db.Set<Company>().OrderBy(x => x.Name).ThenBy(x => x.Id).ToListAsync();
            var links = string.Concat(rows.Select(x => $"<li><a href='/admin/companies/{x.Id}'>{E(x.Name)}</a> · {(x.Approved ? "Approved" : "Paused")}</li>"));
            var body = Panel("Company accounts", rows.Count == 0 ? "<p>No company accounts yet.</p>" : $"<ul>{links}</ul>");
            body += Panel("Approve a company", Form("/admin/companies",Token(ctx,af),Input("name","Company name",attributes:"maxlength=160"),"Create approved account"));
            return ConsolePage(ctx,"Company billing","Manage employee access and monthly ride invoices.",body);
        });
        companies.MapPost("", async (HttpContext ctx, RideDb db) =>
        {
            var form = await ctx.Request.ReadFormAsync();
            var name = Rules.Required(form["name"],160);
            if (await db.Set<Company>().AnyAsync(x => x.Name == name)) throw new RuleError("A company already uses this name.");
            var company = new Company { Name = name, Approved = true };
            db.Add(company);
            Audit(db,ctx.User,"Approved company",company.Id.ToString(),company.Name);
            return Results.Redirect($"/admin/companies/{company.Id}");
        });
        companies.MapGet("/{id:guid}", async (Guid id,HttpContext ctx,IAntiforgery af,RideDb db) =>
        {
            var company = await FindCompany(db,id);
            var members = await (from member in db.Set<CompanyMember>() join person in db.Set<Account>() on member.CustomerId equals person.Id
                where member.CompanyId == id orderby person.Name,person.Id select new {person.Name,person.Phone,person.Id}).ToListAsync();
            var url = $"/admin/companies/{id}";
            var token = Token(ctx,af);
            var month = DateTime.UtcNow.AddHours(5).ToString("yyyy-MM",CultureInfo.InvariantCulture);
            var body = Panel("Monthly invoice",$"<form method=get action='{url}/invoice.csv' class=fields><label>Billing month in Quetta<input type=month name=month required value='{month}'></label><button>Download invoice CSV</button></form>");
            var people = members.Count == 0 ? "<p>No employees linked.</p>" : string.Concat(members.Select(x =>
                Form(url+"/remove",token,Hidden("customer",x.Id)+$"<span>{E(x.Name)} · {E(x.Phone)}</span>","Remove employee")));
            body += Panel("Employees",people+Form(url+"/members",token,Input("phone","Registered customer phone","tel"),"Link employee"));
            body += Panel("Billing access",Form(url+"/status",token,Hidden("approved",!company.Approved),company.Approved ? "Pause new bookings" : "Approve new bookings"));
            return ConsolePage(ctx,company.Name,company.Approved ? "Approved for company billing." : "Company billing is paused for new bookings.",body);
        });
        companies.MapPost("/{id:guid}/status", async (Guid id,HttpContext ctx,RideDb db) =>
        {
            var company = await FindCompany(db,id);
            var form = await ctx.Request.ReadFormAsync();
            if (!bool.TryParse(form["approved"],out var approved)) throw new RuleError("Choose a billing status.",400);
            company.Approved = approved;
            Audit(db,ctx.User,approved ? "Approved company" : "Paused company",id.ToString(),company.Name);
            return Results.Redirect($"/admin/companies/{id}");
        });
        companies.MapPost("/{id:guid}/members", async (Guid id,HttpContext ctx,RideDb db) =>
        {
            await FindCompany(db,id);
            var phone = Rules.Phone((await ctx.Request.ReadFormAsync())["phone"]);
            var person = await db.Set<Account>().SingleOrDefaultAsync(x=>x.Phone==phone && x.Role=="Customer" && x.Enabled)
                ?? throw new RuleError("No active customer has that phone number.",404);
            if (await db.Set<CompanyMember>().FindAsync(id,person.Id) == null)
            {
                db.Add(new CompanyMember { CompanyId=id, CustomerId=person.Id });
                Audit(db,ctx.User,"Linked company employee",id.ToString(),person.Id.ToString());
            }
            return Results.Redirect($"/admin/companies/{id}");
        });
        companies.MapPost("/{id:guid}/remove", async (Guid id,HttpContext ctx,RideDb db) =>
        {
            await FindCompany(db,id);
            if (!Guid.TryParse((await ctx.Request.ReadFormAsync())["customer"],out var person)) throw new RuleError("Choose an employee.",400);
            var member = await db.Set<CompanyMember>().FindAsync(id,person);
            if (member!=null)
            {
                db.Remove(member);
                Audit(db,ctx.User,"Removed company employee",id.ToString(),person.ToString());
            }
            return Results.Redirect($"/admin/companies/{id}");
        });
        companies.MapGet("/{id:guid}/invoice.csv", CompanyInvoice);
    }

    static async Task<Company> FindCompany(RideDb db,Guid id) =>
        await db.Set<Company>().FindAsync(id) ?? throw new RuleError("Company unavailable.",404);

    static async Task<IResult> CompanyInvoice(Guid id,string month,RideDb db)
    {
        var company = await FindCompany(db,id);
        if (!DateTime.TryParseExact(month+"-01","yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out var local) || local.Year is < 2000 or > 9998)
            throw new RuleError("Choose a valid invoice month.",400);
        var monthStart = DateTime.SpecifyKind(local.AddHours(-5),DateTimeKind.Utc);
        var until = DateTime.SpecifyKind(local.AddMonths(1).AddHours(-5),DateTimeKind.Utc);
        var rows = await (from charge in db.Set<CompanyCharge>() join trip in db.Set<Trip>() on charge.TripId equals trip.Id
            join employee in db.Set<Account>() on trip.CustomerId equals employee.Id
            where charge.CompanyId==id && charge.Created>=monthStart && charge.Created<until
            orderby charge.Created,charge.TripId select new { charge.TripId,trip.CustomerId,employee.Name,charge.Amount,charge.Created }).ToListAsync();
        var csv = new StringBuilder("CompanyId,TripId,EmployeeId,CompletedPKT,FarePKR,CompanyName,EmployeeName\r\n");
        foreach (var row in rows)
            csv.AppendLine(FormattableString.Invariant($"{id},{row.TripId},{row.CustomerId},{row.Created.AddHours(5):yyyy-MM-dd HH:mm:ss},{row.Amount/100m:0.00},{InvoiceText(company.Name)},{InvoiceText(row.Name)}"));
        csv.AppendLine(FormattableString.Invariant($"{id},,,Total,{rows.Sum(x=>x.Amount)/100m:0.00},{InvoiceText(company.Name)},"));
        return Results.File(Encoding.UTF8.GetBytes(csv.ToString()),"text/csv",$"invoice-{id}-{month}.csv");
    }

    static string InvoiceText(string value)
    {
        var clean = value.Trim();
        if (clean.Length > 0 && "=+-@".Contains(clean[0])) clean = "'" + clean;
        return "\"" + clean.Replace("\"", "\"\"") + "\"";
    }
}
