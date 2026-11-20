using System.Text.Json.Nodes;

namespace QuettaRide.Mobile;

public partial class Home
{
    bool DevelopmentMap => info["development"]?.GetValue<bool>() == true;

    void CustomerHome()
    {
        if (pickup == null && destination == null) WelcomeScene();
        var services = BookingServices();
        if (services.Length == 0)
        {
            Body.Add(Caption(L("Ride bookings are currently unavailable.", "اس وقت سواری کی بکنگ دستیاب نہیں ہے۔")));
            MoreBookingServices();
            return;
        }
        if (!services.Contains(service)) service = services[0];
        JourneyStops();
        var map = BookingMap.Create(DevelopmentMap, api.Address, pickup, destination);
        map.HeightRequest = pickup == null && destination == null ? 144 : 192;
        SemanticProperties.SetDescription(map, L("Pickup and destination overview", "پک اپ اور منزل کا نقشہ"));
        Body.Add(Panel(map, 0));
        BookingOptions();
        if(service=="Rental"&&destination==null)
            Body.Add(Caption(L("Leave the destination empty to return to your pickup.","واپسی کے لیے منزل خالی چھوڑیں۔")));
        else if(service=="Rental")
            Button(L("Return to pickup instead","واپسی روانگی کے مقام پر"),async ()=>{destination=null;await Dashboard();},true);
        if(service=="Parcel")ParcelFields();
        var landmark = Field(L("Pickup landmark or note", "روانگی کی نشانی یا ہدایت"), note);
        landmark.Placeholder = L("Optional", "اختیاری");
        landmark.TextChanged += (_, e) => note = e.NewTextValue ?? "";
        var quote = Button(L("Get fare", "کرایہ معلوم کریں"), async () =>
        {
            if(service=="Parcel")_ = ParcelBooking();
            estimate = await api.Call("customer/quotes", new { pickup, destination, vehicleType=vehicle, serviceType=service, rentalHours=service=="Rental"?rentalHours:0 });
            await LoadAvailability();
            companies = FeatureOn("Company") ? await api.Call("customer/companies") : new JsonArray(); billingCompanyId = null;
            bookingKey = Guid.NewGuid().ToString();
            ShowQuote();
        });
        quote.IsEnabled = pickup != null && (destination != null||service=="Rental");
        if (!quote.IsEnabled) quote.Opacity = .58;
        MoreBookingServices();
    }

    void ShowQuote()
    {
        if (estimate is null)
            throw new InvalidOperationException(L("Get a fare estimate first.", "پہلے کرایہ معلوم کریں۔"));
        bool chooseRider = estimate.Str("serviceType") == "Ride" && FeatureOn("RiderChoice");
        Start("quote", chooseRider ? L("Review your fare", "اپنا کرایہ دیکھیں") : L("Confirm booking", "بکنگ کی تصدیق"));
        Route(estimate);
        ShowTripMap(estimate);
        FareDetails(estimate);
        if (!string.IsNullOrWhiteSpace(note)) Card(Stat(L("Pickup note", "روانگی کی ہدایت"), note));
        ShowAvailability();
        Notice(L("Fixed fare. Free cancellation before the trip starts.", "کرایہ مقرر ہے۔ سفر شروع ہونے سے پہلے منسوخی مفت ہے۔"));
        BillingChoice(estimate);
        if (estimate.Str("provider").Length > 0) Text(estimate.Str("provider"), 13);
        if (chooseRider) Text(L("Find riders at this fare, then choose the profile you want to book.",
            "اس کرائے پر دستیاب رائیڈرز تلاش کریں، پھر اپنی پسند کا رائیڈر منتخب کریں۔"), 15);
        Button(chooseRider ? L("Find riders", "رائیڈرز تلاش کریں") : L("Confirm booking", "بکنگ کی تصدیق کریں"), async () =>
        {
            await api.Call(chooseRider ? "customer/ride-searches" : "customer/book", new { quoteId = estimate.Str("id"), operation = bookingKey, note, parcel=service=="Parcel"?ParcelBooking():null, companyId=billingCompanyId });
            ClearParcel();
            await Dashboard();
        });
        Back();
    }

    Func<JsonNode, Task>? addressPicked;
    string? lastMapTrip;
    JsonNode? lastMapFix;

    void ShowTripMap(JsonNode quote, JsonNode? rider = null, string? tripId = null)
    {
        var from = Point(quote.Str("pickup"), quote.Num("pickLat"), quote.Num("pickLng"));
        var to = Point(quote.Str("destination"), quote.Num("dropLat"), quote.Num("dropLng"));
        JsonNode? previous = null;
        bool sameTrip = tripId != null && tripId == lastMapTrip;
        if (sameTrip && rider != null && lastMapFix != null &&
            lastMapFix["stale"]?.GetValue<bool>() != true && rider["stale"]?.GetValue<bool>() != true &&
            DateTimeOffset.TryParse(lastMapFix.Str("observed"), out var before) &&
            DateTimeOffset.TryParse(rider.Str("observed"), out var now) && (now - before).TotalSeconds is > 0 and <= 45)
            previous = lastMapFix;
        lastMapTrip = tripId;
        lastMapFix = rider;
        Body.Add(Panel(BookingMap.Create(DevelopmentMap, api.Address, from, to, rider: rider,
            previousRider: previous, animateEntrance: !sameTrip), 0));
        Link(L("Road directions", "راستہ دیکھیں"), L("Open in Google Maps", "گوگل میپس میں کھولیں"), async () =>
        {
            var mode = quote.Str("vehicleType") == "Bike" ? "two-wheeler" : "driving";
            var url = FormattableString.Invariant($"https://www.google.com/maps/dir/?api=1&origin={from.Num("lat"):R},{from.Num("lng"):R}&destination={to.Num("lat"):R},{to.Num("lng"):R}&travelmode={mode}");
            await Launcher.Default.OpenAsync(url);
        });
    }

    Func<Task>? addressBack;
    JsonNode? searchPickup, searchDestination;
    async Task Choose(bool origin, bool redraw = false, Func<JsonNode, Task>? onPick = null, Func<Task>? onBack = null,
        string prefill = "", JsonNode? mapPickup = null, JsonNode? mapDestination = null)
    {
        if (!redraw) {
            searchTerm = prefill;
            chosenPin = null;
            addressPicked = onPick;
            addressBack = onBack;
            searchPickup = mapPickup ?? pickup;
            searchDestination = mapDestination ?? destination;
        }
        choosingOrigin = origin;
        Start("search", origin ? L("Choose pickup", "روانگی منتخب کریں") : L("Choose destination", "منزل منتخب کریں"));
        async Task Pick(JsonNode value)
        {
            if (addressPicked != null) { await addressPicked(value); return; }
            if (origin) pickup = value; else destination = value;
            await Dashboard();
        }
        var field = Field(L("Search place or landmark", "جگہ یا نشانی تلاش کریں"), searchTerm);
        field.Placeholder = L("Place name", "جگہ کا نام");
        field.ReturnType = ReturnType.Search;
        field.TextChanged += (_, e) => searchTerm = e.NewTextValue ?? "";
        var results = new VerticalStackLayout { Spacing = 7 };
        async Task Search()
        {
            var items = await api.Call("places?q=" + Uri.EscapeDataString(searchTerm));
            results.Clear();
            foreach (var item in items.AsArray())
                if (item != null) results.Add(LinkRow(item.Str("name"), "", () => Pick(item)));
            if (results.Children.Count == 0) results.Add(Caption(L("No places found. Try another name or choose a pin.", "کوئی جگہ نہیں ملی۔ دوسرا نام تلاش کریں یا نقشے پر مقام منتخب کریں۔")));
        }
        field.Completed += (_, _) => _ = Run(Search);
        Button(L("Search", "تلاش کریں"), Search);
        Button(L("Use current GPS location", "فون کا موجودہ مقام استعمال کریں"), async () =>
        {
            var pos = await Fix();
            await Pick(Point(L("Current location", "موجودہ مقام"), pos.Latitude, pos.Longitude));
        }, true);
        Body.Add(results);
        Section(L("Choose on the map", "نقشے پر مقام منتخب کریں"));
        var pin = ActionButton(L("Use selected map pin", "منتخب مقام استعمال کریں"), async () =>
        {
            if (chosenPin != null) await Pick(chosenPin);
        });
        pin.IsEnabled = chosenPin != null;
        pin.Opacity = pin.IsEnabled ? 1 : .58;
        var map = BookingMap.Create(DevelopmentMap, api.Address, searchPickup, searchDestination, (lat, lng) =>
        {
            chosenPin = Point(L("Map pin", "نقشے کا مقام"), lat, lng);
            pin.IsEnabled = true;
            pin.Opacity = 1;
            Feedback($"{L("Selected pin", "منتخب مقام")} · {lat:F5}, {lng:F5}");
        });
        SemanticProperties.SetDescription(map, L("Map for selecting a pickup or destination pin", "روانگی یا منزل کا مقام منتخب کرنے کا نقشہ"));
        Body.Add(Panel(map, 0));
        Body.Add(pin);
        Back(addressBack);
        if (DevelopmentMap || searchTerm.Length > 0) await Search();
    }

    static JsonNode Point(string name, double lat, double lng) =>
        new JsonObject { ["name"] = name, ["lat"] = lat, ["lng"] = lng };

    async Task<Location> Fix()
    {
        if (RideClient.TestingBuild) return new Location(30.1943, 67.0000) { Accuracy = 6, Timestamp = DateTimeOffset.UtcNow };
        if (await Permissions.RequestAsync<Permissions.LocationWhenInUse>() != PermissionStatus.Granted)
            throw new Exception(L("Allow location in Android settings to use GPS.", "جی پی ایس کے لیے اینڈرائیڈ کی ترتیبات میں مقام کی اجازت دیں۔"));
        return await Geolocation.GetLocationAsync(new GeolocationRequest(GeolocationAccuracy.High, TimeSpan.FromSeconds(18)))
            ?? throw new Exception(L("GPS could not get a location. Try again with a clearer view of the sky.", "جی پی ایس کو مقام نہیں ملا۔ کھلی جگہ پر دوبارہ کوشش کریں۔"));
    }
}
