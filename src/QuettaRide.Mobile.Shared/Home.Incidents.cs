using System.Globalization;
using System.Text.Json.Nodes;

namespace QuettaRide.Mobile;

public partial class Home
{
    async Task TripIncidents(string id)
    {
        var data=await api.Call("trips/"+id+"/incidents");
        Start("incident",L("Trip safety report","سفر کی حفاظتی رپورٹ"));
        foreach(var report in data["reports"]!.AsArray().OfType<JsonNode>())
        {
            Card(Stat(L("Your report","آپ کی رپورٹ"),report.Str("status")),Caption(TripDate(report.Str("occurred"))));
            if(report.Str("insurerReference").Length>0)
                Card(Stat(L("Insurer reference","بیمہ کمپنی کا حوالہ"),report.Str("insurerReference")));
        }
        Section(L("Report an incident","واقعہ رپورٹ کریں"));
        var kinds=new[]{"Collision","SafetyConcern","ParcelLoss","ParcelDamage","Other"};
        var kind=new Picker {Title=L("Incident category","واقعے کی قسم")};
        foreach(var label in new[]{L("Collision","ٹکر"),L("Safety concern","حفاظتی مسئلہ"),L("Lost parcel","گم شدہ پارسل"),
            L("Damaged parcel","خراب پارسل"),L("Other incident","دیگر واقعہ")})kind.Items.Add(label);
        Body.Add(kind);
        var occurred=Field(L("Incident time in your time zone (YYYY-MM-DD HH:mm)","مقامی تاریخ اور وقت (YYYY-MM-DD HH:mm)"),
            DateTime.Now.ToString("yyyy-MM-dd HH:mm",CultureInfo.InvariantCulture));
        var summary=Field(L("Describe what happened","واقعے کی تفصیل لکھیں"));
        summary.MaxLength=1200;
        var policy=data["policy"];
        CheckBox? consent=null;
        Entry? expenses=null;
        if(policy!=null)
        {
            Section(L("Optional insurer review","اختیاری بیمہ کمپنی جائزہ"));
            Card(Stat(policy.Str("insurer"),policy.Str("policyReference")),Caption(policy.Str("disclosure")));
            Link(L("Read policy terms","پالیسی کی شرائط پڑھیں"),policy.Str("termsUrl"),async()=>{
                await Launcher.Default.OpenAsync(new Uri(policy.Str("termsUrl")));
            });
            Link(L("Call insurer","بیمہ کمپنی کو کال کریں"),policy.Str("claimsPhone"),()=>Dial(policy.Str("claimsPhone")));
            var consentText=L("I request insurer review and agree that support may share this report with the named insurer.",
                "میں بیمہ کمپنی سے جائزے کی درخواست کرتا ہوں اور رپورٹ اس کمپنی کو بھیجنے کی اجازت دیتا ہوں۔");
            consent=new CheckBox();
            SemanticProperties.SetDescription(consent,consentText);
            Body.Add(consent);
            Body.Add(Caption(consentText));
            expenses=Field(L("Reported expenses in PKR (optional)","اخراجات روپے میں (اختیاری)"),"",Keyboard.Numeric);
            expenses.IsEnabled=false;
            var amountField=expenses;
            consent.CheckedChanged+=(_,e)=>amountField.IsEnabled=e.Value;
        }
        var operation=Guid.NewGuid();
        Button(L("Send report to support","رپورٹ سپورٹ کو بھیجیں"),async()=>{
            if(kind.SelectedIndex<0 || string.IsNullOrWhiteSpace(summary.Text))
                throw new InvalidOperationException(L("Choose a category and describe the incident.","واقعے کی قسم اور تفصیل درج کریں۔"));
            if(!DateTime.TryParseExact(occurred.Text,"yyyy-MM-dd HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.AssumeLocal,out var when))
                throw new InvalidOperationException(L("Use the date and time format shown above.","اوپر دی گئی شکل میں تاریخ اور وقت درج کریں۔"));
            bool request=consent?.IsChecked==true;
            long? amount=null;
            if(request && !string.IsNullOrWhiteSpace(expenses?.Text))
            {
                if(!decimal.TryParse(expenses.Text,NumberStyles.AllowDecimalPoint,CultureInfo.CurrentCulture,out var rupees)
                    || rupees<0 || rupees>long.MaxValue/100m || decimal.Round(rupees,2)!=rupees)
                    throw new InvalidOperationException(L("Enter a valid expense amount.","اخراجات کی درست رقم درج کریں۔"));
                amount=(long)(rupees*100);
            }
            await api.Call("trips/"+id+"/incidents",new{operation,kind=kinds[kind.SelectedIndex],occurred=new DateTimeOffset(when),
                summary=summary.Text.Trim(),requestInsurerReview=request,consentToShare=request,expensesPaisa=amount,
                policyReference=request?policy.Str("policyReference"):null});
            await TripIncidents(id);
            Feedback(L("Support received your report.","سپورٹ کو آپ کی رپورٹ مل گئی ہے۔"));
        });
        Back(()=>Details(id));
    }
}
