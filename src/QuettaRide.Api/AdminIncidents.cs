using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace QuettaRide;

public static partial class AdminEndpoints
{
    static void MapIncidents(RouteGroupBuilder admin)
    {
        admin.MapPost("/incidents/{id:guid}/reference",async(Guid id,HttpContext ctx,RideDb db)=>{
            if(!StaffAccess.Has(ctx.User,"support"))return Results.Forbid();
            var detail=await db.Set<IncidentDetail>().FindAsync(id);
            if(detail?.PolicyJson==null)throw new RuleError("No insurer review was requested for this case.",404);
            var form=await ctx.Request.ReadFormAsync();
            var reference=Rules.Required(form["reference"],120);
            if(detail.InsurerReference!=null && detail.InsurerReference!=reference)
                throw new RuleError("An insurer reference already exists for this case.");
            if(detail.InsurerReference==null)
            {
                detail.InsurerReference=reference;
                var ticket=(await db.Set<Ticket>().FindAsync(id))!;
                ticket.AssignedTo=ctx.User.Identity!.Name!;
                var insurer=JsonSerializer.Deserialize<ClaimContact>(detail.PolicyJson)!.Insurer;
                db.Add(new TicketNote{TicketId=id,Actor=ticket.AssignedTo,Message=$"{insurer} case reference: {reference}",Created=DateTime.UtcNow});
                Audit(db,ctx.User,"Recorded insurer reference",id.ToString(),"Insurer reference received");
            }
            return Results.Redirect("/admin/support");
        });
    }

    static string IncidentReview(IncidentDetail detail,string token)
    {
        string facts=Fact("Incident",detail.Kind)+Fact("Occurred (Quetta time)",Time(detail.Occurred));
        if(detail.PolicyJson==null)return "<dl class=facts>"+facts+"</dl>";
        var p=JsonSerializer.Deserialize<ClaimContact>(detail.PolicyJson)!;
        facts+=Fact("Insurer review","Reporter consented")+Fact("Insurer",p.Insurer)+Fact("Policy",p.PolicyReference)
            +Fact("Claims phone",p.ClaimsPhone)+Fact("Policy disclosure",p.Disclosure);
        if(detail.ExpensesPaisa is long expense)facts+=Fact("Expenses reported",Rules.Pkr(expense));
        if(detail.InsurerReference!=null)facts+=Fact("Insurer case reference",detail.InsurerReference);
        var body="<dl class=facts>"+facts+"</dl><p><a href='"+E(p.TermsUrl)+"' rel='noreferrer'>Policy terms</a></p>";
        if(detail.InsurerReference==null)
            body+=Form($"/admin/incidents/{detail.TicketId}/reference",token,Input("reference","Reference issued by insurer",attributes:"maxlength=120"),"Record insurer reference");
        return body;
    }
}
