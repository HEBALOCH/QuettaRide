using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;

namespace QuettaRide;

public sealed class SiteBook
{
    public string Office { get; set; } = "Quetta Ride, Quetta, Balochistan";
    public string Phone { get; set; } = "";
    public string Toll { get; set; } = "";
    public string MapUrl { get; set; } = "";
    public string Header { get; set; } = "Rides and deliveries across Quetta";
    public string Footer { get; set; } = "";
    public bool EnforceAreas { get; set; }
    public List<SiteSlide> Slides { get; set; } = [];
    public List<SitePage> Pages { get; set; } = [];
}

public sealed class SiteSlide
{
    public string Title { get; set; } = "";
    public string Image { get; set; } = "";
    public string Caption { get; set; } = "";
}

public sealed class SitePage
{
    public string Slug { get; set; } = "";
    public string Title { get; set; } = "";
    public string Body { get; set; } = "";
    public string Parent { get; set; } = "";
    public bool OnMenu { get; set; } = true;
    public bool Home { get; set; }
}

public static class SiteDesk
{
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };
    public static string Folder { get; set; } = "";
    public static string MediaFolder { get; set; } = "";
    static bool enforce;
    static DateTime stamp = DateTime.MinValue;

    public static bool AreasEnforced()
    {
        try
        {
            var path = Path.Combine(Folder, "desk.json");
            var time = File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue;
            if (time != stamp)
            {
                stamp = time;
                enforce = Load().EnforceAreas;
            }
        }
        catch (Exception) { enforce = false; }
        return enforce;
    }

    public static SiteBook Load()
    {
        Directory.CreateDirectory(Folder);
        var path = Path.Combine(Folder, "desk.json");
        if (!File.Exists(path))
        {
            var book = Starter();
            File.WriteAllText(path, JsonSerializer.Serialize(book, Json));
            return book;
        }
        return JsonSerializer.Deserialize<SiteBook>(File.ReadAllText(path), Json) ?? Starter();
    }

    public static void Save(SiteBook book)
    {
        File.WriteAllText(Path.Combine(Folder, "desk.json"), JsonSerializer.Serialize(book, Json));
        stamp = DateTime.MinValue;
    }

    static SiteBook Starter() => new()
    {
        Pages =
        [
            new() { Slug = "home", Title = "Quetta Ride", Home = true, OnMenu = true, Body = "<p>Rides and deliveries across Quetta. Book from the app, or call the office.</p>" },
            new() { Slug = "terms", Title = "Terms and conditions", OnMenu = true, Body = "<p>Write the rider and customer terms here. They appear on the public site and on the rider agreement.</p>" },
            new() { Slug = "mission", Title = "Our mission", OnMenu = true, Body = "<p>Safe, simple rides for Quetta and, later, the rest of Balochistan.</p>" },
            new() { Slug = "services", Title = "Our service", OnMenu = true, Body = "<p>Bike, rickshaw, Car-Eco, Car-AC, cargo and delivery.</p>" },
            new() { Slug = "safety", Title = "Safety", OnMenu = true, Body = "<p>Share your trip, check the rider, and call the office if something is wrong.</p>" },
            new() { Slug = "privacy", Title = "Privacy", OnMenu = true, Body = "<p>We keep phone numbers and trip details to run the service. We do not sell them.</p>" }
        ]
    };

    public static Dictionary<string, RiderFile> Riders()
    {
        Directory.CreateDirectory(Folder);
        var path = Path.Combine(Folder, "riders.json");
        if (!File.Exists(path)) return [];
        return JsonSerializer.Deserialize<Dictionary<string, RiderFile>>(File.ReadAllText(path), Json) ?? [];
    }

    public static void SaveRiders(Dictionary<string, RiderFile> rows) =>
        File.WriteAllText(Path.Combine(Folder, "riders.json"), JsonSerializer.Serialize(rows, Json));

    public static IResult Public(string? slug)
    {
        var book = Load();
        var page = string.IsNullOrEmpty(slug) ? book.Pages.FirstOrDefault(p => p.Home) ?? book.Pages.FirstOrDefault() : book.Pages.FirstOrDefault(p => p.Slug == slug);
        if (page == null) return Results.NotFound("That page is not published.");
        var menu = Menu(book);
        var slides = string.Concat(book.Slides.Where(s => s.Image.StartsWith("https://", StringComparison.OrdinalIgnoreCase)).Select(s =>
            $"<figure><img src='{System.Net.WebUtility.HtmlEncode(s.Image)}' alt='{System.Net.WebUtility.HtmlEncode(s.Title)}'><figcaption><strong>{System.Net.WebUtility.HtmlEncode(s.Title)}</strong><span>{System.Net.WebUtility.HtmlEncode(s.Caption)}</span></figcaption></figure>"));
        var slider = slides.Length == 0 ? "" : $"<section class=slider>{slides}</section>";
        var map = string.IsNullOrWhiteSpace(book.MapUrl) ? "" : $"<p><a href='{System.Net.WebUtility.HtmlEncode(book.MapUrl)}'>Office map</a></p>";
        var html = $$"""
            <!doctype html><html lang=en><meta charset=utf-8><meta name=viewport content='width=device-width,initial-scale=1'>
            <title>{{System.Net.WebUtility.HtmlEncode(page.Title)}} · Quetta Ride</title>
            <style>
            body { margin:0; font:16px/1.55 "Segoe UI",sans-serif; color:#1c2b33; background:#e7eef2 url('/quetta-day.jpg') center 30% / cover no-repeat fixed; }
            .hero { min-height:220px; }
            header { display:flex; justify-content:flex-end; gap:.8rem; align-items:center; flex-wrap:wrap; padding:.85rem 5vw; }
            header a, header summary { color:#1d3c4f; text-decoration:none; font-weight:650; background:rgba(255,255,255,.82); border-radius:999px; padding:.35rem .8rem; }
            nav { display:flex; flex-wrap:wrap; gap:.4rem; align-items:center; }
            .drop { position:relative; }
            .drop summary { cursor:pointer; list-style:none; }
            .drop summary::-webkit-details-marker { display:none; }
            .drop a { display:block; margin-top:.3rem; color:#1d3c4f; background:#fff; }
            .banner { padding:.2rem 5vw 1rem; color:#1d3c4f; font-size:.95rem; }
            .slider { display:grid; grid-template-columns:repeat(auto-fit,minmax(220px,1fr)); gap:.7rem; width:min(980px,92vw); margin:0 auto; }
            .slider figure { margin:0; background:#fff; border-radius:1rem; overflow:hidden; box-shadow:0 8px 24px #1d3c4f22; }
            .slider img { display:block; width:100%; height:160px; object-fit:cover; background:#d5e0e6; }
            .slider figcaption { display:grid; gap:.15rem; padding:.7rem .85rem .9rem; }
            main { width:min(820px,90vw); margin:0 auto 2rem; background:rgba(255,255,255,.92); border:1px solid #d5e2ea; border-top:4px solid #e0b15a; border-radius:1.2rem; padding:1.5rem 1.3rem; }
            footer { padding:1.2rem 5vw 2.2rem; color:#3d5160; font-size:.9rem; }
            footer a { color:#1d3c4f; }
            .apps { display:flex; flex-wrap:wrap; gap:.5rem; margin-top:.8rem; }
            .apps a { background:#12345c; color:#fff; text-decoration:none; border-radius:999px; padding:.45rem .9rem; font-weight:700; }
            </style>
            <div class=hero><header><nav>{{menu}}</nav></header></div>
            <div class=banner>{{System.Net.WebUtility.HtmlEncode(book.Header)}}</div>
            {{slider}}
            <main><h1>{{System.Net.WebUtility.HtmlEncode(page.Title)}}</h1>{{page.Body}}</main>
            <footer>{{System.Net.WebUtility.HtmlEncode(book.Office)}} · {{System.Net.WebUtility.HtmlEncode(book.Phone)}} {{System.Net.WebUtility.HtmlEncode(book.Toll)}}{{map}}
            {{book.Footer}}
            <p class=apps><a href='/downloads/QuettaRide-Customer.apk'>Customer app</a><a href='/downloads/QuettaRide-Rider.apk'>Rider app</a><a href='/admin'>Staff desk</a></p></footer>
            """;
        return Results.Content(html, "text/html");
    }

    static string Menu(SiteBook book)
    {
        var html = new StringBuilder();
        foreach (var page in book.Pages.Where(p => p.OnMenu && string.IsNullOrEmpty(p.Parent)))
        {
            var kids = book.Pages.Where(p => p.OnMenu && p.Parent == page.Slug).ToList();
            var href = page.Home ? "/" : "/p/" + Uri.EscapeDataString(page.Slug);
            if (kids.Count == 0) html.Append($"<a href='{href}'>{System.Net.WebUtility.HtmlEncode(page.Title)}</a>");
            else
            {
                html.Append($"<details class=drop><summary>{System.Net.WebUtility.HtmlEncode(page.Title)}</summary><a href='{href}'>{System.Net.WebUtility.HtmlEncode(page.Title)}</a>");
                foreach (var kid in kids)
                    html.Append($"<a href='/p/{Uri.EscapeDataString(kid.Slug)}'>{System.Net.WebUtility.HtmlEncode(kid.Title)}</a>");
                html.Append("</details>");
            }
        }
        return html.ToString();
    }
}

public sealed class RiderFile
{
    public string Cnic { get; set; } = "";
    public string FatherName { get; set; } = "";
    public string Address { get; set; } = "";
    public string Phone2 { get; set; } = "";
    public string Phone2Kind { get; set; } = "Same";
    public string Service { get; set; } = "";
    public string Licence { get; set; } = "";
    public string LicenceFrom { get; set; } = "";
    public string LicenceTo { get; set; } = "";
    public string LicenceBy { get; set; } = "";
    public string Home { get; set; } = "";
    public bool AlsoDelivery { get; set; }
    public bool Agreed { get; set; }
    public string SignedName { get; set; } = "";
}

public static partial class AdminEndpoints
{
    static void MapSite(RouteGroupBuilder admin)
    {
        admin.MapGet("/site", SiteEditor);
        admin.MapPost("/site", (Delegate)SaveSite);
        admin.MapPost("/site/image", (Delegate)SaveSiteImage);
        admin.MapGet("/rider-files", RiderFiles);
        admin.MapPost("/rider-files", SaveRiderFile);
        admin.MapGet("/rider-files/{id}/agreement", RiderAgreement);
    }

    static string Optional(string name, string label, string value, string type = "text") =>
        $"<label>{E(label)}<input type='{type}' name='{name}' value='{E(value)}'></label>";

    static IResult SiteEditor(HttpContext ctx, IAntiforgery af, string? slug)
    {
        if (!StaffAccess.Has(ctx.User, "settings")) return Results.Forbid();
        var book = SiteDesk.Load();
        var page = book.Pages.FirstOrDefault(p => p.Slug == slug) ?? book.Pages.FirstOrDefault() ?? new SitePage { Slug = "home", Title = "Home", Home = true };
        var pageList = string.Concat(book.Pages.Select(p => $"<a href='/admin/site?slug={Uri.EscapeDataString(p.Slug)}'{(p.Slug==page.Slug?" aria-current=page":"")}>{E(p.Title)}</a>"));
        var parents = string.Concat(book.Pages.Where(p => p.Slug != page.Slug).Select(p => $"<option value='{E(p.Slug)}'{(page.Parent==p.Slug?" selected":"")}>{E(p.Title)}</option>"));
        var fields = Optional("slug", "Page address", page.Slug) + Optional("title", "Title", page.Title) +
            $"<label>Menu parent<select name=parent><option value=''{(page.Parent.Length==0?" selected":"")}>Top of the menu</option>{parents}</select></label>" +
            "<label class=composer>Page<textarea class=rich name=body>" + E(page.Body) + "</textarea></label>" +
            Check("menu", "Show in the public menu", page.OnMenu) + Check("home", "Use as the public home page", page.Home);
        var editor = """
            <script src="https://cdn.jsdelivr.net/npm/tinymce@7.6.1/tinymce.min.js" referrerpolicy="origin"></script>
            <script>
            addEventListener('DOMContentLoaded',()=>{
              if(!window.tinymce) return;
              const token=document.querySelector('form.composer-form [name=__RequestVerificationToken]');
              tinymce.init({
                selector:'textarea.rich',
                height:'72vh',
                license_key:'gpl',
                menubar:'file edit view insert format tools table',
                plugins:'advlist autolink lists link image media table code fullscreen preview searchreplace visualblocks wordcount autoresize',
                toolbar:'undo redo | blocks fontfamily fontsize | bold italic underline strikethrough | forecolor backcolor | alignleft aligncenter alignright alignjustify | bullist numlist outdent indent | link image media table | removeformat code fullscreen',
                font_family_formats:'Inter=Inter,sans-serif; Arial=arial,helvetica,sans-serif; Georgia=georgia,serif; Times=times new roman,times,serif; Courier=courier new,courier,monospace',
                font_size_formats:'12px 13px 14px 16px 18px 20px 24px 28px 32px 40px',
                promotion:false,
                branding:false,
                image_title:true,
                automatic_uploads:true,
                images_upload_handler:(blobInfo)=>new Promise((resolve,reject)=>{
                  const data=new FormData();
                  data.append('file',blobInfo.blob(),blobInfo.filename());
                  if(token) data.append('__RequestVerificationToken',token.value);
                  fetch('/admin/site/image',{method:'POST',body:data,credentials:'same-origin'})
                    .then(async r=>{const j=await r.json().catch(()=>({})); if(!r.ok||!j.location) throw new Error(j.error||'Upload failed'); resolve(j.location);})
                    .catch(e=>reject(e.message||'Upload failed'));
                })
              });
            });
            </script>
            """;
        string Slide(int n)
        {
            var slide = n <= book.Slides.Count ? book.Slides[n - 1] : new SiteSlide();
            return Optional("slide" + n + "title", "Slide " + n + " title", slide.Title) +
                Optional("slide" + n + "image", "Slide " + n + " image (https)", slide.Image) +
                Optional("slide" + n + "caption", "Slide " + n + " caption", slide.Caption);
        }
        var letter = Optional("office", "Office address", book.Office) + Optional("phone", "Office phone", book.Phone) +
            Optional("toll", "Toll number", book.Toll) + Optional("map", "Map link", book.MapUrl) +
            Optional("header", "Header line", book.Header) +
            "<label>Footer<textarea name=footer rows=4>" + E(book.Footer) + "</textarea></label>" +
            Check("enforce", "Block rides outside the marked service area. Leave this off while you are on trial.", book.EnforceAreas) +
            Slide(1) + Slide(2) + Slide(3);
        return ConsolePage(ctx, "Public pages", "Write the public site here. The box supports headings, fonts, sizes, colours, lists, links, tables and images.",
            "<div class=wp-desk><nav class=wp-pages aria-label=Pages>" + pageList + "</nav><div>" +
            Form("/admin/site", Token(ctx, af), fields, "Save page", "composer-form") + editor +
            "</div></div><details class=add-box><summary>Letterhead, header and slider</summary>" +
            Form("/admin/site", Token(ctx, af), Hidden("letter", "1") + letter, "Save letterhead") + "</details>");
    }

    static async Task<IResult> SaveSiteImage(HttpContext ctx)
    {
        if (!StaffAccess.Has(ctx.User, "settings")) return Results.Json(new { error = "Not allowed." }, statusCode: 403);
        if (string.IsNullOrEmpty(SiteDesk.MediaFolder)) return Results.Json(new { error = "Image storage is not ready." }, statusCode: 500);
        var form = await ctx.Request.ReadFormAsync();
        var file = form.Files.GetFile("file");
        if (file == null || file.Length is 0 or > 2_000_000) return Results.Json(new { error = "Use an image under 2 MB." }, statusCode: 400);
        var ext = file.ContentType switch { "image/jpeg" => ".jpg", "image/png" => ".png", "image/webp" => ".webp", "image/gif" => ".gif", _ => "" };
        if (ext.Length == 0) return Results.Json(new { error = "Use a JPEG, PNG, WebP or GIF." }, statusCode: 400);
        Directory.CreateDirectory(SiteDesk.MediaFolder);
        var name = Guid.NewGuid().ToString("N") + ext;
        await using (var stream = File.Create(Path.Combine(SiteDesk.MediaFolder, name)))
            await file.CopyToAsync(stream);
        return Results.Json(new { location = "/site-media/" + name });
    }

    static async Task<IResult> SaveSite(HttpContext ctx)
    {
        if (!StaffAccess.Has(ctx.User, "settings")) return Results.Forbid();
        var form = await ctx.Request.ReadFormAsync();
        var book = SiteDesk.Load();
        if (form["letter"] == "1")
        {
            book.Office = form["office"].ToString().Trim();
            book.Phone = form["phone"].ToString().Trim();
            book.Toll = form["toll"].ToString().Trim();
            book.MapUrl = form["map"].ToString().Trim();
            book.Header = form["header"].ToString().Trim();
            book.Footer = form["footer"].ToString();
            book.EnforceAreas = form.ContainsKey("enforce");
            book.Slides = [];
            for (int n = 1; n <= 3; n++)
            {
                var image = form["slide" + n + "image"].ToString().Trim();
                var title = form["slide" + n + "title"].ToString().Trim();
                if (image.Length == 0 && title.Length == 0) continue;
                if (image.Length > 0 && !image.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                    throw new RuleError("Slide images must start with https://.", 400);
                book.Slides.Add(new SiteSlide { Title = title, Image = image, Caption = form["slide" + n + "caption"].ToString().Trim() });
            }
            SiteDesk.Save(book);
            return Results.Redirect("/admin/site");
        }
        var slug = new string(form["slug"].ToString().Trim().ToLowerInvariant().Where(c => char.IsLetterOrDigit(c) || c == '-').ToArray());
        if (slug.Length is 0 or > 40) throw new RuleError("Use a short page address, such as terms.", 400);
        var page = book.Pages.FirstOrDefault(p => p.Slug == slug) ?? new SitePage();
        page.Slug = slug;
        page.Title = form["title"].ToString().Trim();
        if (page.Title.Length == 0) page.Title = slug;
        page.Body = form["body"].ToString();
        page.Parent = form["parent"].ToString().Trim();
        if (page.Parent == page.Slug || book.Pages.All(p => p.Slug != page.Parent)) page.Parent = "";
        page.OnMenu = form.ContainsKey("menu");
        page.Home = form.ContainsKey("home");
        if (page.Home) foreach (var other in book.Pages) other.Home = false;
        if (!book.Pages.Contains(page)) book.Pages.Add(page);
        if (!book.Pages.Any(p => p.Home) && book.Pages.Count > 0) book.Pages[0].Home = true;
        SiteDesk.Save(book);
        return Results.Redirect("/admin/site?slug=" + slug);
    }

    static async Task<IResult> RiderFiles(HttpContext ctx, RideDb db, IAntiforgery af, Guid? id)
    {
        if (!StaffAccess.Has(ctx.User, "riders")) return Results.Forbid();
        var riders = await db.Set<Account>().Where(a => a.Role == "Partner").OrderBy(a => a.Name).ToListAsync();
        var files = SiteDesk.Riders();
        var links = string.Concat(riders.Select(a => $"<p><a href='/admin/rider-files?id={a.Id}'>{E(a.Name)}</a> · {E(a.Phone)}</p>"));
        var body = new StringBuilder(Panel("Riders", links.Length == 0 ? Empty("No riders yet", "A rider file appears after someone registers as a partner.") : links));
        if (id is Guid riderId && riders.FirstOrDefault(a => a.Id == riderId) is { } rider)
        {
            files.TryGetValue(riderId.ToString(), out var file);
            file ??= new RiderFile();
            var service = string.Concat(new (string, string)[] { ("", "Not set yet"), ("Bike", "Bike"), ("Rickshaw", "Rickshaw"), ("Car", "Car-Eco"), ("CarBusiness", "Car-AC"), ("Cargo", "Cargo") }
                .Select(o => $"<option value='{o.Item1}'{(file.Service==o.Item1?" selected":"")}>{o.Item2}</option>"));
            var fields = Hidden("id", riderId) + Optional("father", "Father name", file.FatherName) + Optional("cnic", "CNIC (13 digits)", file.Cnic) + Optional("address", "Address", file.Address) +
                Optional("phone2", "Second phone", file.Phone2) + Select("phone2kind", "Second number is for", ["Same", "Call", "WhatsApp"], string.IsNullOrEmpty(file.Phone2Kind) ? "Same" : file.Phone2Kind) +
                $"<label>Type of service<select name=service>{service}</select></label>" +
                Optional("licence", "Licence number", file.Licence) +
                Optional("from", "Licence start", file.LicenceFrom) + Optional("to", "Licence expiry", file.LicenceTo) +
                Optional("by", "Issued by", file.LicenceBy) + Optional("home", "Home address", file.Home) +
                Optional("signed", "Typed signature", file.SignedName) +
                Check("delivery", "Also does delivery", file.AlsoDelivery) + Check("agreed", "Agreed to the terms", file.Agreed);
            body.Append(Panel(rider.Name + " · optional file", "<p class=field-hint>Every field can stay empty until you decide which ones matter.</p>" +
                Form("/admin/rider-files", Token(ctx, af), fields, "Save rider file") +
                $"<p><a class=action href='/admin/rider-files/{riderId}/agreement'>Download agreement PDF</a></p>"));
        }
        return ConsolePage(ctx, "Rider files", "Name, father, phones, licence and delivery choice. Nothing here is required yet.", body.ToString());
    }

    static async Task<IResult> SaveRiderFile(HttpContext ctx, RideDb db)
    {
        if (!StaffAccess.Has(ctx.User, "riders")) return Results.Forbid();
        var form = await ctx.Request.ReadFormAsync();
        if (!Guid.TryParse(form["id"], out var id) || await db.Set<Account>().FindAsync(id) is not { Role: "Partner" })
            throw new RuleError("Choose a rider.", 404);
        var files = SiteDesk.Riders();
        files[id.ToString()] = new RiderFile
        {
            FatherName = form["father"].ToString().Trim(), Cnic = form["cnic"].ToString().Trim(), Address = form["address"].ToString().Trim(), Phone2 = form["phone2"].ToString().Trim(),
            Phone2Kind = form["phone2kind"].ToString().Trim(), Service = form["service"].ToString().Trim(),
            Licence = form["licence"].ToString().Trim(), LicenceFrom = form["from"].ToString().Trim(), LicenceTo = form["to"].ToString().Trim(),
            LicenceBy = form["by"].ToString().Trim(), Home = form["home"].ToString().Trim(), SignedName = form["signed"].ToString().Trim(),
            AlsoDelivery = form.ContainsKey("delivery"), Agreed = form.ContainsKey("agreed")
        };
        SiteDesk.SaveRiders(files);
        return Results.Redirect("/admin/rider-files?id=" + id);
    }

    static async Task<IResult> RiderAgreement(Guid id, HttpContext ctx, RideDb db)
    {
        if (!StaffAccess.Has(ctx.User, "riders")) return Results.Forbid();
        var rider = await db.Set<Account>().FindAsync(id);
        if (rider is not { Role: "Partner" }) return Results.NotFound();
        SiteDesk.Riders().TryGetValue(id.ToString(), out var file);
        file ??= new RiderFile();
        var book = SiteDesk.Load();
        var terms = book.Pages.FirstOrDefault(p => p.Slug == "terms")?.Body ?? "";
        var plain = System.Net.WebUtility.HtmlDecode(System.Text.RegularExpressions.Regex.Replace(terms, "<[^>]+>", " "));
        var rows = new[]
        {
            new[] { "Name", rider.Name }, new[] { "Phone", rider.Phone }, new[] { "Father", file.FatherName },
            new[] { "Address", file.Address }, new[] { "Second phone", file.Phone2 + " " + file.Phone2Kind }, new[] { "Service", file.Service }, new[] { "Licence", file.Licence },
            new[] { "Licence dates", file.LicenceFrom + " to " + file.LicenceTo }, new[] { "Issued by", file.LicenceBy },
            new[] { "Home", file.Home }, new[] { "Also delivery", file.AlsoDelivery ? "Yes" : "No" },
            new[] { "Agreed", file.Agreed ? "Yes" : "No" }, new[] { "Signed", file.SignedName },
            new[] { "Date", DateTime.UtcNow.AddHours(5).ToString("yyyy-MM-dd") }, new[] { "Terms", plain }
        };
        var pdf = LetterPdf.Build("Rider agreement", rider.Name, ["Item", "Detail"], rows, book.Office, book.Phone, "ride.sarpadi.com");
        return Results.File(pdf, "application/pdf", "quetta-ride-agreement.pdf");
    }

    public static void MapDossier(RouteGroupBuilder api)
    {
        api.MapGet("/partner/dossier", (ClaimsPrincipal user) =>
        {
            if (!user.IsInRole("Partner")) throw new RuleError("Riders only.", 403);
            SiteDesk.Riders().TryGetValue(user.Id().ToString(), out var file);
            return Results.Ok(file ?? new RiderFile());
        }).RequireAuthorization("Partner");
        api.MapPost("/partner/dossier", async (RiderFile input, ClaimsPrincipal user) =>
        {
            if (!user.IsInRole("Partner")) throw new RuleError("Riders only.", 403);
            var files = SiteDesk.Riders();
            files[user.Id().ToString()] = input;
            SiteDesk.SaveRiders(files);
            return Results.Ok(new { saved = true });
        }).RequireAuthorization("Partner");
    }
}

