using System.Globalization;
using System.Text.Json.Nodes;

namespace QuettaRide.Mobile;

public partial class Home
{
    sealed class BatchRecipient
    {
        public string Name = "", Phone = "", Description = "", Cod = "", Address = "";
        public JsonNode? Destination;
    }

    readonly List<BatchRecipient> batchRecipients = [];
    Guid batchOperation;
    JsonNode? batchPickup;
    Func<Task>? batchRedraw;
    string importText = "";

    void ResetBatchDraft()
    {
        batchRecipients.Clear();
        batchPickup = null;
        batchRedraw = null;
        batchOperation = Guid.NewGuid();
        importText = "";
    }

    Task BatchHome() => BatchList(0);

    async Task BatchList(int page)
    {
        var batches = (await api.Call("customer/batches?page=" + page)).AsArray();
        Start("batches", L("Bulk deliveries", "متعدد ڈیلیوریاں"));
        batchRedraw = () => BatchList(page);
        Button(L("Create a batch", "نیا گروپ بنائیں"), () =>
        {
            ResetBatchDraft();
            batchPickup = pickup?.DeepClone();
            return BatchDraft();
        });
        if (batches.Count == 0) Notice(L("No saved batches on this page.", "اس صفحے پر کوئی گروپ محفوظ نہیں ہے۔"));
        foreach (var batch in batches.OfType<JsonNode>())
            Link(batch.Str("pickup"), batch.Str("count") + L(" recipients", " وصول کنندگان") + " · " + TripDate(batch.Str("created")),
                () => BatchDetails(batch.Str("id")));
        if (page > 0) Button(L("Previous page", "پچھلا صفحہ"), () => BatchList(page - 1), true);
        if (batches.Count == 20) Button(L("Next page", "اگلا صفحہ"), () => BatchList(page + 1), true);
        Back();
    }

    Task BatchDraft()
    {
        Start("batch-draft", L("New delivery batch", "نیا ڈیلیوری گروپ"));
        batchRedraw = BatchDraft;
        Link(L("Shared pickup", "مشترکہ پک اپ"), batchPickup?.Str("name") ?? L("Choose pickup", "پک اپ منتخب کریں"),
            () => BatchPlace(null));
        Section(L("Recipients", "وصول کنندگان") + $" ({batchRecipients.Count}/20)");
        foreach (var row in batchRecipients)
            Link(string.IsNullOrWhiteSpace(row.Name) ? L("Recipient", "وصول کنندہ") : row.Name,
                row.Destination?.Str("name") ?? (row.Address.Length > 0 ? row.Address + " · " + L("Confirm location", "جگہ کی تصدیق کریں") : L("Choose destination", "منزل منتخب کریں")), () => BatchEdit(row));
        if (batchRecipients.Count < 20) {
            Button(L("Add recipient", "وصول کنندہ شامل کریں"), () => {
                var row = new BatchRecipient();
                batchRecipients.Add(row);
                return BatchEdit(row);
            }, true);
            Button(L("Paste spreadsheet rows", "اسپریڈشیٹ سے قطاریں درج کریں"), BatchPaste, true);
        }
        var save = Button(L("Save batch", "گروپ محفوظ کریں"), async () =>
        {
            var drops = batchRecipients.Select(row => new {
                destination = row.Destination,
                parcel = new { recipientName = row.Name, recipientPhone = row.Phone, description = row.Description, codPaisa = BatchCod(row.Cod) }
            }).ToList();
            var saved = await api.Call("customer/batches", new { operation = batchOperation, pickup = batchPickup, drops });
            ResetBatchDraft();
            await BatchDetails(saved.Str("id"));
        });
        save.IsEnabled = batchPickup != null && batchRecipients.Count > 0 && batchRecipients.All(r =>
            r.Destination != null && !string.IsNullOrWhiteSpace(r.Name) && !string.IsNullOrWhiteSpace(r.Phone) && !string.IsNullOrWhiteSpace(r.Description));
        Back(BatchHome);
        return Task.CompletedTask;
    }

    long BatchCod(string amount)
    {
        if (string.IsNullOrWhiteSpace(amount)) return 0;
        if (!decimal.TryParse(amount, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value)
            || value < 0 || value > 100000 || decimal.Round(value, 2) != value)
            throw new Exception(L("Enter a cash-on-delivery amount between PKR 0 and 100,000, with up to two decimal places.",
                "کیش آن ڈیلیوری کی رقم صفر سے ایک لاکھ روپے تک، زیادہ سے زیادہ دو اعشاری ہندسوں میں درج کریں۔"));
        return (long)(100 * value);
    }

    Task BatchEdit(BatchRecipient row)
    {
        Start("batch-recipient", L("Delivery recipient", "ڈیلیوری وصول کنندہ"));
        batchRedraw = () => BatchEdit(row);
        Field(L("Recipient name", "وصول کنندہ کا نام"), row.Name).TextChanged += (_, e) => row.Name = e.NewTextValue ?? "";
        Field(L("Recipient mobile", "موبائل نمبر"), row.Phone, Keyboard.Telephone).TextChanged += (_, e) => row.Phone = e.NewTextValue ?? "";
        Field(L("Parcel contents", "پارسل کی تفصیل"), row.Description).TextChanged += (_, e) => row.Description = e.NewTextValue ?? "";
        Field(L("Cash on delivery (PKR)", "کیش آن ڈیلیوری (روپے)"), row.Cod, Keyboard.Numeric).TextChanged += (_, e) => row.Cod = e.NewTextValue ?? "";
        Link(L("Destination", "منزل"), row.Destination?.Str("name") ?? L("Choose destination", "منزل منتخب کریں"), () => BatchPlace(row));
        Button(L("Done", "مکمل"), async () => { BatchCod(row.Cod); await BatchDraft(); });
        Button(L("Remove recipient", "وصول کنندہ ہٹائیں"), async () => { batchRecipients.Remove(row); await BatchDraft(); }, true);
        Back(BatchDraft);
        return Task.CompletedTask;
    }

    Task BatchPlace(BatchRecipient? row) => Choose(row == null,
        onPick: async point =>
        {
            if (row == null) { batchPickup = point.DeepClone(); await BatchDraft(); }
            else { row.Destination = point.DeepClone(); row.Address = point.Str("name"); await BatchEdit(row); }
        }, onBack: row == null ? BatchDraft : () => BatchEdit(row),
        prefill: row?.Address ?? "", mapPickup: batchPickup, mapDestination: row?.Destination);

    Task BatchPaste()
    {
        Start("batch-paste", L("Paste recipients", "وصول کنندگان درج کریں"));
        batchRedraw = BatchPaste;
        Notice(L("Paste tab-separated rows without a header: name, mobile, parcel contents, destination, COD in PKR. Confirm each destination on the map before saving.",
            "بغیر عنوان کے ٹیب سے الگ قطاریں پیسٹ کریں: نام، موبائل، پارسل کی تفصیل، منزل، رقم (روپے)۔ محفوظ کرنے سے پہلے ہر منزل کی تصدیق کریں۔"));
        var editor = new Editor { Text = importText, AutoSize = EditorAutoSizeOption.TextChanges, MinimumHeightRequest = 130 };
        SemanticProperties.SetDescription(editor, L("Recipient rows", "وصول کنندگان کی قطاریں"));
        editor.TextChanged += (_, e) => importText = e.NewTextValue ?? "";
        Body.Add(Panel(editor, 8));
        Button(L("Import rows", "قطاریں شامل کریں"), async () => {
            var rows = importText.Split('\n').Where(s => !string.IsNullOrWhiteSpace(s)).ToList();
            if (rows.Count == 0 || rows.Count + batchRecipients.Count > 20)
                throw new Exception(L("A batch holds 1 to 20 recipients.", "ایک گروپ میں ۱ سے ۲۰ وصول کنندگان شامل کریں۔"));
            var parsed = new List<BatchRecipient>();
            foreach (var line in rows) {
                var cells = line.TrimEnd('\r').Split('\t').Select(s => s.Trim()).ToArray();
                if (cells.Length is < 4 or > 5 || cells.Take(4).Any(string.IsNullOrWhiteSpace))
                    throw new Exception(L("Check the columns on row ", "اس قطار کے خانے چیک کریں: ") + (parsed.Count + 1));
                var cod = cells.Length == 5 ? cells[4] : "";
                BatchCod(cod);
                parsed.Add(new BatchRecipient { Name=cells[0], Phone=cells[1], Description=cells[2], Address=cells[3], Cod=cod });
            }
            batchRecipients.AddRange(parsed);
            importText = "";
            await BatchDraft();
        });
        Back(BatchDraft);
        return Task.CompletedTask;
    }

    async Task BatchDetails(string id)
    {
        var batch = await api.Call("customer/batches/" + id);
        Start("batch-detail", L("Delivery batch", "ڈیلیوری گروپ"));
        batchRedraw = () => BatchDetails(id);
        Card(Stat(L("Shared pickup", "مشترکہ پک اپ"), batch["pickup"].Str("name")));
        Notice(L("Each recipient has a separate fare and delivery. Confirm one delivery at a time.",
            "ہر وصول کنندہ کا الگ کرایہ اور ڈیلیوری ہے۔ ایک وقت میں ایک ڈیلیوری کی تصدیق کریں۔"));
        foreach (var drop in batch["drops"]!.AsArray().OfType<JsonNode>()) {
            var status = drop.Str("status");
            var label = status switch { "Pending" => L("Pending", "منتظر"), "Quoted" => L("Fare ready", "کرایہ دستیاب"), _ => State(status) };
            var name = drop["parcel"].Str("recipientName");
            var detail = drop["destination"].Str("name") + " · " + label;
            var tripId = drop.Str("tripId");
            if (tripId.Length > 0) Link(name, detail, () => BatchTrip(id, tripId));
            else Link(name, detail, () => BatchQuote(id, drop.Str("id"), name));
        }
        Button(L("Refresh status", "حالت تازہ کریں"), () => BatchDetails(id), true);
        Back(BatchHome);
    }

    async Task BatchTrip(string batchId, string tripId)
    {
        var ride = await api.Call("trips/" + tripId);
        Start("batch-trip", State(ride.Str("state")));
        batchRedraw = () => BatchTrip(batchId, tripId);
        TripCard(ride);
        Back(() => BatchDetails(batchId));
    }

    async Task BatchQuote(string batchId, string dropId, string name)
    {
        var path = $"customer/batches/{batchId}/drops/{dropId}";
        var quote = await api.Call(path + "/quote", new {});
        Start("batch-quote", L("Confirm parcel delivery", "پارسل ڈیلیوری کی تصدیق"));
        batchRedraw = () => BatchQuote(batchId, dropId, name);
        Text(name);
        Route(quote);
        Button(L("Dispatch this parcel", "یہ پارسل بھیجیں"), async () => {
            await api.Call(path + "/dispatch", new { quoteId = quote.Str("id") });
            await Dashboard();
        });
        Back(() => BatchDetails(batchId));
    }
}
