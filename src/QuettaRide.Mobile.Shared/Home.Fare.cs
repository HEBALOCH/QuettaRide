using System.Text.Json.Nodes;

namespace QuettaRide.Mobile;

public partial class Home
{
    long? offeredFarePaisa;

    View FareControls(JsonNode quote, Label amount)
    {
        long original = (long)quote.Num("fare");
        long selected = offeredFarePaisa ?? original;
        amount.Text = $"PKR {selected / 100m:0.##}";
        return FareStepButtons(quote, () => selected, fare =>
        {
            selected = fare;
            offeredFarePaisa = fare == original ? null : fare;
            amount.Text = $"PKR {fare / 100m:0.##}";
        });
    }

    View FareStepButtons(JsonNode quote, Func<long> currentFare, Action<long> changeFare)
    {
        long step = (long)quote.Num("offerStepPaisa");
        long minimum = Math.Max(1, (long)quote["fareDetails"].Num("minimumOfferPaisa"));
        long maximum = (long)quote.Num("maximumOfferPaisa");
        var row = new HorizontalStackLayout { Spacing = 12 };
        var minus = StepButton("−", L("Decrease fare", "کرایہ کم کریں"));
        var plus = StepButton("+", L("Increase fare", "کرایہ بڑھائیں"));
        minus.Clicked += (_, _) => Change(-step);
        plus.Clicked += (_, _) => Change(step);
        row.Add(minus);
        row.Add(plus);
        Refresh();
        return row;

        Button StepButton(string sign, string description)
        {
            var button = new Button { Text = $"{sign}{step / 100m:0.##}", MinimumWidthRequest = 70, MinimumHeightRequest = 48,
                CornerRadius = 13, FontAttributes = FontAttributes.Bold };
            button.SetAppThemeColor(BackgroundColorProperty, C("#EAF1FB"), C("#253A56"));
            button.SetAppThemeColor(Microsoft.Maui.Controls.Button.TextColorProperty, C("#234670"), C("#D6E6FF"));
            SemanticProperties.SetDescription(button, $"{description} · PKR {step / 100m:0.##}");
            return button;
        }

        bool Allowed(long fare) => step > 0 && fare >= minimum && fare <= maximum;

        void Change(long delta)
        {
            long next = currentFare() + delta;
            if (busy || !Allowed(next)) return;
            changeFare(next);
            Refresh();
        }

        void Refresh()
        {
            long current = currentFare();
            minus.IsEnabled = Allowed(current - step);
            plus.IsEnabled = Allowed(current + step);
            minus.Opacity = minus.IsEnabled ? 1 : .45;
            plus.Opacity = plus.IsEnabled ? 1 : .45;
        }
    }

    void FareDetails(JsonNode? quote, bool reviewingOffer = false)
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
            Stat(reviewingOffer ? L("Estimated fare", "تخمینی کرایہ") : L("Fixed trip fare", "سفر کا طے شدہ کرایہ"), fare),
            Caption(L("Base", "بنیادی کرایہ") + " " + basis.Money("basePaisa") + " · " + km + " km × " + basis.Money("perKmPaisa"))
        };
        if (basis.Num("perMinutePaisa")>0)
            summary.Add(Caption(min + " min × " + basis.Money("perMinutePaisa")));
        summary.Add(Caption(L("Minimum", "کم از کم") + " " + basis.Money("minimumPaisa") + " · " +
            L("Round up to", "راؤنڈنگ") + " " + basis.Money("roundingPaisa")));
        if (basis.Num("vehicleMultiplierBps")!=10000)
            summary.Add(Caption(L("Vehicle rate", "گاڑی کی شرح") + " × " + (basis.Num("vehicleMultiplierBps") / 10000).ToString("0.##")));
        var adjustment = basis.Num("customerAdjustmentPaisa");
        if (adjustment != 0) summary.Add(Caption(L("Customer adjustment", "صارف کی تبدیلی") + $" · PKR {adjustment / 100:+0.##;-0.##}"));
        var discount = (basis.Num("beforeDiscountPaisa")-quote.Num("fare")+adjustment)/100;
        if (discount > 0)
        {
            string code = basis.Str("promo");
            string label = code.Length > 0 ? L("Promo", "پرومو") + " " + code : L("Discount", "رعایت");
            summary.Add(Stat(label, "−PKR " + discount.ToString("0.##")));
        }
        Card(summary.ToArray());
    }
}
