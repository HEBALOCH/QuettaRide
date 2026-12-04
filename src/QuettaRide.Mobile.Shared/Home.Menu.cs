using System.Text.Json.Nodes;
namespace QuettaRide.Mobile;
public partial class Home
{
    void OpenMenu(object? sender,EventArgs _)
    {
        MenuItems.Clear();
        if (MenuItems.Parent is ScrollView sheet)
            sheet.BackgroundColor = Color.FromArgb(Partner ? "#12233D" : "#128A3E");
        var name = Copy(profile?.Str("name") is { Length: > 0 } person ? person : L("Profile", "پروفائل"), 22, true);
        name.TextColor = Colors.White;
        MenuItems.Add(name);
        var mobile = Copy(profile?.Str("phone") ?? "", 14);
        mobile.TextColor = Color.FromArgb("#D1FAE5");
        if (mobile.Text.Length > 0) MenuItems.Add(mobile);
        void Row(string title, Func<Task> act)
        {
            var label = new Label
            {
                Text = title, TextColor = Colors.White, FontSize = 18, FontAttributes = FontAttributes.Bold,
                Padding = new Thickness(2, 14)
            };
            var tap = new TapGestureRecognizer();
            tap.Tapped += (_, _) => { Drawer.IsVisible = false; _ = Run(act); };
            label.GestureRecognizers.Add(tap);
            SemanticProperties.SetDescription(label, title);
            MenuItems.Add(label);
            MenuItems.Add(new BoxView { HeightRequest = 1, Color = Color.FromArgb("#34D399") });
        }
        Row(L("Home", "گھر"), () => Dashboard());
        Row(L("Bookings", "بکنگ"), BookingsHome);
        Row(L("Wallet", "والیٹ"), WalletHome);
        if (!Partner) Row(L("Saved places", "محفوظ مقامات"), SavedPlaces);
        Row(L("Call us", "کال کریں"), CallSupport);
        Row(L("Contact us", "ہم سے رابطہ کریں"), ContactUs);
        Row(L("Account", "اکاؤنٹ"), Account);
        var language = new Label
        {
            Text = ur ? "English" : "اردو", TextColor = Colors.White, FontSize = 18, FontAttributes = FontAttributes.Bold,
            Padding = new Thickness(2, 14)
        };
        var languageTap = new TapGestureRecognizer();
        languageTap.Tapped += (_, _) => { Drawer.IsVisible = false; SwitchLanguage(null, EventArgs.Empty); };
        language.GestureRecognizers.Add(languageTap);
        MenuItems.Add(language);
        MenuItems.Add(new BoxView { HeightRequest = 1, Color = Color.FromArgb("#34D399") });
        Row(L("Notifications", "اطلاعات"), () =>
        {
            var intent = new Android.Content.Intent(Android.Provider.Settings.ActionAppNotificationSettings);
            intent.PutExtra(Android.Provider.Settings.ExtraAppPackage, Android.App.Application.Context.PackageName);
            Platform.CurrentActivity?.StartActivity(intent);
            return Task.CompletedTask;
        });
        if (!Partner) Row(L("Become a rider", "رائیڈر بنیں"), () =>
        {
            Start("partner-note", L("Become a rider", "رائیڈر بنیں"));
            Notice(L("Riders use the separate Quetta Ride Rider app. Ask the office for the rider download.",
                "رائیڈرز الگ کوئٹہ رائیڈ رائیڈر ایپ استعمال کرتے ہیں۔ دفتر سے رائیڈر ایپ حاصل کریں۔"));
            Button(L("Contact the office", "دفتر سے رابطہ کریں"), ContactUs);
            Back();
            return Task.CompletedTask;
        });
        Row(L("Close menu", "مینو بند کریں"), () => Task.CompletedTask);
        Drawer.IsVisible=true;
    }
    void CloseMenu(object? sender,TappedEventArgs _)=>Drawer.IsVisible=false;

    string bookingsTab = "progress";
    async Task BookingsHome()
    {
        if (Partner) { await History(); return; }
        Start("bookings", L("Bookings", "بکنگ"));
        var tabs = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) },
            ColumnSpacing = 6
        };
        void Tab(string id, string label, int column)
        {
            bool on = bookingsTab == id;
            var button = new Button
            {
                Text = label, FontSize = 13, FontAttributes = FontAttributes.Bold, TextTransform = TextTransform.None,
                CornerRadius = 12, Padding = new Thickness(4, 8),
                BackgroundColor = on ? C("#16A34A") : C("#E5E7EB"),
                TextColor = on ? Colors.White : C("#374151")
            };
            button.Clicked += (_, _) => { bookingsTab = id; _ = Run(BookingsHome); };
            tabs.Add(button, column, 0);
        }
        Tab("scheduled", L("Scheduled", "شیڈول"), 0);
        Tab("progress", L("In progress", "جاری"), 1);
        Tab("done", L("Completed", "مکمل"), 2);
        Body.Add(tabs);
        if (bookingsTab == "scheduled")
            Notice(L("Scheduled rides are not open yet. You can book a ride for now.", "شیڈول سواریاں ابھی کھلی نہیں۔ آپ ابھی سواری بک کر سکتے ہیں۔"));
        else if (bookingsTab == "done")
        {
            var rows = (await api.Call("history?page=0")).AsArray();
            if (rows.Count == 0) Notice(L("No completed rides yet.", "ابھی کوئی مکمل سواری نہیں۔"));
            foreach (var ride in rows.OfType<JsonNode>())
            {
                var route = ride.Str("pickup") + (ur ? " ← " : " → ") + ride.Str("destination");
                Link(route, string.Join(" · ", ServiceSummary(ride), State(ride.Str("state")), ride.Money("fare")), () => Details(ride.Str("id")));
            }
        }
        else if (trip != null)
            Link(State(trip.Str("state")), ServiceSummary(trip["quote"]), () => Details(trip.Str("id")));
        else Notice(L("No ride in progress.", "کوئی جاری سواری نہیں۔"));
        Button(L("Book a ride", "سواری بک کریں"), () => Dashboard(), true);
    }

    Task CallSupport()
    {
        var phone = info.Str("supportPhone");
        if (phone.Length == 0) return ContactUs();
        try { if (PhoneDialer.Default.IsSupported) PhoneDialer.Default.Open(phone); }
        catch (Exception) { return ContactUs(); }
        return Task.CompletedTask;
    }
    readonly Queue<string> seenNotices=[];
    string alertTrip="",alertKind="";
    int alertGeneration;
    async Task OnLiveNotice(string id,string kind,string tripId)
    {
        if(!visible || !api.LoggedIn)return;
        if(id.Length>0){
            if(seenNotices.Contains(id))return;
            seenNotices.Enqueue(id);if(seenNotices.Count>180)seenNotices.Dequeue();
        }
        string message=kind switch{
            "Offer"=>L("New ride request","سواری کی نئی درخواست"),"FareChanged"=>L("Fare offer updated","کرایے کی پیشکش تبدیل ہوگئی"),
            "Assigned"=>L("Ride confirmed","سواری کی تصدیق ہوگئی"),"ProposalReceived" or "ResponseAccepted"=>L("Rider accepted the offer","رائیڈر نے پیشکش قبول کر لی"),
            "OfferDeclined" or "ResponseDeclined" or "ProposalWithdrawn"=>L("Rider declined or withdrew","رائیڈر نے پیشکش واپس لے لی"),
            "RideMessage"=>L("New ride message","سفر کا نیا پیغام"),"Cancelled"=>L("Ride cancelled","سواری منسوخ ہوگئی"),_=>""};
        int revision=message.Length==0?alertGeneration:++alertGeneration;
        await Poll();
        if(message.Length==0 || revision!=alertGeneration || !visible || !api.LoggedIn || kind=="RideMessage" && screen=="chat" && chatId==tripId)return;
        if(Partner && (kind is "Offer" or "FareChanged")){
            try{
                var rows=screen=="home"&&!busy?offers:await api.Call("partner/offers");
                var list=rows.AsArray();var match=list.FirstOrDefault(x=>x.Str("tripId")==tripId);
                if(match!=null)message+=" · "+match.Str("customerName")+"\n"+match.Str("pickup")+" → "+match.Str("destination")+" · "+match.Money("fare");
                if(list.Count>1)message+=" ("+list.Count+")";
            }catch(HttpRequestException){}
        }
        if(revision!=alertGeneration || !visible || !api.LoggedIn)return;
        alertKind=kind;alertTrip=tripId;RideAlert.Text=message;RideAlert.IsVisible=true;
        await Task.Delay(6000);if(revision==alertGeneration)RideAlert.IsVisible=false;
    }
    async void OpenAlert(object? sender,EventArgs e)
    {
        RideAlert.IsVisible=false;
        if(alertKind=="RideMessage" && alertTrip.Length>0)await Run(()=>OpenChat(alertTrip));
        else await Run(()=>Dashboard());
    }
}
