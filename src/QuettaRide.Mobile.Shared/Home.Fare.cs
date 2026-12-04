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
        var band = new Grid
        {
            RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto) },
            RowSpacing = 0
        };
        Button higher = new();
        Label amount = new();
        Button lower = new();
        higher = OfferStep(true);
        amount = new Label
        {
            FontSize = 30, FontAttributes = FontAttributes.Bold,
            HorizontalTextAlignment = TextAlignment.Center, HorizontalOptions = LayoutOptions.Center
        };
        amount.SetAppThemeColor(Label.TextColorProperty, C("#15803D"), C("#86EFAC"));
        lower = OfferStep(false);
        band.Add(higher, 0, 0);
        band.Add(amount, 0, 1);
        band.Add(lower, 0, 2);
        var frame = new Border
        {
            Content = band, StrokeThickness = 0, Padding = new Thickness(8, 4),
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 18 }
        };
        frame.SetAppThemeColor(BackgroundColorProperty, C("#DCFCE7"), C("#14532D"));
        Refresh();
        return frame;

        Button OfferStep(bool up)
        {
            var button = new Button
            {
                FontSize = 14, FontAttributes = FontAttributes.Bold, TextTransform = TextTransform.None,
                BackgroundColor = Colors.Transparent, Padding = new Thickness(4, 0), MinimumHeightRequest = 36,
                HorizontalOptions = LayoutOptions.Fill
            };
            button.SetAppThemeColor(Microsoft.Maui.Controls.Button.TextColorProperty, C("#166534"), C("#BBF7D0"));
            button.Clicked += (_, _) => Change(up ? step : -step);
            SemanticProperties.SetDescription(button, up
                ? L("Higher fare for a faster pickup", "زیادہ کرایہ، جلدی پک اپ")
                : L("Lower fare for a longer wait", "کم کرایہ، زیادہ انتظار"));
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
            amount.Text = "Rs. " + (current / 100m).ToString("0.##");
            long up = current + step;
            long down = current - step;
            higher.Text = Allowed(up)
                ? (up / 100m).ToString("0.##") + "   " + L("faster pickup", "جلدی پک اپ")
                : L("Top fare", "زیادہ سے زیادہ کرایہ");
            lower.Text = Allowed(down)
                ? (down / 100m).ToString("0.##") + "   " + L("longer wait", "زیادہ انتظار")
                : L("Lowest fare", "کم سے کم کرایہ");
            higher.IsEnabled = Allowed(up);
            lower.IsEnabled = Allowed(down);
            higher.Opacity = higher.IsEnabled ? 1 : .4;
            lower.Opacity = lower.IsEnabled ? 1 : .4;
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
