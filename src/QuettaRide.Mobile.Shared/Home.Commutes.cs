using System.Globalization;
using System.Text.Json.Nodes;

namespace QuettaRide.Mobile;

public partial class Home
{
    int commutePage;
    JsonNode? manifestDeparture;

    string CommuteDate(JsonNode row)
    {
        var instant=DateTimeOffset.Parse(row.Str("startUtc"),CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal);
        return instant.ToOffset(TimeSpan.FromHours(5)).ToString("ddd d MMM, HH:mm",
            CultureInfo.GetCultureInfo(ur?"ur-PK":"en-PK"));
    }

    async Task CommuteHome(int page=0)
    {
        var role=Partner?"partner":"customer";
        var rows=(await api.Call(role+"/commutes?page="+page)).AsArray();
        if(page>0&&rows.Count==0){Feedback(L("You've reached the last departure.","تمام روانگیاں دکھا دی گئی ہیں۔"));return;}
        commutePage=page;
        Start("commutes",L("Scheduled commutes","مقررہ سفر"));
        Notice(Partner?L("Your assigned routes. Departure times are shown in Quetta time.","آپ کے مقررہ راستے۔ تمام اوقات کوئٹہ کے مقامی وقت کے مطابق ہیں۔"):
            L("Reserve one departure or the remaining dates on a route. Times are shown in Quetta time.","ایک روانگی یا اسی راستے کی باقی تاریخوں پر نشست محفوظ کریں۔ تمام اوقات کوئٹہ کے مقامی وقت کے مطابق ہیں۔"));
        if(rows.Count==0)Notice(Partner?L("You have no upcoming departures.","آپ کا کوئی آئندہ مقررہ سفر نہیں ہے۔"):
            L("No upcoming departures are available to your account.","آپ کے اکاؤنٹ کے لیے کوئی آئندہ روانگی دستیاب نہیں ہے۔"));
        foreach(var row in rows.OfType<JsonNode>())
        {
            Section(CommuteDate(row));
            var state=row.Str("state");
            var reserved=row["reserved"]?.GetValue<bool>()==true;
            var info=new List<View>{
                Stat(L("Pickup","روانگی"),row.Str("pickup")),Stat(L("Drop-off","منزل"),row.Str("destination")),
                Stat(L("Seats available","دستیاب نشستیں"),row.Num("available")+" / "+row.Num("capacity")),
                Stat(L("Fare per seat, per departure","فی نشست فی سفر کرایہ"),row.Money("seatFarePaisa"))};
            if(row.Num("seatFarePaisa")>0)info.Add(Caption(L("Pay the driver in cash for this departure.","اس سفر کی رقم ڈرائیور کو نقد ادا کریں۔")));
            if(!Partner)info.Add(Stat(L("Driver","ڈرائیور"),row.Str("driver")));
            if(row["companyOnly"]?.GetValue<bool>()==true)info.Add(Caption(L("Company members only","صرف ادارے کے ارکان")));
            if(state=="Cancelled")info.Add(Caption(L("Departure cancelled","روانگی منسوخ")));
            else if(state=="Driver unavailable")info.Add(Caption(L("Driver unavailable · reservations paused","ڈرائیور دستیاب نہیں، نئی بکنگ بند ہے")));
            else if(!Partner&&reserved)info.Add(Caption(L("Your seat is reserved","آپ کی نشست محفوظ ہے")));
            Card(info.ToArray());
            if(state=="Driver unavailable"&&!Partner&&reserved&&DateTimeOffset.Parse(row.Str("startUtc"))>DateTimeOffset.UtcNow)
                Button(L("Cancel reservation","نشست منسوخ کریں"),()=>ChooseCommute(row,true),true);
            if(state!="Scheduled")continue;
            if(Partner)
                Link(L("Passenger manifest","مسافروں کی فہرست"),L("View reserved seats","محفوظ نشستیں دیکھیں"),()=>CommuteManifest(row));
            else if(DateTimeOffset.Parse(row.Str("startUtc"))>DateTimeOffset.UtcNow)
            {
                if(reserved)Button(L("Manage reservation","نشست کی بکنگ تبدیل کریں"),()=>ChooseCommute(row,true),true);
                else if(row.Num("available")>0)Button(L("Reserve seats","نشست محفوظ کریں"),()=>ChooseCommute(row,false));
            }
        }
        if(page>0)Button(L("Earlier departures","پہلے کی روانگیاں"),()=>CommuteHome(page-1),true);
        if(rows.Count==30)Button(L("Later departures","بعد کی روانگیاں"),()=>CommuteHome(page+1),true);
        Back();
    }

    async Task ChooseCommute(JsonNode row,bool reserved)
    {
        var one=L("This departure","صرف یہ روانگی");
        var series=L("This and later departures","یہ اور اس کے بعد کی تمام روانگیاں");
        var action=await DisplayActionSheetAsync(reserved?L("Cancel reserved seats","محفوظ نشستیں منسوخ کریں"):L("Reserve a seat","نشست محفوظ کریں"),
            L("Back","واپس"),null,one,series);
        if(action!=one&&action!=series)return;
        var route=row.Str("pickup")+" → "+row.Str("destination");
        if(!await DisplayAlertAsync(reserved?L("Cancel reservation?","نشست منسوخ کریں؟"):L("Confirm reservation?","نشست کی تصدیق کریں؟"),
           route+"\n"+CommuteDate(row)+"\n"+action+"\n"+row.Money("seatFarePaisa")+L(" per departure"," فی سفر"),
           L("Confirm","تصدیق"),L("Back","واپس")))return;
        await api.Call("customer/commutes/"+row.Str("id")+(reserved?"/cancel":"/reserve"),new{series=action==series});
        RideAudio.Play(reserved ? RideCue.Cancel : RideCue.Confirm);
        await CommuteHome(commutePage);
        Feedback(reserved?L("Reservation cancelled","نشست منسوخ کر دی گئی"):L("Seat reserved","نشست محفوظ کر دی گئی"));
    }

    async Task CommuteManifest(JsonNode row)
    {
        var names=(await api.Call("partner/commutes/"+row.Str("id")+"/manifest")).AsArray();
        manifestDeparture=row;
        Start("commutemanifest",L("Passenger manifest","مسافروں کی فہرست"));
        Card(Stat(CommuteDate(row),row.Str("pickup")+" → "+row.Str("destination")));
        if(names.Count==0)Notice(L("No seats are reserved yet.","ابھی کوئی نشست محفوظ نہیں ہے۔"));
        foreach(var name in names)Body.Add(Caption(name?.ToString()??""));
        Back(()=>CommuteHome(commutePage));
    }
}
