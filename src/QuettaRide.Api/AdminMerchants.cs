using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;

namespace QuettaRide;

public static partial class AdminEndpoints
{
    static void MapMerchants(RouteGroupBuilder admin)
    {
        var merchants = admin.MapGroup("/merchants").RequireAuthorization(policy => policy.RequireAssertion(c => StaffAccess.Has(c.User,"merchants")));
        merchants.MapGet("", MerchantList);
        merchants.MapGet("/{id}", MerchantDetails);
        MapMerchantActions(merchants);
        admin.MapGet("/shop-orders", ShopOrders).RequireAuthorization(policy => policy.RequireAssertion(c => StaffAccess.Has(c.User,"orders")));
    }

    static string MerchantFields(ShopMerchant? shop) =>
        Input("name","Shop name",value:shop?.Name ?? "",attributes:"maxlength=160") +
        Input("pickup","Pickup address or landmark",value:shop?.Pickup ?? "",attributes:"maxlength=160") +
        Input("lat","Pickup latitude","number",shop?.Lat.ToString("R",CultureInfo.InvariantCulture) ?? "", "step=any min=-90 max=90") +
        Input("lng","Pickup longitude","number",shop?.Lng.ToString("R",CultureInfo.InvariantCulture) ?? "", "step=any min=-180 max=180") +
        Check("listed","List this shop for customers",shop?.Listed ?? false);

    static string ProductFields(ShopProduct? product) =>
        Input("name","Product name",value:product?.Name ?? "",attributes:"maxlength=160") +
        Input("price","Unit price (PKR)","number",product == null ? "" : (product.UnitPaisa/100m).ToString("0.00",CultureInfo.InvariantCulture),
            "min=0.01 max=100000 step=0.01") +
        Check("available","Available for new orders",product?.Available ?? true);

    static string VisibilityForm(string action,string token,bool enabled,string show,string hide) =>
        Form(action,token,Hidden("enabled",enabled ? "false" : "true"),enabled ? hide : show,"compact");

    static async Task<IResult> MerchantList(HttpContext ctx,IAntiforgery af,RideDb db,IConfiguration config,string? q,int? page)
    {
        var search = (q ?? "").Trim();
        var index = Math.Clamp(page ?? 0,0,10000);
        var rows = await db.Set<ShopMerchant>().Where(s => s.Name.Contains(search) || s.Id.Contains(search))
            .OrderBy(s => s.Name).ThenBy(s => s.Id).Skip(index*40).Take(41).ToListAsync();
        var token = Token(ctx,af);
        var canEdit = StaffAccess.Has(ctx.User,"catalogue");
        var entries = new StringBuilder();
        foreach (var s in rows.Take(40))
            entries.Append($"<li><a href='/admin/merchants/{E(s.Id)}'>{E(s.Name)}</a> · {E(s.Id)} · {(s.Listed ? "Listed" : "Hidden")}</li>");
        var body = Search("Search shops",q,"Shop name or code") + Panel("Managed shops",
            rows.Count == 0 ? Empty("No matching shops","Managed shops will appear here.") : $"<ul>{entries}</ul>") +
            Pager(index,rows.Count > 40,search);
        if (canEdit) {
            var configured = Shops.Configured(config);
            var ids = configured.Select(s => s.Id).ToList();
            var managed = (await db.Set<ShopMerchant>().Where(s => ids.Contains(s.Id)).Select(s => s.Id).ToListAsync()).ToHashSet();
            var import = string.Concat(configured.Where(s => !managed.Contains(s.Id)).Select(s =>
                Form("/admin/merchants/"+E(s.Id)+"/import",token,$"<strong>{E(s.Name)}</strong><span>{E(s.Pickup.Name)}</span>","Manage this catalogue")));
            if (import.Length > 0) body += Panel("Configured shops",import);
            body += Panel("Add a shop",Form("/admin/merchants",token,Input("id","Stable shop code",attributes:"maxlength=48 placeholder=station-market")+
                MerchantFields(null),"Create shop"));
        }
        return ConsolePage(ctx,"Shop catalogue","Manage pickup points and which products customers can order.",body,
            "<a href='/admin/shop-orders'>View shop orders</a>");
    }

    static async Task<IResult> MerchantDetails(string id,HttpContext ctx,IAntiforgery af,RideDb db,string? q,int? page)
    {
        var store = await FindMerchant(db,id);
        var search = (q ?? "").Trim();
        var index = Math.Clamp(page ?? 0,0,10000);
        var products = await db.Set<ShopProduct>().Where(p => p.StoreId == id && (p.Name.Contains(search) || p.Sku.Contains(search)))
            .OrderBy(p => p.Name).ThenBy(p => p.Sku).Skip(index*30).Take(31).ToListAsync();
        var path = "/admin/merchants/"+E(store.Id);
        var token = Token(ctx,af);
        var manager = StaffAccess.Has(ctx.User,"catalogue");
        var body = new StringBuilder(Panel("Pickup",$"<p>{E(store.Pickup)} · {(store.Listed ? "Listed" : "Hidden")}</p>"+
            VisibilityForm(path+"/availability",token,store.Listed,"List shop","Hide shop")));
        if (manager) body.Append(Panel("Shop details",Form(path,token,MerchantFields(store),"Save shop details")));
        body.Append(Search("Search products",q,"Name or product code"));
        if (products.Count == 0) body.Append(Empty("No matching products","Add a product or try a different search."));
        foreach (var p in products.Take(30)) {
            var action = path+"/products/"+E(p.Sku);
            var content = $"<p>{E(p.Sku)} · {Rules.Pkr(p.UnitPaisa)} · {(p.Available ? "Available" : "Unavailable")}</p>"+
                VisibilityForm(action+"/availability",token,p.Available,"Make available","Mark unavailable");
            if (manager) content += "<details><summary>Edit product</summary>"+Form(action,token,ProductFields(p),"Save product")+"</details>";
            body.Append(Panel(p.Name,content));
        }
        body.Append(Pager(index,products.Count > 30,search));
        if (manager) body.Append(Panel("Add a product",Form(path+"/products",token,
            Input("sku","Stable product code",attributes:"maxlength=48")+ProductFields(null),"Add product")));
        return ConsolePage(ctx,store.Name,"Availability controls apply to new orders.",body.ToString(),
            $"<a href='/admin/shop-orders?store={E(store.Id)}'>View orders for this shop</a>");
    }

    static async Task<IResult> ShopOrders(HttpContext ctx,RideDb db,string? store,string? state,int? page)
    {
        var index = Math.Clamp(page ?? 0,0,10000);
        string[] states = ["Searching","Assigned","Arrived","InProgress","Completed","Cancelled","NoRiderFound"];
        if (!string.IsNullOrEmpty(state) && !states.Contains(state)) throw new RuleError("Choose a valid order status.",400);
        var rows = await (from trip in db.Set<Trip>() join basket in db.Set<ShopBasket>() on trip.QuoteId equals basket.QuoteId
            join quote in db.Set<Quote>() on trip.QuoteId equals quote.Id
            where (store == null || store == "" || basket.StoreId == store) && (state == null || state == "" || trip.State == state)
            orderby trip.Created descending, trip.Id select new { trip.Id,trip.State,trip.Created,basket.Store,basket.ItemsJson,basket.GoodsPaisa,quote.Fare })
            .Skip(index*40).Take(41).ToListAsync();
        var options = "<option value=''>All statuses</option>"+string.Concat(states.Select(s =>
            $"<option value='{s}' {(s==state ? "selected" : "")}>{s}</option>"));
        var body = new StringBuilder($"<form method=get class=fields><label>Shop code<input name=store value='{E(store)}'></label><label>Status<select name=state>{options}</select></label><button>Filter orders</button></form>");
        if (rows.Count == 0) body.Append(Empty("No orders match","Booked shopping trips appear here."));
        foreach (var row in rows.Take(40)) {
            var lines = JsonSerializer.Deserialize<BasketLine[]>(row.ItemsJson) ?? [];
            var items = string.Concat(lines.Select(line => $"<li>{line.Quantity} × {E(line.Name)} · {Rules.Pkr(line.UnitPaisa*line.Quantity)}</li>"));
            body.Append(Panel(row.Store,$"<p>{Badge(row.State)} · {Time(row.Created)} · <a href='/admin/trip/{row.Id}'>Trip timeline</a></p>"+
                $"<ul>{items}</ul><p>Goods {Rules.Pkr(row.GoodsPaisa)} · Delivery fare {Rules.Pkr(row.Fare)}</p>"));
        }
        var filters = "&amp;store="+E(Uri.EscapeDataString(store ?? ""))+"&amp;state="+E(Uri.EscapeDataString(state ?? ""));
        if (index > 0 || rows.Count > 40) {
            body.Append("<nav class=pager aria-label=Pagination>");
            if (index>0) body.Append($"<a rel=prev href='?page={index-1}{filters}'>Previous</a>");
            if (rows.Count>40) body.Append($"<a rel=next href='?page={index+1}{filters}'>Next</a>");
            body.Append("</nav>");
        }
        return ConsolePage(ctx,"Shop orders","Track booked orders from pickup through delivery.",body.ToString(),
            "<a href='/admin/merchants'>Shop catalogue</a>");
    }
}
