using System.Globalization;
using System.Text.Json.Nodes;

namespace QuettaRide.Mobile;

public partial class Home
{
    string parcelName = "", parcelPhone = "", parcelDescription = "", parcelCod = "0";
    string deliveryTrip = "", deliveryCode = "", goodsReceived = "";

    void ParcelFields(Layout? host = null)
    {
        void Add(View view) => (host ?? Body).Add(view);
        var heading = Copy(L("Parcel & recipient", "پارسل اور وصول کنندہ"), 18, true);
        heading.Margin = new Thickness(0, 8, 0, 0);
        Add(heading);
        var name = Field(L("Recipient name", "وصول کنندہ کا نام"), parcelName, null, host);
        name.MaxLength = 80;
        name.TextChanged += (_, e) => parcelName = e.NewTextValue ?? "";
        var phone = Field(L("Recipient mobile number", "وصول کنندہ کا موبائل نمبر"), parcelPhone, Keyboard.Telephone, host);
        phone.MaxLength = 24;
        phone.TextChanged += (_, e) => parcelPhone = e.NewTextValue ?? "";
        var description = Field(L("What are you sending?", "آپ کیا بھیج رہے ہیں؟"), parcelDescription, null, host);
        description.MaxLength = 240;
        description.TextChanged += (_, e) => parcelDescription = e.NewTextValue ?? "";
        var cod = Field(L("Goods cash on delivery (PKR)", "سامان کی وصولی پر نقد رقم (روپے)"), parcelCod, Keyboard.Numeric, host);
        cod.TextChanged += (_, e) => parcelCod = e.NewTextValue ?? "";
        var hint = Caption(L("Enter zero for prepaid goods. The delivery fare is charged separately.",
            "پہلے سے ادا شدہ سامان کے لیے صفر درج کریں۔ ڈیلیوری کا کرایہ الگ ہے۔"));
        Add(hint);
    }

    static long? GoodsPaisa(string value)
    {
        if (!decimal.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.CurrentCulture, out var rupees)
            || rupees < 0 || rupees > 100_000 || decimal.Round(rupees, 2) != rupees) return null;
        return (long)(rupees * 100);
    }

    object ParcelBooking()
    {
        var amount = GoodsPaisa(parcelCod);
        if (amount == null) throw new InvalidOperationException(L("Enter a goods amount from PKR 0 to 100,000 with up to two decimal places.",
            "سامان کی رقم صفر سے ایک لاکھ روپے تک درج کریں۔"));
        return new { recipientName = parcelName.Trim(), recipientPhone = parcelPhone.Trim(), description = parcelDescription.Trim(), codPaisa = amount.Value };
    }

    void ClearParcel()
    {
        parcelName = parcelPhone = parcelDescription = "";
        parcelCod = "0";
        deliveryTrip = deliveryCode = goodsReceived = "";
    }

    void ParcelDetails(JsonNode ride, JsonNode parcel)
    {
        Section(L("Parcel delivery", "پارسل ڈیلیوری"));
        if (parcel.Str("recipientName").Length > 0)
            Card(Stat(L("Recipient", "وصول کنندہ"), parcel.Str("recipientName")), Caption(parcel.Str("description")));
        if (Partner && parcel.Str("recipientPhone").Length > 0)
            Link(L("Call recipient", "وصول کنندہ کو کال کریں"), parcel.Str("recipientPhone"), () => Dial(parcel.Str("recipientPhone")));
        if (parcel["collectedPaisa"] != null)
            Card(Stat(L("Goods cash collected", "سامان کی وصول شدہ رقم"), parcel.Money("collectedPaisa")),
                Caption(TripDate(parcel.Str("deliveredAt"))));
        else
            Card(Stat(L("Goods cash on delivery", "سامان کی وصولی پر نقد رقم"), parcel.Money("codPaisa")));
        if (!Partner && parcel.Str("deliveryCode").Length > 0)
        {
            Card(Stat(L("Recipient delivery code", "ڈیلیوری کا کوڈ"), parcel.Str("deliveryCode")),
                Caption(L("Send this to the recipient. They give it to the rider when receiving the goods.",
                    "یہ کوڈ وصول کنندہ کو بھیجیں۔ وہ سامان وصول کرتے وقت رائیڈر کو دے گا۔")));
            Button(L("Issue new delivery code", "نیا ڈیلیوری کوڈ جاری کریں"), () => UpdateTrip(ride.Str("id"), "reset-delivery-code"), secondary: true);
        }
    }

    void DeliveryControls(string id, JsonNode parcel)
    {
        if (deliveryTrip != id) { deliveryTrip = id; deliveryCode = goodsReceived = ""; }
        var code = Field(L("Code from recipient", "وصول کنندہ کا کوڈ"), deliveryCode, Keyboard.Numeric);
        code.MaxLength = 6;
        code.FlowDirection = FlowDirection.LeftToRight;
        code.TextChanged += (_, e) => deliveryCode = e.NewTextValue ?? "";
        if (parcel.Num("codPaisa") > 0)
        {
            var goods = Field(L("Goods cash received (PKR)", "سامان کی وصول شدہ رقم (روپے)"), goodsReceived, Keyboard.Numeric);
            goods.TextChanged += (_, e) => goodsReceived = e.NewTextValue ?? "";
        }
        Button(L("Confirm delivery", "ڈیلیوری کی تصدیق کریں"), async () =>
        {
            var amount = parcel.Num("codPaisa") == 0 ? 0L : GoodsPaisa(goodsReceived);
            if (amount == null || amount.Value != (long)parcel.Num("codPaisa"))
                throw new InvalidOperationException(L("Enter the exact goods cash received.", "سامان کی وصول شدہ درست رقم درج کریں۔"));
            await api.Call("trips/" + id, new { action = "complete", deliveryCode, codCollectedPaisa = amount.Value });
            RideAudio.Play(RideCue.Confirm);
            deliveryTrip = deliveryCode = goodsReceived = "";
            await Details(id);
        });
    }
}
