using System.Text.Json.Nodes;

namespace QuettaRide.Mobile;

public partial class Home
{
    bool otherPassenger;
    string passengerName="",passengerPhone="",chosenPayment="Cash",fromDraft="",toDraft="";
    void ClearPassenger(){otherPassenger=false;passengerName=passengerPhone=fromDraft=toDraft="";chosenPayment="Cash";}
    string PaymentLabel(string value)=>value switch {"Wallet"=>L("Ride wallet","والیٹ"),"Bank"=>L("Bank transfer","بینک ٹرانسفر"),"Cash"=>L("Cash","نقد"),_=>value};
    string PaymentInstructions(string method)=>info["paymentChannels"].Str(method switch{"JazzCash"=>"jazzCash","Easypaisa"=>"easypaisa","Bank"=>"bank",_=>""});

    void FrontBooking()
    {
        var types = CustomerVehicleTypes();
        if (types.Count > 0 && !types.Contains(service == "Parcel" ? "Parcel" : vehicle))
        {
            service = types[0] == "Parcel" ? "Parcel" : "Ride";
            vehicle = service == "Ride" ? types[0] : "Bike";
        }
        if (ManualRideMethods() is { } manual && !manual.Contains(chosenPayment)) chosenPayment = "Cash";
        if (pickup == null && KnownDevicePoint() is { } here) pickup = here;

        var mapHost = new Grid { HeightRequest = 320 };
        mapHost.Add(BookingMap.Create(DevelopmentMap, api.Address, pickup, destination, devicePoint: KnownDevicePoint()));
        var mapFrame = Panel(mapHost, 0, 18);
        mapFrame.StrokeThickness = 0;
        Body.Add(mapFrame);

        var sheet = new VerticalStackLayout { Spacing = 10 };
        sheet.Add(StopRow(true));
        sheet.Add(StopRow(false));
        var card = Panel(sheet, 12, 18);
        card.StrokeThickness = 1;
        card.SetAppTheme<Brush>(Microsoft.Maui.Controls.Border.StrokeProperty, new SolidColorBrush(C("#86EFAC")), new SolidColorBrush(C("#166534")));
        Body.Add(card);

        var chips = new HorizontalStackLayout { Spacing = 8 };
        void PlaceChip(string title, JsonNode place)
        {
            var stack = new VerticalStackLayout { Spacing = 2, Padding = new Thickness(12, 8), WidthRequest = 148 };
            var head = Copy(title, 12, true);
            Ink(head, "#15803D", "#86EFAC");
            var detail = Copy(place.Str("name"), 13);
            detail.MaxLines = 2;
            detail.LineBreakMode = LineBreakMode.TailTruncation;
            stack.Add(head);
            stack.Add(detail);
            var chip = Panel(stack, 0, 14);
            var tap = new TapGestureRecognizer();
            tap.Tapped += (_, _) => _ = Run(async () =>
            {
                destination = place.DeepClone();
                await RememberDestination(place);
                await Dashboard();
            });
            chip.GestureRecognizers.Add(tap);
            SemanticProperties.SetDescription(chip, title + ", " + place.Str("name"));
            chips.Add(chip);
        }
        if (savedPlaces["home"] is JsonObject home) PlaceChip(L("Home", "گھر"), home);
        if (savedPlaces["work"] is JsonObject work) PlaceChip(L("Work", "دفتر"), work);
        if (savedPlaces["recent"] is JsonArray recent)
            foreach (var place in recent.OfType<JsonObject>().Take(4)) PlaceChip(L("Recent", "حالیہ"), place);
        var saved = new Button
        {
            Text = L("Saved", "محفوظ"), FontSize = 14, FontAttributes = FontAttributes.Bold,
            TextTransform = TextTransform.None, CornerRadius = 14, Padding = new Thickness(14, 8), MinimumHeightRequest = 64
        };
        saved.SetAppThemeColor(BackgroundColorProperty, C("#F0FDF4"), C("#143028"));
        saved.SetAppThemeColor(Microsoft.Maui.Controls.Button.TextColorProperty, C("#166534"), C("#BBF7D0"));
        saved.Clicked += (_, _) => _ = Run(SavedPlaces);
        chips.Add(saved);
        Body.Add(new ScrollView { Orientation = ScrollOrientation.Horizontal, Content = chips });

        if (types.Count == 0)
        {
            Notice(L("Booking is currently unavailable.", "فی الحال بکنگ دستیاب نہیں۔"));
            return;
        }
        var rideRow = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star) },
            ColumnSpacing = 8, Padding = new Thickness(8, 4)
        };
        rideRow.Add(new Image { Source = service == "Parcel" ? "service_parcel" : "vehicle_rickshaw", HeightRequest = 42, WidthRequest = 64 });
        var rideLabel = Copy(service == "Parcel" ? L("Send parcel", "پارسل بھیجیں") : L("Ride", "سواری"), 22, true);
        rideLabel.TextColor = Colors.White;
        rideLabel.HorizontalTextAlignment = TextAlignment.Center;
        rideLabel.VerticalOptions = LayoutOptions.Center;
        rideRow.Add(rideLabel, 1, 0);
        var ride = new Border
        {
            Content = rideRow, BackgroundColor = C("#16A34A"), StrokeThickness = 0, Padding = new Thickness(8, 6),
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 22 }
        };
        var go = new TapGestureRecognizer();
        go.Tapped += (_, _) => _ = Run(async () =>
        {
            if (pickup == null) { await Choose(true); return; }
            if (destination == null) { await Choose(false); return; }
            await RememberPickup(pickup);
            await RequestOffer();
        });
        ride.GestureRecognizers.Add(go);
        SemanticProperties.SetDescription(ride, rideLabel.Text);
        Body.Add(ride);

        View StopRow(bool from)
        {
            string value = (from ? pickup : destination)?.Str("name") ?? "";
            var row = new Grid
            {
                ColumnDefinitions =
                {
                    new ColumnDefinition(GridLength.Auto),
                    new ColumnDefinition(GridLength.Star),
                    new ColumnDefinition(GridLength.Auto)
                },
                ColumnSpacing = 10
            };
            var dot = new Microsoft.Maui.Controls.Shapes.Ellipse
            {
                WidthRequest = 12, HeightRequest = 12, VerticalOptions = LayoutOptions.Center,
                Fill = new SolidColorBrush(C(from ? "#16A34A" : "#7C3AED"))
            };
            var words = new VerticalStackLayout { Spacing = 1 };
            words.Add(Caption(from ? L("Your pickup", "آپ کا پک اپ") : L("Dropoff", "ڈراپ آف")));
            words.Add(Copy(value.Length > 0 ? value : (from ? L("Set pickup", "پک اپ مقرر کریں") : L("Where to?", "کہاں جانا ہے؟")), 16, true));
            row.Add(dot);
            row.Add(words, 1, 0);
            if (from && pickup != null)
            {
                var save = new Button
                {
                    Text = L("Save", "محفوظ"), FontSize = 13, FontAttributes = FontAttributes.Bold,
                    TextTransform = TextTransform.None, BackgroundColor = Colors.Transparent, TextColor = C("#15803D"), Padding = new Thickness(6, 0)
                };
                save.Clicked += (_, _) => _ = Run(() => SaveNamedPlace(pickup!));
                row.Add(save, 2, 0);
            }
            else if (!from && pickup != null && destination != null)
            {
                var swap = new Button
                {
                    Text = "↕", FontSize = 18, BackgroundColor = Colors.Transparent, TextColor = C("#15803D"),
                    Padding = 0, WidthRequest = 40, MinimumHeightRequest = 40
                };
                SemanticProperties.SetDescription(swap, L("Swap pickup and dropoff", "پک اپ اور ڈراپ آف تبدیل کریں"));
                swap.Clicked += (_, _) => _ = Run(async () =>
                {
                    (pickup, destination) = (destination, pickup);
                    await Dashboard();
                });
                row.Add(swap, 2, 0);
            }
            var tap = new TapGestureRecognizer();
            tap.Tapped += (_, _) => _ = Run(() => Choose(from));
            words.GestureRecognizers.Add(tap);
            SemanticProperties.SetDescription(words, from ? L("Change pickup", "پک اپ تبدیل کریں") : L("Change dropoff", "ڈراپ آف تبدیل کریں"));
            return row;
        }
    }
    string bookingPromo="";
    string quotedPromo="";
    string[]? ManualRideMethods() =>
        service=="Ride" && info["manualRidePayments"]?.GetValue<bool>()==true
            ? info["manualRideMethods"]?.AsArray().OfType<JsonValue>().Select(m=>m.GetValue<string>()).ToArray() ?? ["Cash"]
            : null;

    Task PaymentOptions()
    {
        bool fromQuote = screen == "quote";
        Start("payment-choice",L("Payment method","ادائیگی کا طریقہ"));
        var methods = ManualRideMethods();
        bool manual = methods!=null;
        foreach(var method in methods ?? ["Cash","Wallet","JazzCash","Easypaisa","Bank"]){
            if(method=="Wallet")Section(L("Online","آن لائن"));
            bool available=manual || method is "Cash" or "Wallet" || PaymentInstructions(method).Length>0;
            string detail=method switch{"Cash"=>L("Pay at the end of the ride","سفر کے اختتام پر نقد ادا کریں"),"Wallet"=>L("Pay from your Quetta Ride balance","کوئٹہ رائیڈ والیٹ سے ادا کریں"),
                _=>available?L("Transfer to top up your ride wallet. Finance verifies the reference.","اپنے والیٹ کے لیے رقم بھیجیں۔ حوالہ نمبر کی تصدیق ہوگی۔"):L("Currently unavailable","فی الحال دستیاب نہیں")};
            if(manual && method!="Cash")detail=L("Transfer directly to your rider at drop-off.","منزل پر براہ راست رائیڈر کو رقم بھیجیں۔");
            if(available)Link(PaymentLabel(method),detail,async()=>{chosenPayment=method;if(fromQuote)ShowQuote();else await Dashboard();});
            else Card(Stat(PaymentLabel(method),detail));
        }
        Back(fromQuote ? () => { ShowQuote(); return Task.CompletedTask; } : null);return Task.CompletedTask;
    }
}
