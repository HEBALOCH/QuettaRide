using System.Globalization;
using System.Text.Json.Nodes;

namespace QuettaRide.Mobile;

public partial class Home
{
    async Task WalletHome()
    {
        var wallet = await api.Call("wallet");
        Start("wallet", L("Wallet", "والیٹ"));
        Card(Stat(L("Available balance", "دستیاب رقم"), wallet.Money("available")),
             Stat(L("Posted balance", "تصدیق شدہ رقم"), wallet.Money("balance")));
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
        if (entries.Count == 0) Notice(L("No transactions yet.", "ابھی کوئی لین دین نہیں ہوا۔"));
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
