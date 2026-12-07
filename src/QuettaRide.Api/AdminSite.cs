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
    public string Place { get; set; } = "";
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

    public static Dictionary<string, string> Marks()
    {
        Directory.CreateDirectory(Folder);
        var path = Path.Combine(Folder, "marks.json");
        if (!File.Exists(path)) return [];
        return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path), Json) ?? [];
    }

    public static void SaveMarks(Dictionary<string, string> rows) =>
        File.WriteAllText(Path.Combine(Folder, "marks.json"), JsonSerializer.Serialize(rows, Json));

    public static IResult Public(string? slug)
    {
        var book = Load();
        var page = string.IsNullOrEmpty(slug) ? book.Pages.FirstOrDefault(p => p.Home) ?? book.Pages.FirstOrDefault() : book.Pages.FirstOrDefault(p => p.Slug == slug);
        if (page == null) return Results.NotFound("That page is not published.");
        var menu = Menu(book);
        var footerLinks = string.Concat(book.Pages.Where(p => p.OnMenu && p.Place == "footer").Select(p =>
            $"<a href='{(p.Home ? "/" : "/p/" + Uri.EscapeDataString(p.Slug))}'>{System.Net.WebUtility.HtmlEncode(p.Title)}</a>"));
        var phone = string.Join(" | ", new[] { book.Phone, book.Toll }.Where(x => !string.IsNullOrWhiteSpace(x)));
        var call = string.IsNullOrWhiteSpace(book.Phone) ? "" : $"<a class=call href='tel:{System.Net.WebUtility.HtmlEncode(book.Phone)}'>Call office: {System.Net.WebUtility.HtmlEncode(book.Phone)}</a>";
        var intro = System.Net.WebUtility.HtmlEncode(Plain(page.Body));
        if (intro.Length == 0) intro = System.Net.WebUtility.HtmlEncode(book.Header);
        var homeBand = page.Home ? $$"""
            <section class=services>
              <a class=svc href='/downloads/QuettaRide-Customer.apk'><span class=bike></span><b>Bike</b><small>fast rides and parcels</small></a>
              <a class=svc href='/downloads/QuettaRide-Customer.apk'><span class=rick></span><b>Rickshaw</b><small>city travel and delivery</small></a>
              <a class=svc href='/downloads/QuettaRide-Customer.apk'><span class=car></span><b>Car</b><small>comfortable rides</small></a>
              <a class=svc href='/downloads/QuettaRide-Customer.apk'><span class=van></span><b>Cargo van</b><small>heavy goods</small></a>
            </section>
            <section class=steps>
              <span><i>1</i> Choose ride or parcel</span>
              <span><i>2</i> Track live in Quetta</span>
              <span><i>3</i> Safe arrival and easy pay</span>
            </section>
            """ : $"<article class=page>{page.Body}</article>";
        var html = $$"""
            <!doctype html><html lang=en><meta charset=utf-8><meta name=viewport content='width=device-width,initial-scale=1'>
            <title>{{System.Net.WebUtility.HtmlEncode(page.Title)}} · Quetta Ride</title>
            <style>
            body{margin:0;font:15px/1.45 system-ui,sans-serif;color:#17324a;background:#d7e4ef url('/quetta-day.jpg') center 42%/cover no-repeat fixed}
            .bar{display:flex;gap:.6rem;align-items:center;width:min(1100px,94vw);margin:.7rem auto;background:rgba(255,255,255,.92);border-radius:1rem;padding:.45rem .7rem;box-shadow:0 8px 24px #12345c22}
            .logo{width:42px;height:34px;background:url('/ops-mark.svg') center/contain no-repeat;flex:none}
            nav{display:flex;flex-wrap:wrap;gap:.35rem;align-items:center}
            nav a,nav summary{color:#1d3c4f;text-decoration:none;font-weight:650;background:#fff;border:1px solid #e6eef3;border-radius:999px;padding:.32rem .75rem}
            .drop{position:relative}.drop summary{cursor:pointer;list-style:none}.drop summary::-webkit-details-marker{display:none}
            .drop a{display:block;margin-top:.25rem}
            .lang{margin-left:auto;background:none;border:0;font-weight:700;color:#1d3c4f;cursor:pointer}
            .hero{width:min(920px,92vw);margin:1.2rem auto 0;background:rgba(255,255,255,.9);border-radius:1.1rem;border-top:5px solid #1f8a4d;box-shadow:0 12px 30px #12345c24;padding:1.3rem 1.2rem 1.1rem;text-align:center}
            .hero:before{content:'';display:block;height:5px;margin:-1.3rem -1.2rem 1rem;border-radius:1.1rem 1.1rem 0 0;background:linear-gradient(90deg,#1f8a4d 50%,#d4a24a 50%)}
            h1{margin:.2rem 0;font-size:1.7rem}
            .hero p{margin:.3rem 0 1rem;color:#3d5160}
            .actions{display:flex;gap:.6rem;justify-content:center;flex-wrap:wrap}
            .actions a{color:#fff;text-decoration:none;border-radius:999px;padding:.55rem 1rem;font-weight:750}
            .get{background:#1f8a4d}.call{background:#2457c5}
            .services{width:min(980px,94vw);margin:1rem auto;display:grid;grid-template-columns:repeat(4,1fr);gap:.7rem}
            .svc{background:rgba(255,255,255,.92);border-radius:1rem;text-align:center;text-decoration:none;color:#17324a;padding:.8rem .4rem;box-shadow:0 8px 18px #12345c18}
            .svc b{display:block}.svc small{color:#5c7080}
            .svc span{display:block;height:54px;margin:0 auto .2rem;background:center/contain no-repeat}
            .bike{background-image:url('/vehicle-bike.svg')}.rick{background-image:url('/vehicle-rick.svg')}.car{background-image:url('/vehicle-car.svg')}.van{background-image:url('/vehicle-van.svg')}
            .steps{width:min(980px,94vw);margin:0 auto 1rem;display:flex;gap:.5rem;justify-content:center;flex-wrap:wrap}
            .steps span{background:rgba(255,255,255,.9);border-radius:999px;padding:.45rem .8rem;font-weight:700}
            .steps i{display:inline-grid;place-items:center;width:1.4rem;height:1.4rem;border-radius:50%;background:#1f8a4d;color:#fff;font-style:normal;margin-right:.3rem}
            article.page{width:min(820px,92vw);margin:1rem auto;background:rgba(255,255,255,.94);border-radius:1rem;padding:1.1rem 1.2rem}
            footer{background:#14724a;color:#fff;padding:.8rem 5vw;display:flex;justify-content:space-between;gap:1rem;flex-wrap:wrap;align-items:center}
            footer a{color:#fff}
            .apps{display:flex;gap:.7rem}
            @media(max-width:800px){
            .services{grid-template-columns:1fr 1fr}
            h1{font-size:1.25rem}
            }
            </style>
            <header class=bar><a class=logo href='/' aria-label='Quetta Ride'></a><nav>{{menu}}</nav>
            <button class=lang type=button onclick="document.documentElement.lang=document.documentElement.lang=='ur'?'en':'ur';document.documentElement.dir=document.documentElement.lang=='ur'?'rtl':'ltr'">اردو</button></header>
            <section class=hero><h1>{{System.Net.WebUtility.HtmlEncode(page.Home ? "Quetta Ride — Rides & deliveries across Quetta" : page.Title)}}</h1>
            <p>{{intro}}</p>
            <div class=actions><a class=get href='/downloads/QuettaRide-Customer.apk'>Download app</a>{{call}}</div></section>
            {{homeBand}}
            <footer><span>{{System.Net.WebUtility.HtmlEncode(book.Office)}}{{(phone.Length==0?"":" · "+System.Net.WebUtility.HtmlEncode(phone))}}</span>
            <span class=apps><a href='/downloads/QuettaRide-Customer.apk'>Customer app</a><a href='/downloads/QuettaRide-Rider.apk'>Rider app</a>{{footerLinks}}</span></footer>
            """;
        return Results.Content(html, "text/html");
    }

    static string Plain(string? html)
    {
        var text = System.Text.RegularExpressions.Regex.Replace(html ?? "", "<[^>]+>", " ");
        text = System.Net.WebUtility.HtmlDecode(text);
        text = System.Text.RegularExpressions.Regex.Replace(text, @"\s+", " ").Trim();
        return text.Length > 180 ? text[..177] + "..." : text;
    }

    static string Menu(SiteBook book)
    {
        var html = new StringBuilder();
        foreach (var page in book.Pages.Where(p => p.OnMenu && p.Place != "footer" && string.IsNullOrEmpty(p.Parent)))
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
    public string Email { get; set; } = "";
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
        admin.MapPost("/riders/{id:guid}/remove", RemoveRider);
        admin.MapPost("/standing", SetStanding);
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
        var place = page.Place == "footer" ? "footer" : page.Parent.Length > 0 ? "sub" : "top";
        var fields = "<div class=editor-grid>" +
            "<label>Page address / slug<span class=slug><b>ride.sarpadi.com/</b>" + Optional("slug", "", page.Slug) + "</span></label>" +
            Optional("title", "Page title", page.Title) +
            $"<label>Menu parent / placement<select name=place><option value=top{(place=="top"?" selected":"")}>Top header menu</option><option value=footer{(place=="footer"?" selected":"")}>Footer links</option><option value=sub{(place=="sub"?" selected":"")}>Sub-menu under...</option></select></label>" +
            $"<label>Under<select name=parent><option value=''>Choose a page</option>{parents}</select></label>" +
            "<label class=switch>Show in public menu<input type=checkbox name=menu" + (page.OnMenu ? " checked" : "") + "></label>" +
            "<label class=switch>Set as home page<input type=checkbox name=home" + (page.Home ? " checked" : "") + "></label></div>" +
            "<label class=composer>Page content<textarea class=rich name=body>" + E(page.Body) + "</textarea></label>";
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
        var preview = page.Home ? "/" : "/p/" + Uri.EscapeDataString(page.Slug);
        return ConsolePage(ctx, "Public pages", "Write the public site here. The box supports headings, fonts, sizes, colours, lists, links, tables and images.",
            "<style>.wp-desk{display:grid;grid-template-columns:280px 1fr;gap:.8rem;align-items:start}.editor-grid{display:grid;grid-template-columns:1fr 1fr;gap:.6rem}.slug{display:flex;align-items:center;gap:.3rem}.slug b{font-weight:600;color:#5c7080}.switch{display:flex;align-items:center;justify-content:space-between}@media(max-width:900px){.wp-desk,.editor-grid{grid-template-columns:1fr}}</style>" +
            "<div class=wp-desk><nav class=wp-pages aria-label=Pages>" + pageList + "</nav><div class=panel>" +
            Form("/admin/site", Token(ctx, af), fields, "Save and publish page", "composer-form") +
            $"<p><a class=action href='{preview}' target=_blank rel=noopener>Preview page</a></p>" + editor +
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
        var place = form["place"].ToString();
        if (place == "footer") { page.Place = "footer"; page.Parent = ""; }
        else if (place == "sub" && page.Parent.Length > 0) page.Place = "sub";
        else { page.Place = "top"; page.Parent = ""; }
        if (page.Home) foreach (var other in book.Pages) other.Home = false;
        if (!book.Pages.Contains(page)) book.Pages.Add(page);
        if (!book.Pages.Any(p => p.Home) && book.Pages.Count > 0) book.Pages[0].Home = true;
        SiteDesk.Save(book);
        return Results.Redirect("/admin/site?slug=" + slug);
    }

    static async Task<IResult> RiderFiles(HttpContext ctx, RideDb db, IAntiforgery af, Guid? id, string? tab)
    {
        if (!StaffAccess.Has(ctx.User, "riders")) return Results.Forbid();
        var riders = await db.Set<Account>().Where(a => a.Role == "Partner").OrderBy(a => a.Name).ToListAsync();
        var ids = riders.Select(a => a.Id).ToArray();
        var plates = await db.Set<Rider>().Where(r => ids.Contains(r.AccountId)).ToDictionaryAsync(r => r.AccountId);
        riders = riders.Where(a => !plates.TryGetValue(a.Id, out var closed) || closed.Review != "Closed").ToList();
        var files = SiteDesk.Riders();
        int complete = 0, missing = 0, delivery = 0;
        foreach (var rider in riders)
        {
            files.TryGetValue(rider.Id.ToString(), out var file);
            file ??= new RiderFile();
            var score = FileScore(file);
            if (score == 100) complete++;
            if (DigitsOnly(file.Cnic).Length != 13 || string.IsNullOrWhiteSpace(file.Licence)) missing++;
            if (file.AlsoDelivery) delivery++;
        }
        var view = tab is "complete" or "incomplete" or "delivery" ? tab : "all";
        var cards = $"<div class=file-stats><div class=blue><b>{riders.Count}</b><span>Total rider files</span></div><div class=green><b>{complete}</b><span>Complete profiles</span></div><div class=gold><b>{missing}</b><span>Missing CNIC or licence</span></div><div class=purple><b>{delivery}</b><span>Delivery enabled</span></div></div>";
        var tabs = string.Concat(new[] { "all", "complete", "incomplete", "delivery" }.Select(name =>
            $"<a href='/admin/rider-files?tab={name}'{(view==name?" aria-current=page":"")}>{char.ToUpper(name[0])+name[1..]}</a>"));
        var rows = new StringBuilder();
        var n = 0;
        foreach (var rider in riders)
        {
            files.TryGetValue(rider.Id.ToString(), out var file);
            file ??= new RiderFile();
            var score = FileScore(file);
            var show = view switch
            {
                "complete" => score == 100,
                "incomplete" => score < 100,
                "delivery" => file.AlsoDelivery,
                _ => true
            };
            if (!show) continue;
            n++;
            plates.TryGetValue(rider.Id, out var ride);
            var standing = !rider.Enabled ? (SiteDesk.Marks().TryGetValue(rider.Id.ToString(), out var mark) ? mark : "Suspended") : ride?.Review ?? "Pending";
            var service = string.IsNullOrWhiteSpace(file.Service) ? ride?.VehicleType ?? "" : file.Service;
            var pill = VehiclePill(string.IsNullOrWhiteSpace(service) ? "Bike" : service) + (file.AlsoDelivery ? " <span class='svc delivery'>Delivery</span>" : "");
            var bar = score == 100 ? "<span class=ready>100% ready</span>" : $"<span class=wait>{score}% incomplete</span>";
            var token = Token(ctx, af);
            string Act(string action, string label, string tone) =>
                Form("/admin/standing", token, Hidden("id", rider.Id) + Hidden("action", action) + Hidden("back", "files"), label, "row-review " + tone);
            rows.Append($"<tr data-find='{E((rider.Name+" "+rider.Phone+" "+file.FatherName+" "+file.Cnic+" "+standing).ToLowerInvariant())}'><td>{n:00}</td><td><b>{E(rider.Name)}</b><br>{E(rider.Phone)}</td><td>{E(Blank(file.FatherName))}</td><td>{E(ShowCnic(file.Cnic))}</td><td class=pills>{pill}</td><td>{bar}<br>{Badge(standing)}</td><td class=row-actions><a class='pill view' href='/admin/rider-files?id={rider.Id}'>Open file</a><a class='pill edit' href='/admin/rider-files?id={rider.Id}'>Edit</a><a class='pill pdf' href='/admin/rider-files/{rider.Id}/agreement'>Agreement PDF</a>" +
                Act("approve", "Approve", "approve") + Act("suspend", "Suspend", "hold") + Act("block", "Block", "block") +
                (rider.Enabled ? "" : Act("activate", "Activate", "approve")) +
                Form($"/admin/riders/{rider.Id}/remove", token, "", "Delete", "row-review") + "</td></tr>");
        }
        var table = rows.Length == 0 ? Empty("No rider files", "Add a rider from rider management, or a rider can sign up in the rider app.") :
            "<div class=table-scroll><table class='desk-table file-table'><thead><tr><th>S.No</th><th>Rider name and phone</th><th>Father name</th><th>CNIC</th><th>Service and delivery</th><th>File completion</th><th>Actions</th></tr></thead><tbody>" + rows + "</tbody></table></div>";
        var filter = "<div class=desk-tools><nav class=file-tabs>" + tabs + "</nav><label>Search<span><input id=filefind type=search placeholder='Name, mobile, CNIC' oninput=\"var q=this.value.toLowerCase();document.querySelectorAll('.file-table tbody tr').forEach(r=>r.hidden=!r.dataset.find.includes(q))\"></span></label><a class='action tone-teal' href='/admin/riders.pdf'>Export PDF</a></div>";
        var body = new StringBuilder("<style>.file-stats{display:grid;grid-template-columns:repeat(4,1fr);gap:.6rem;margin-bottom:.8rem}.file-stats div{color:#fff;border-radius:.8rem;padding:.7rem .8rem}.file-stats b{font-size:1.4rem;display:block}.file-stats .blue{background:#2457c5}.file-stats .green{background:#14804a}.file-stats .gold{background:#d89a1a}.file-stats .purple{background:#6d28d9}.file-tabs{display:flex;gap:.4rem}.file-tabs a{text-decoration:none;color:#17324a;padding:.3rem .6rem;border-radius:999px}.file-tabs a[aria-current]{background:#17324a;color:#fff}.ready{color:#14804a;font-weight:700}.wait{color:#b45309;font-weight:700}.file-grid{display:grid;grid-template-columns:repeat(4,1fr);gap:.6rem}.row-review.approve button{background:#14804a;color:#fff}.row-review.hold button{background:#d89a1a;color:#1f2937}.row-review.block button{background:#b91c1c;color:#fff}@media(max-width:900px){.file-stats,.file-grid{grid-template-columns:1fr 1fr}}</style>");
        body.Append(cards).Append(filter).Append(table);
        if (id is Guid riderId && riders.FirstOrDefault(a => a.Id == riderId) is { } chosen)
        {
            files.TryGetValue(riderId.ToString(), out var file);
            file ??= new RiderFile();
            var service = string.Concat(new (string, string)[] { ("", "Bike / Rickshaw / Car"), ("Bike", "Bike"), ("Rickshaw", "Rickshaw"), ("Car", "Car-Eco"), ("CarBusiness", "Car-AC"), ("Cargo", "Cargo") }
                .Select(o => $"<option value='{o.Item1}'{(file.Service==o.Item1?" selected":"")}>{o.Item2}</option>"));
            var fields = "<div class=file-grid>" + Hidden("id", riderId) + Optional("father", "Father name", file.FatherName) + Optional("cnic", "CNIC (13 digits)", file.Cnic) + Optional("address", "Address", file.Address) +
                Optional("phone2", "Second phone", file.Phone2) + Select("phone2kind", "Second number is for", ["Same", "Call", "WhatsApp"], string.IsNullOrEmpty(file.Phone2Kind) ? "Same" : file.Phone2Kind) +
                $"<label>Type of service<select name=service>{service}</select></label>" +
                Optional("licence", "Licence number", file.Licence) +
                Optional("from", "Licence start", file.LicenceFrom, "date") + Optional("to", "Licence expiry", file.LicenceTo, "date") +
                Optional("by", "Issued by", file.LicenceBy) + Optional("home", "Home address", file.Home) +
                Optional("email", "Email", file.Email) + Optional("signed", "Typed signature", file.SignedName) +
                Optional("password", "New password", "", "password") + Optional("confirm", "Confirm password", "", "password") +
                "</div>" + Check("delivery", "Also does delivery", file.AlsoDelivery) + Check("agreed", "Agreed to the terms", file.Agreed);
            body.Append(Panel(chosen.Name + " · rider file", "<p class=field-hint>Leave the password blank to keep the current one. A rider signs in with this password. There is no SMS code.</p>" +
                Form("/admin/rider-files", Token(ctx, af), fields, "Save rider file") +
                $"<p><a class=action href='/admin/rider-files/{riderId}/agreement'>Download agreement PDF</a></p>"));
        }
        return ConsolePage(ctx, "Rider files", "Search, filter and print. The PDF uses the Quetta Ride letterhead.", body.ToString());
    }

    static int FileScore(RiderFile file)
    {
        var filled = new[] { file.FatherName, file.Cnic, file.Address, file.Service, file.Licence, file.LicenceFrom, file.LicenceTo, file.LicenceBy, file.Home, file.Email }
            .Count(x => !string.IsNullOrWhiteSpace(x));
        return filled * 10;
    }

    static string DigitsOnly(string? value) => new((value ?? "").Where(char.IsDigit).ToArray());

    static async Task<IResult> SaveRiderFile(HttpContext ctx, RideDb db, Accounts accounts)
    {
        if (!StaffAccess.Has(ctx.User, "riders")) return Results.Forbid();
        var form = await ctx.Request.ReadFormAsync();
        if (!Guid.TryParse(form["id"], out var id) || await db.Set<Account>().FindAsync(id) is not { Role: "Partner" })
            throw new RuleError("Choose a rider.", 404);
        var files = SiteDesk.Riders();
        var email = form["email"].ToString().Trim();
        var cnic = form["cnic"].ToString().Trim();
        files[id.ToString()] = new RiderFile
        {
            FatherName = form["father"].ToString().Trim(), Cnic = cnic, Address = form["address"].ToString().Trim(), Phone2 = form["phone2"].ToString().Trim(),
            Phone2Kind = form["phone2kind"].ToString().Trim(), Service = form["service"].ToString().Trim(),
            Licence = form["licence"].ToString().Trim(), LicenceFrom = form["from"].ToString().Trim(), LicenceTo = form["to"].ToString().Trim(),
            LicenceBy = form["by"].ToString().Trim(), Home = form["home"].ToString().Trim(), SignedName = form["signed"].ToString().Trim(),
            Email = email, AlsoDelivery = form.ContainsKey("delivery"), Agreed = form.ContainsKey("agreed")
        };
        SiteDesk.SaveRiders(files);
        var password = form["password"].ToString();
        if (password.Length > 0)
            await accounts.SetPartnerPassword(id, password, form["confirm"].ToString(), email, cnic);
        else if (email.Length > 0 || cnic.Length > 0)
            await accounts.RememberPartnerOwner(id, email, cnic);
        return Results.Redirect("/admin/rider-files?id=" + id);
    }

    static async Task<IResult> RemoveRider(Guid id, HttpContext ctx, RideDb db)
    {
        if (!StaffAccess.Has(ctx.User, "riders")) return Results.Forbid();
        var account = await db.Set<Account>().FindAsync(id);
        if (account is not { Role: "Partner" }) return Results.NotFound();
        account.Enabled = false;
        if (await db.Set<Rider>().SingleOrDefaultAsync(r => r.AccountId == id) is Rider rider)
        {
            rider.Online = false;
            rider.Approved = false;
            rider.Review = "Closed";
        }
        await db.Set<Session>().Where(s => s.AccountId == id && !s.Revoked).ExecuteUpdateAsync(s => s.SetProperty(x => x.Revoked, true));
        await db.Set<CustomerCredential>().Where(c => c.AccountId == id).ExecuteDeleteAsync();
        Audit(db, ctx.User, "Removed rider", id.ToString(), "Sign-in closed from rider files");
        return Results.Redirect("/admin/rider-files");
    }

    static async Task<IResult> SetStanding(HttpContext ctx, RideDb db)
    {
        if (ctx.User.Identity?.IsAuthenticated != true) return Results.Forbid();
        var form = await ctx.Request.ReadFormAsync();
        if (!Guid.TryParse(form["id"], out var id)) throw new RuleError("Choose an account.", 400);
        var account = await db.Set<Account>().FindAsync(id) ?? throw new RuleError("Account not found.", 404);
        bool rider = account.Role == "Partner";
        if (account.Role is not ("Partner" or "Customer")) throw new RuleError("Account not found.", 404);
        if (rider && !StaffAccess.Has(ctx.User, "riders")) return Results.Forbid();
        if (!rider && !StaffAccess.Has(ctx.User, "bookings")) return Results.Forbid();
        var row = rider ? await db.Set<Rider>().SingleOrDefaultAsync(r => r.AccountId == id) : null;
        var marks = SiteDesk.Marks();
        var key = id.ToString();
        var action = form["action"].ToString();
        switch (action)
        {
            case "approve":
                if (row == null) throw new RuleError("Only a rider can be approved.", 400);
                account.Enabled = true;
                row.Approved = true;
                row.Review = "Approved";
                marks.Remove(key);
                break;
            case "activate":
                account.Enabled = true;
                marks.Remove(key);
                if (row != null && row.Review is "Suspended" or "Blocked")
                    row.Review = row.Approved ? "Approved" : "Pending";
                break;
            case "suspend":
                account.Enabled = false;
                marks[key] = "Suspended";
                if (row != null) { row.Online = false; row.Review = "Suspended"; }
                await db.Set<Session>().Where(s => s.AccountId == id && !s.Revoked).ExecuteUpdateAsync(s => s.SetProperty(x => x.Revoked, true));
                break;
            case "block":
                account.Enabled = false;
                marks[key] = "Blocked";
                if (row != null) { row.Online = false; row.Approved = false; row.Review = "Blocked"; }
                await db.Set<Session>().Where(s => s.AccountId == id && !s.Revoked).ExecuteUpdateAsync(s => s.SetProperty(x => x.Revoked, true));
                break;
            default:
                throw new RuleError("Unknown action.", 400);
        }
        SiteDesk.SaveMarks(marks);
        Audit(db, ctx.User, action + " account", id.ToString(), account.Role);
        var back = form["back"].ToString();
        return Results.Redirect(back == "files" ? "/admin/rider-files" : back == "customers" ? "/admin/people/customers?q=" + Uri.EscapeDataString(account.Phone) : "/admin/riders");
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

