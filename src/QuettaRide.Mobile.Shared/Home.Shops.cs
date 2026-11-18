using System.Text.Json.Nodes;

namespace QuettaRide.Mobile;

public partial class Home
{
    readonly Dictionary<string, int> cart = new();
    JsonNode? currentStore, shopDestination, shopEstimate;
    string orderKey = "", shopName = "", shopPhone = "", basketTripId = "", cartOwner = "";

    async Task ShopHome()
    {
        var stores = (await api.Call("customer/shops")).AsArray();
        var referrals = (await api.Call("customer/instalments")).AsArray();
        if (cartOwner != profile.Str("phone"))
        {
            cart.Clear(); currentStore = shopDestination = shopEstimate = null;
            cartOwner = profile.Str("phone");
        }
        Start("shops", L("Local shops", "مقامی دکانیں"));
        if (stores.Count == 0) Notice(L("There are no shops taking orders yet.", "ابھی کوئی دکان آرڈر نہیں لے رہی۔"));
        foreach (var store in stores.OfType<JsonNode>())
            Link(store.Str("name"), store["pickup"].Str("name"), () =>
            {
                if (currentStore.Str("id") != store.Str("id")) cart.Clear();
                currentStore = store;
                return ShopCart();
            });
        if (referrals.Count > 0)
            Link(L("My instalment applications", "اقساط کی درخواستیں"), "", InstalmentHistory);
        Back();
    }

    Task ShopCart()
    {
        var store = currentStore!;
        Start("shopcart", store.Str("name"));
        var products = store["items"]!.AsArray().OfType<JsonNode>().ToList();
        var available = products.Select(p => p.Str("sku")).ToHashSet(StringComparer.Ordinal);
        var unavailable = cart.Keys.Where(sku => !available.Contains(sku)).ToList();
        bool removed = unavailable.Any(sku => cart[sku] > 0);
        foreach (var sku in unavailable) cart.Remove(sku);
        if (removed) Notice(L("Unavailable items were removed from your basket.", "غیر دستیاب اشیاء آپ کی ٹوکری سے ہٹا دی گئی ہیں۔"));
        Button(L("Refresh products", "مصنوعات تازہ کریں"), async () => {
            var shops = (await api.Call("customer/shops")).AsArray();
            currentStore = shops.OfType<JsonNode>().FirstOrDefault(s => s.Str("id") == store.Str("id"));
            if (currentStore == null) {
                cart.Clear();
                await ShopHome();
                Feedback(L("This shop is currently unavailable.", "یہ دکان اس وقت دستیاب نہیں ہے۔"));
            } else await ShopCart();
        }, true);
        if (products.Count == 0) {
            Notice(L("This shop has no products available to order.", "اس دکان سے کوئی چیز فی الحال آرڈر نہیں کی جا سکتی۔"));
            Back(ShopHome);
            return Task.CompletedTask;
        }
        foreach (var item in products)
        {
            var sku = item.Str("sku");
            int quantity = cart.GetValueOrDefault(sku);
            var stepper = new Stepper { Minimum = 0, Maximum = 20, Increment = 1, Value = quantity };
            SemanticProperties.SetDescription(stepper, item.Str("name") + " " + L("quantity", "تعداد"));
            var count = Copy(quantity.ToString(), 17, true);
            stepper.ValueChanged += (_, e) => { cart[sku] = (int)e.NewValue; count.Text = ((int)e.NewValue).ToString(); };
            Card(Stat(item.Str("name"), item.Money("unitPaisa")), new HorizontalStackLayout { Spacing = 14, Children = { stepper, count } });
        }
        Link(L("Deliver to", "منزل"), shopDestination.Str("name"), () => Choose(false, onPick: place =>
        {
            shopDestination = place;
            return ShopCart();
        }, onBack: ShopCart));
        Button(L("Review order", "آرڈر دیکھیں"), async () =>
        {
            var items = cart.Where(x => x.Value > 0).Select(x => new { sku = x.Key, quantity = x.Value }).ToArray();
            if (shopDestination == null || items.Length == 0)
            {
                Feedback(L("Choose items and a delivery address.", "اشیاء اور ترسیل کا پتہ منتخب کریں۔"), true);
                return;
            }
            shopEstimate = await api.Call("customer/shops/estimate", new { storeId = store.Str("id"), items, destination = shopDestination });
            orderKey = Guid.NewGuid().ToString();
            shopName = profile.Str("name"); shopPhone = profile.Str("phone");
            ShopReview();
        });
        Back(ShopHome);
        return Task.CompletedTask;
    }

    void ShopReview()
    {
        var estimate = shopEstimate!;
        Start("shopreview", L("Review order", "آرڈر کی تفصیل"));
        ShowBasket(estimate);
        Card(Stat(L("Delivery fee", "ترسیل کی فیس"), estimate["quote"].Money("fare")),
             Stat(L("Total including delivery", "ترسیل سمیت کل رقم"), estimate.Money("totalPaisa")),
             Caption(shopDestination.Str("name")));
        var name = Field(L("Recipient name", "وصول کرنے والے کا نام"), shopName);
        name.TextChanged += (_, e) => shopName = e.NewTextValue ?? "";
        var number = Field(L("Recipient phone", "وصول کرنے والے کا نمبر"), shopPhone, Keyboard.Telephone);
        number.TextChanged += (_, e) => shopPhone = e.NewTextValue ?? "";
        Notice(L("Share the pickup PIN with the shop and the delivery code with the recipient.", "پک اپ پن دکان کو اور ترسیل کا کوڈ وصول کرنے والے کو دیں۔"));
        Button(L("Place cash order", "نقد ادائیگی کا آرڈر دیں"), async () =>
        {
            await api.Call("customer/shops/checkout", new { quoteId = estimate["quote"].Str("id"), operation = orderKey,
                recipientName = shopName, recipientPhone = shopPhone });
            cart.Clear();
            await Dashboard();
        });
        if (estimate["instalments"] is JsonNode offer)
            Link(L("Apply for instalments", "اقساط کی درخواست"), offer.Str("provider"), () =>
            {
                InstalmentConsent();
                return Task.CompletedTask;
            });
        Back(ShopCart);
    }

    void ShowBasket(JsonNode basket)
    {
        Section(basket.Str("store"));
        foreach (var item in basket["items"]!.AsArray().OfType<JsonNode>())
            Text($"{item.Str("quantity")} × {item.Str("name")} · {item.Money("unitPaisa")}");
        Card(Stat(L("Goods subtotal", "اشیاء کی کل قیمت"), basket.Money("goodsPaisa")));
    }

    async Task OrderContents(string id)
    {
        var basket = await api.Call("trips/" + id + "/basket");
        basketTripId = id;
        Start("ordercontents", L("Order items", "آرڈر کی اشیاء"));
        ShowBasket(basket);
        Back(() => Details(id));
    }
}
