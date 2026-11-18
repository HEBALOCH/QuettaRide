using System.Text.Json.Nodes;

namespace QuettaRide.Mobile;

public partial class Home
{
    async Task BonusProgress()
    {
        var details = await api.Call("partner/bonuses");
        Start("bonuses", L("Weekly ride bonus", "ہفتہ وار سفری بونس"));
        if (details["program"] is JsonNode program)
        {
            Card(Stat(L("Week starting Monday in Quetta", "کوئٹہ میں پیر سے شروع ہونے والا ہفتہ"), program.Str("week")),
                 Stat(L("Paid rides", "مکمل ادا شدہ سفر"), $"{program.Num("completed")} / {program.Num("requiredTrips")}"),
                 Stat(L("Reward", "انعام"), program.Money("rewardPaisa")));
            string status = program["posted"]?.GetValue<bool>() == true ? L("Credited to wallet", "والٹ میں جمع ہو گیا") :
                program.Num("completed") >= program.Num("requiredTrips") ? L("Qualified · awaiting finance credit", "اہل ہیں، فنانس سے ادائیگی باقی ہے") :
                L("Fully paid cash and wallet rides and rentals count this week.", "اس ہفتے مکمل نقد یا والٹ سے ادا شدہ سفر اور کرائے شمار ہوتے ہیں۔");
            Notice(status);
        }
        else Notice(L("No bonus offer has been published for this week.", "اس ہفتے کے لیے کوئی بونس شائع نہیں ہوا۔"));
        if (details["receipts"] is JsonArray receipts && receipts.Count > 0)
        {
            Section(L("Bonus credits", "وصول شدہ بونس"));
            foreach (var entry in receipts.OfType<JsonNode>())
                Card(Stat(entry.Str("reference"), entry.Money("amount")), Caption(TripDate(entry.Str("created"))));
        }
        Back();
    }
}
