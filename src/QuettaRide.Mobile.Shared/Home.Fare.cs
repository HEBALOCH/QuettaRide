using System.Text.Json.Nodes;

namespace QuettaRide.Mobile;

public partial class Home
{
    void FareDetails(JsonNode? quote)
    {
        if (quote == null || quote.Str("serviceType") != "Ride") return;
        string fare = quote.Money("fare");
        if (quote["fareDetails"] is not JsonNode basis)
        {
            Card(Stat(L("Agreed fare", "طے شدہ کرایہ"), fare));
            return;
        }
        string km = (quote.Num("metres") / 1000).ToString("0.##");
        string min = (quote.Num("seconds") / 60).ToString("0.#");
        var summary = new List<View> {
            Stat(L("Fixed trip fare", "سفر کا طے شدہ کرایہ"), fare),
            Caption(L("Base", "بنیادی کرایہ") + " " + basis.Money("basePaisa") + " · " + km + " km × " + basis.Money("perKmPaisa"))
        };
        if (basis.Num("perMinutePaisa")>0)
            summary.Add(Caption(min + " min × " + basis.Money("perMinutePaisa")));
        summary.Add(Caption(L("Minimum", "کم از کم") + " " + basis.Money("minimumPaisa") + " · " +
            L("Round up to", "راؤنڈنگ") + " " + basis.Money("roundingPaisa")));
        if (basis.Num("vehicleMultiplierBps")!=10000)
            summary.Add(Caption(L("Vehicle rate", "گاڑی کی شرح") + " × " + (basis.Num("vehicleMultiplierBps") / 10000).ToString("0.##")));
        var discount = (basis.Num("beforeDiscountPaisa")-quote.Num("fare"))/100;
        if (discount>0) summary.Add(Caption(L("Discount", "رعایت") + " · PKR " + discount.ToString("0.##")));
        Card(summary.ToArray());
    }
}
