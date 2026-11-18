using System.Text.Json.Nodes;

namespace QuettaRide.Mobile;

public partial class Home
{
    JsonNode? companies;
    string? billingCompanyId;

    void BillingChoice(JsonNode? quote)
    {
        if (companies is not JsonArray options || options.Count == 0) return;
        var items = options.OfType<JsonNode>().ToList();
        var picker = new Picker { Title = L("Who pays the fare?", "کرایہ کون دے گا؟") };
        picker.Items.Add(L("Personal payment", "ذاتی ادائیگی"));
        foreach (var item in items) picker.Items.Add(item.Str("name"));
        picker.SelectedIndex = items.FindIndex(x => x.Str("id") == billingCompanyId) + 1;
        picker.SelectedIndexChanged += (_, _) =>
        {
            int index = picker.SelectedIndex - 1;
            billingCompanyId = index >= 0 && index < items.Count ? items[index].Str("id") : null;
        };
        Section(L("Payment", "ادائیگی"));
        if (quote.Str("serviceType") is "Parcel" or "Shop")
            Text(L("Company billing covers the delivery fare. Goods are billed separately.", "کمپنی صرف ڈیلیوری کا کرایہ ادا کرتی ہے۔ سامان کی ادائیگی الگ ہے۔"), 14);
        Body.Add(picker);
    }

    void CompanyReceipt(JsonNode? payment)
    {
        Card(Stat(L("Billed to company", "کمپنی کے کھاتے میں"), payment.Str("companyName")),
             Stat(L("Fare", "کرایہ"), payment.Money("amount")),
             Caption(L("No ride fare is due in cash.", "سفر کا کرایہ نقد ادا نہیں کرنا ہے۔")));
    }
}
