using System.Globalization;
using System.Text.Json.Nodes;

namespace QuettaRide.Mobile;

public partial class Home
{
    async Task WalletHome()
    {
        var wallet = await api.Call("wallet");
        Start("wallet", L("Wallet", "والیٹ"));
        var balance = new VerticalStackLayout { Spacing = 4, Padding = new Thickness(4, 8) };
        var title = Copy(L("Balance", "بیلنس"), 14);
        title.TextColor = Colors.White;
        title.HorizontalTextAlignment = TextAlignment.Center;
        var amount = Copy("Rs. " + (wallet.Num("available") / 100.0).ToString("0.##"), 28, true);
        amount.TextColor = Colors.White;
        amount.HorizontalTextAlignment = TextAlignment.Center;
        balance.Add(title);
        balance.Add(amount);
        Body.Add(new Border
        {
            Content = balance, BackgroundColor = C("#16A34A"), StrokeThickness = 0, Padding = 12,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 16 }
        });
        Card(Stat(L("Posted balance", "تصدیق شدہ رقم"), wallet.Money("balance")));
        if (!Partner)
            Body.Add(Caption(L("Complaint credits and money you add stay in this balance. On a finished ride, tap Use my credits.",
                "شکایت کا کریڈٹ اور جمع رقم یہیں رہتی ہے۔ سفر مکمل ہونے پر میرے کریڈٹ استعمال کریں۔")));
        var instructions = wallet.Str("depositInstructions");
        if (instructions.Length > 0)
        {
            Section(L("Add money", "رقم شامل کریں"));
            Notice(instructions);
            WalletRequestForm(false);
        }
        if (wallet.Num("available") > 0)
        {
            Section(L("Request a payout", "رقم نکلوانے کی درخواست"));
            Notice(L("Finance will verify your payout details before recording the transfer.", "فنانس ٹیم منتقلی درج کرنے سے پہلے آپ کی تفصیلات کی تصدیق کرے گی۔"));
            WalletRequestForm(true);
        }
        Section(L("Wallet activity", "والیٹ کا ریکارڈ"));
        var entries = wallet["history"]!.AsArray();
        if (entries.Count == 0)
        {
            var empty = new Image { Source = "vehicle_bike", HeightRequest = 72, Opacity = 0.45, HorizontalOptions = LayoutOptions.Center };
            Body.Add(empty);
            Notice(L("No wallet bookings yet.", "والیٹ پر ابھی کوئی بکنگ نہیں۔"));
        }
        foreach (var entry in entries.OfType<JsonNode>())
        {
            string type = entry.Str("kind") switch {
                "Deposit" => L("Deposit", "جمع رقم"), "Withdrawal" => L("Payout", "ادائیگی"),
                "Fare" => L("Trip fare", "کرایہ"), "Bonus" => L("Bonus", "بونس"), _ => L("Trip earnings", "سفر کی آمدنی") };
            string state = entry.Str("state") switch {
                "Pending" => L("Awaiting review", "تصدیق کا انتظار"), "Posted" => L("Posted", "تصدیق شدہ"), _ => L("Rejected", "مسترد") };
            Card(Stat(type, entry.Money("amount")), Caption(state + " · " + TripDate(entry.Str("created"))));
        }
        Back(Account);
    }

    void WalletRequestForm(bool withdraw,string channel="")
    {
        var amount = Field(L("Amount in PKR", "رقم روپے میں"), keyboard: Keyboard.Numeric);
        var reference = withdraw ? null : Field(L("Transfer reference including bank or provider", "بینک یا سروس سمیت منتقلی کا حوالہ"));
        string operation = Guid.NewGuid().ToString();
        Button(withdraw ? L("Request payout", "رقم نکلوانے کی درخواست دیں") : L("Submit deposit for review", "جمع رقم تصدیق کے لیے بھیجیں"), async () =>
        {
            if (!decimal.TryParse(amount.Text, NumberStyles.AllowDecimalPoint, CultureInfo.CurrentCulture, out var rupees) ||
                rupees is <= 0 or > 100_000 || decimal.Round(rupees,2)!=rupees)
            {
                Feedback(L("Enter a positive amount up to PKR 100,000, with up to two decimals.", "ایک لاکھ روپے تک مثبت رقم درج کریں۔"),true);
                return;
            }
            if (!withdraw && string.IsNullOrWhiteSpace(reference!.Text))
            {
                Feedback(L("Enter the transfer reference.", "منتقلی کا حوالہ درج کریں۔"),true);
                return;
            }
            await api.Call(withdraw ? "wallet/withdraw" : "wallet/deposit", new { amount=(long)(rupees*100), operation, reference=withdraw?null:(channel.Length>0?channel+" · ":"")+reference?.Text });
            await WalletHome();
        }, secondary:true);
    }
}
