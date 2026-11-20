using Microsoft.Maui.Controls.Shapes;

namespace QuettaRide.Mobile;

public partial class Home
{
    static bool MotionEnabled => Android.Animation.ValueAnimator.AreAnimatorsEnabled();
    const string PageEntrance = "RidePageEntrance";

    void AnimateSearchRow(View row, int index)
    {
        if (!visible || !MotionEnabled || index >= 8) return;
        const string effect = "PlaceResultIn";
        row.Loaded += (_, _) =>
        {
            if (!visible || !MotionEnabled) return;
            var delay = Math.Min(index, 5) * 22;
            var length = (uint)(175 + delay);
            void Set(double p) { row.TranslationY = 7 * (1 - p); row.Opacity = .70 + .30 * p; }
            Set(0);
            var entrance = new Animation();
            entrance.Add((double)delay / length, 1, new Animation(Set, easing: Easing.CubicOut));
            entrance.Commit(row, effect, length: length, finished: (_, _) => Set(1));
        };
        row.Unloaded += (_, _) => row.AbortAnimation(effect);
    }

    void SetPageMotion(double progress)
    {
        Body.TranslationY = (1 - progress) * 8;
        Body.Opacity = .88 + .12 * progress;
    }

    void EnterPage()
    {
        Body.AbortAnimation(PageEntrance);
        SetPageMotion(1);
        if (!visible || Body.Handler == null || !MotionEnabled) return;
        new Animation(SetPageMotion).Commit(Body, PageEntrance, length: 180, easing: Easing.CubicOut,
            finished: (_, _) => SetPageMotion(1));
    }

    static void PressFeedback(Button button)
    {
        const string animation = "ButtonPress";
        void ScaleTo(double target, uint duration)
        {
            button.AbortAnimation(animation);
            if (!MotionEnabled) { button.Scale = 1; return; }
            new Animation(value => button.Scale = value, button.Scale, target)
                .Commit(button, animation, length: duration, easing: Easing.CubicOut);
        }
        button.Pressed += (_, _) => ScaleTo(.975, 80);
        button.Released += (_, _) => ScaleTo(1, 140);
        button.Unloaded += (_, _) => { button.AbortAnimation(animation); button.Scale = 1; };
    }

    void WelcomeScene()
    {
        var title = (Label)Body.Children[0];
        Body.Remove(title);
        title.TextColor = Colors.White;
        title.FontSize = 34;
        title.Margin = new Thickness(17, 20, 17, 13);
        title.VerticalOptions = LayoutOptions.End;
        var art = new Image { Source = "quetta_street.jpg", Aspect = Aspect.AspectFill, HeightRequest = 164 };
        var scene = new Grid { MinimumHeightRequest = 164, IsClippedToBounds = true,
            BackgroundColor = C("#153D34") };
        scene.Add(art);
        scene.Add(new BoxView { InputTransparent = true, Background = new LinearGradientBrush(
            new GradientStopCollection { new GradientStop(Colors.Transparent, 0), new GradientStop(C("#20132B21"), .34f),
                new GradientStop(C("#F0142C24"), 1) }, new Point(0, 0), new Point(0, 1)) });
        scene.Add(title);
        var frame = Panel(scene, 0, 21);
        frame.StrokeThickness = 0;
        AutomationProperties.SetIsInAccessibleTree(art, false);
        if (animateWelcome)
        {
            art.Loaded += (_, _) =>
            {
                if (visible && MotionEnabled)
                    new Animation(p => art.Scale = 1.055 - .055 * p).Commit(art, "WelcomePan",
                        length: 850, easing: Easing.CubicOut, finished: (_, _) => art.Scale = 1);
            };
            art.Unloaded += (_, _) => art.AbortAnimation("WelcomePan");
        }
        Body.Add(frame);
    }

    bool animateWelcome;

    void JourneyStops()
    {
        var rows = new Grid { RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto) },
            ColumnDefinitions = { new ColumnDefinition(30), new ColumnDefinition(GridLength.Star) }, ColumnSpacing = 2 };
        var stem = new BoxView { WidthRequest = 2, Margin = new Thickness(0, 27),
            HorizontalOptions = LayoutOptions.Center, Color = C("#95B5A4") };
        rows.Add(stem);
        Grid.SetRowSpan(stem, 2);
        void Stop(int row, string label, string place)
        {
            var marker = new Border { WidthRequest = 14, HeightRequest = 14, StrokeThickness = 3,
                StrokeShape = new RoundRectangle { CornerRadius = row == 0 ? 8 : 3 },
                BackgroundColor = row == 0 ? C("#EEF5EB") : C("#F4C36A"), Stroke = C("#326E56"),
                HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center };
            rows.Add(marker, 0, row);
            var words = new VerticalStackLayout { Padding = new Thickness(6, 8), Spacing = 1 };
            words.Add(Caption(label));
            words.Add(Copy(place, 17, true));
            rows.Add(words, 1, row);
            var button = new Button { BackgroundColor = Colors.Transparent, MinimumHeightRequest = 52, Padding = 0 };
            SemanticProperties.SetDescription(button, label + ", " + place);
            AutomationProperties.SetIsInAccessibleTree(words, false);
            button.Clicked += (_, _) => _ = Run(() => Choose(row == 0));
            rows.Add(button, 0, row);
            Grid.SetColumnSpan(button, 2);
        }
        Stop(0, L("Pickup", "پک اپ"), pickup?.Str("name") ?? L("Choose pickup", "پک اپ منتخب کریں"));
        Stop(1, L("Destination", "منزل"), destination?.Str("name") ?? L("Choose destination", "منزل منتخب کریں"));
        Body.Add(Panel(rows, 8));
    }

    static string VehicleArt(string type) => type switch
    {
        "Bike" => "vehicle_bike", "Rickshaw" => "vehicle_rickshaw", "Car" => "vehicle_car", _ => ""
    };

    static Image VehiclePicture(string type, double height) => new()
    {
        Source = VehicleArt(type), HeightRequest = height, Aspect = Aspect.AspectFit,
        HorizontalOptions = LayoutOptions.Center, WidthRequest = height * 1.8
    };

    void PartnerAvailability(bool online, View status, View review)
    {
        var row = new Grid { ColumnSpacing = 12, ColumnDefinitions =
            { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
        var words = new VerticalStackLayout { VerticalOptions = LayoutOptions.Center, Spacing = 4 };
        words.Add(status);
        words.Add(review);
        row.Add(words);
        var type = profile.Str("vehicleType");
        if (VehicleArt(type).Length > 0)
        {
            var image = VehiclePicture(type, 38);
            AutomationProperties.SetIsInAccessibleTree(image, false);
            row.Add(image, 1, 0);
        }
        var card = Panel(row);
        if (online) card.SetAppThemeColor(BackgroundColorProperty, C("#E5EFE2"), C("#284838"));
        Body.Add(card);
    }

    string lastSearchSignal = "";

    void SearchNotice(string id, string message)
    {
        var row = new Grid { ColumnSpacing = 12, ColumnDefinitions =
            { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star) } };
        var signal = new Grid { WidthRequest = 44, HeightRequest = 44, VerticalOptions = LayoutOptions.Center };
        var ring = new Ellipse { Stroke = C("#64A486"), StrokeThickness = 2, WidthRequest = 36, HeightRequest = 36,
            VerticalOptions = LayoutOptions.Center, HorizontalOptions = LayoutOptions.Center };
        signal.Add(ring);
        signal.Add(new Ellipse { Fill = C("#398565"), HeightRequest = 12, WidthRequest = 12,
            HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center });
        AutomationProperties.SetIsInAccessibleTree(signal, false);
        row.Add(signal);
        row.Add(Caption(message), 1, 0);
        if (id != lastSearchSignal)
        {
            lastSearchSignal = id;
            ring.Loaded += (_, _) =>
            {
                if (!visible || !MotionEnabled) return;
                new Animation(progress =>
                {
                    double phase = (progress * 2) % 1;
                    ring.Scale = .48 + .52 * phase;
                    ring.Opacity = 1 - .75 * phase;
                }).Commit(ring, "RiderSearch", length: 1400,
                    finished: (_, _) => { ring.Scale = 1; ring.Opacity = .65; });
            };
            ring.Unloaded += (_, _) => ring.AbortAnimation("RiderSearch");
        }
        Body.Add(Panel(row, 14));
    }

    void VehiclePicker(IEnumerable<string> available)
    {
        var grid = new Grid { ColumnSpacing = 6 };
        foreach (var type in available.Distinct())
        {
            bool selected = type == (service=="Parcel"?"Parcel":vehicle);
            int column = grid.ColumnDefinitions.Count;
            grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            var stack = new VerticalStackLayout { Spacing = 3, Padding = new Thickness(2, 8) };
            stack.Add(type=="Parcel"?new Image{Source="service_parcel",HeightRequest=32,Aspect=Aspect.AspectFit}:VehiclePicture(type, 32));
            var label = Copy(VehicleName(type), 15, selected);
            label.HorizontalTextAlignment = TextAlignment.Center;
            stack.Add(label);
            var indicator = new BoxView { HeightRequest = 3, WidthRequest = 18, CornerRadius = 2,
                HorizontalOptions = LayoutOptions.Center, Opacity = selected ? 1 : 0 };
            indicator.SetAppThemeColor(BoxView.ColorProperty, C("#23735C"), C("#B8DEB9"));
            stack.Add(indicator);
            var content = new Grid();
            AutomationProperties.SetIsInAccessibleTree(stack, false);
            content.Add(stack);
            var action = new Button { BackgroundColor = Colors.Transparent, CornerRadius = 15,
                Padding = 0, MinimumWidthRequest = 0 };
            SemanticProperties.SetDescription(action, VehicleName(type) + (selected ? L(", selected", "، منتخب") : ""));
            action.Clicked += (_, _) =>
            {
                if (!selected) _ = Run(async () => { service=type=="Parcel"?"Parcel":"Ride";vehicle=type=="Parcel"?"Bike":type;await Dashboard(); });
            };
            content.Add(action);
            var tile = Panel(content, 0, 15);
            tile.StrokeThickness = selected ? 2 : 1;
            if (selected)
            {
                tile.SetAppThemeColor(BackgroundColorProperty, C("#E9F1E6"), C("#29483B"));
                tile.SetAppTheme<Brush>(Border.StrokeProperty, new SolidColorBrush(C("#39755F")), new SolidColorBrush(C("#A8D3AC")));
            }
            grid.Add(tile, column, 0);
        }
        if (grid.ColumnDefinitions.Count > 0) Body.Add(grid);
    }

    string lastProgressTrip = "", lastProgressState = "";

    void TripProgress(string id, string state)
    {
        string[] states = ["Searching", "Assigned", "Arrived", "InProgress", "Completed"];
        int current = Array.IndexOf(states, state);
        if (current < 0) return;
        string[] labels = [L("Search", "تلاش"), L("Matched", "بکنگ"), L("Pickup", "پک اپ"),
            L("Riding", "سفر"), L("Finish", "اختتام")];
        var grid = new Grid { RowDefinitions = { new RowDefinition(24), new RowDefinition(GridLength.Auto) }, RowSpacing = 4 };
        foreach (var label in labels) grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        bool changed = id != lastProgressTrip || state != lastProgressState;
        lastProgressTrip = id;
        lastProgressState = state;
        for (int i = 0; i < labels.Length; i++)
        {
            var track = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) } };
            void Rail(int column, bool reached)
            {
                var rail = new BoxView { HeightRequest = 2, VerticalOptions = LayoutOptions.Center };
                rail.SetAppThemeColor(BoxView.ColorProperty, C(reached ? "#327A5F" : "#CAD6CC"), C(reached ? "#A8D4B6" : "#44594F"));
                track.Add(rail, column);
            }
            if (i > 0) Rail(0, i <= current);
            if (i < labels.Length - 1) Rail(1, i < current);
            var dot = new Border { WidthRequest = i == current ? 17 : 10, HeightRequest = i == current ? 17 : 10,
                HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center,
                StrokeShape = new Ellipse(), StrokeThickness = 2 };
            dot.SetAppThemeColor(BackgroundColorProperty, C(i == current ? "#F4C36A" : i < current ? "#327A5F" : "#FFFFFF"),
                C(i == current ? "#F4C36A" : i < current ? "#A8D4B6" : "#192D26"));
            dot.SetAppTheme<Brush>(Border.StrokeProperty, new SolidColorBrush(C(i <= current ? "#28674F" : "#A4B3A8")),
                new SolidColorBrush(C(i <= current ? "#A8D4B6" : "#698174")));
            track.Add(dot);
            Grid.SetColumnSpan(dot, 2);
            if (i == current && changed)
            {
                dot.Loaded += (_, _) =>
                {
                    if (visible && MotionEnabled)
                        new Animation(p => dot.Scale = 1 + .22 * Math.Sin(Math.PI * p)).Commit(dot, "TripStage", length: 460);
                };
                dot.Unloaded += (_, _) => dot.AbortAnimation("TripStage");
            }
            grid.Add(track, i, 0);
            var caption = Copy(labels[i], 12, i == current);
            caption.HorizontalTextAlignment = TextAlignment.Center;
            grid.Add(caption, i, 1);
        }
        SemanticProperties.SetDescription(grid, L("Trip progress", "سفر کی پیش رفت") + " · " + State(state));
        Body.Add(Panel(grid, 10));
    }
}
