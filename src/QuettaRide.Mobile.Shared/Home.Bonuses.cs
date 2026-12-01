using System.Text.Json.Nodes;

namespace QuettaRide.Mobile;

public partial class Home
{
    async Task BonusProgress()
    {
        var details = await api.Call("partner/bonuses");
        Start("bonuses", L("Targets & bonuses", "ہفتہ وار سفری بونس"));
        if (details["program"] is JsonNode program)
        {
            Card(Stat(L("Week starting Monday in Quetta", "کوئٹہ میں پیر سے شروع ہونے والا ہفتہ"), program.Str("week")),
                 Stat(L("Paid rides", "مکمل ادا شدہ سفر"), $"{program.Num("completed")} / {program.Num("requiredTrips")}"),
                 Stat(L("Reward", "انعام"), program.Money("rewardPaisa")));
            var remaining = Math.Max(0,(int)(program.Num("requiredTrips")-program.Num("completed")));
            Body.Add(new ProgressBar { Progress = Math.Clamp(program.Num("completed")/Math.Max(1,program.Num("requiredTrips")),0,1) });
            if (remaining>0)
                Notice(L($"Paid rides remaining: {remaining}",$"باقی رائیڈز: {remaining}"));
            string status = program["posted"]?.GetValue<bool>() == true ? L("Credited to wallet", "والٹ میں جمع ہو گیا") :
                program.Num("completed") >= program.Num("requiredTrips") ? L("Qualified · awaiting finance credit", "اہل ہیں، فنانس سے ادائیگی باقی ہے") :
                L("Fully paid rides and rentals count this week.", "اس ہفتے مکمل نقد یا والٹ سے ادا شدہ سفر اور کرائے شمار ہوتے ہیں۔");
            Notice(status);
        }
        else Notice(L("No bonus offer has been published for this week.", "اس ہفتے کے لیے کوئی بونس شائع نہیں ہوا۔"));
        if (details["upcoming"] is JsonNode upcoming)
        {
            Section(L("Upcoming target","آنے والا ہدف"));
            Card(Stat(L("Week starting","ہفتے کا آغاز"),upcoming.Str("week")),
                 Stat(L("Paid rides required","مطلوبہ ادا شدہ رائیڈز"),upcoming.Num("requiredTrips").ToString()),
                 Stat(L("Reward","انعام"),upcoming.Money("rewardPaisa")));
        }
        if (details["receipts"] is JsonArray receipts && receipts.Count > 0)
        {
            Section(L("Bonus credits", "وصول شدہ بونس"));
            foreach (var entry in receipts.OfType<JsonNode>())
                Card(Stat(entry.Str("reference"), entry.Money("amount")), Caption(TripDate(entry.Str("created"))));
        }
        Back();
    }
}
