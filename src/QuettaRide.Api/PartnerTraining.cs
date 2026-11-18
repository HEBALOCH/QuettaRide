using System.Security.Claims;
using Microsoft.EntityFrameworkCore;

namespace QuettaRide;

public sealed class TrainingCompletion
{
    public Guid RiderId { get; set; }
    public int Version { get; set; }
    public int Score { get; set; }
    public int Total { get; set; }
    public DateTime Completed { get; set; }
}

public static class PartnerTraining
{
    public const int Version = 1;

    public sealed record Submission(int Version, Dictionary<string, string>? Answers);
    private sealed record Words(string En, string Ur);
    private sealed record Choice(string Id, Words Text);
    private sealed record Lesson(string Id, Words Title, Words Body, Words Question, Choice[] Choices, string Correct);

    private static readonly Lesson[] Lessons =
    [
        new("pickup", new("Pickup and trip PIN", "روانگی اور سفر کا پن"),
            new("Check the pickup point and any landmark note. Mark yourself arrived at pickup, then ask the customer for their trip PIN in person. Enter it in the app before starting the trip.",
                "روانگی کا مقام اور مسافر کی لکھی ہوئی نشانی دیکھیں۔ مقام پر پہنچ کر آمد درج کریں، پھر مسافر سے مل کر سفر کا پن لیں۔ سفر شروع کرنے سے پہلے ایپ میں پن درج کریں۔"),
            new("When should you enter the customer's trip PIN?", "مسافر کا پن کب درج کرنا چاہیے؟"),
            [new("offer", new("When the offer appears", "جب پیشکش ظاہر ہو")),
             new("meet", new("After meeting the customer at pickup", "روانگی کے مقام پر مسافر سے ملنے کے بعد")),
             new("finish", new("After completing the trip", "سفر مکمل ہونے کے بعد"))], "meet"),
        new("cash", new("Record a cash payment", "نقد ادائیگی درج کرنا"),
            new("At the end of the trip, show the quoted fare and record the amount of cash you actually received. The receipt, commission and earnings use this record. Report a discrepancy from the trip screen.",
                "سفر کے اختتام پر طے شدہ کرایہ دکھائیں اور جتنی نقد رقم وصول ہوئی ہے اتنی ہی درج کریں۔ رسید، کمیشن اور آمدنی کا حساب اسی اندراج سے ہوتا ہے۔ فرق کی صورت میں سفر کی اسکرین سے اطلاع دیں۔"),
            new("Which amount belongs in the cash received field?", "وصول شدہ نقد رقم کے خانے میں کون سی رقم درج کریں؟"),
            [new("received", new("The cash actually received", "واقعی وصول کی گئی نقد رقم")),
             new("net", new("Your net earnings after commission", "کمیشن کے بعد اپنی آمدنی")),
             new("estimate", new("The quote, even if a different amount was paid", "طے شدہ کرایہ، چاہے وصول شدہ رقم مختلف ہو"))], "received"),
        new("support", new("Get help with a trip", "سفر کے لیے مدد حاصل کرنا"),
            new("Open the affected trip in History and choose Report a trip issue. Describe what happened so support can see the linked trip and reply. You can read their replies in Account & help.",
                "سفر کی فہرست سے متعلقہ سفر کھولیں اور مسئلہ رپورٹ کرنے کا اختیار منتخب کریں۔ واقعہ بیان کریں تاکہ مدد کی ٹیم درست سفر دیکھ کر جواب دے سکے۔ جواب اکاؤنٹ اور مدد میں ملے گا۔"),
            new("Where should you report a problem with a completed trip?", "مکمل شدہ سفر کا مسئلہ کہاں درج کریں؟"),
            [new("profile", new("In your profile name", "اپنے پروفائل کے نام میں")),
             new("another", new("On a different active request", "کسی دوسری جاری درخواست پر")),
             new("trip", new("From the affected trip in History", "فہرست میں اسی سفر کی تفصیل سے"))], "trip")
    ];

    public static void Configure(ModelBuilder builder)
    {
        var completion = builder.Entity<TrainingCompletion>();
        completion.ToTable("TrainingCompletion").HasKey(x => new { x.RiderId, x.Version });
        completion.HasOne<Account>().WithMany().HasForeignKey(x => x.RiderId).OnDelete(DeleteBehavior.Restrict);
    }

    public static Task UpgradeSqlite(RideDb db) => db.Database.ExecuteSqlRawAsync("""
        CREATE TABLE IF NOT EXISTS "TrainingCompletion" (
            "RiderId" TEXT NOT NULL REFERENCES "Account" ("Id") ON DELETE RESTRICT,
            "Version" INTEGER NOT NULL, "Score" INTEGER NOT NULL, "Total" INTEGER NOT NULL, "Completed" TEXT NOT NULL,
            PRIMARY KEY ("RiderId", "Version"));
        """);

    public static void Map(RouteGroupBuilder partner)
    {
        partner.MapGet("/training", async (RideDb db, ClaimsPrincipal user) => new
        {
            version = Version,
            lessons = Lessons.Select(item => new { item.Id, item.Title, item.Body, item.Question, item.Choices }),
            completion = await db.Set<TrainingCompletion>().FindAsync(user.Id(), Version)
        });
        partner.MapPost("/training", async (Submission submission, RideDb db, ClaimsPrincipal user) =>
        {
            if (submission.Version != Version)
                throw new RuleError("The course has changed. Reopen training and try again.");
            var answers = submission.Answers;
            if (answers == null || answers.Count != Lessons.Length ||
                Lessons.Any(lesson => !answers.TryGetValue(lesson.Id, out var choice) || !lesson.Choices.Any(option => option.Id == choice)))
                throw new RuleError("Choose one answer for every question.", 400);

            var retry = Lessons.Where(item => answers[item.Id] != item.Correct).Select(item => item.Id).ToArray();
            var score = Lessons.Length - retry.Length;
            var riderId = user.Id();
            var completion = await db.Set<TrainingCompletion>().FindAsync(riderId, Version);
            if (score == Lessons.Length && completion == null)
            {
                completion = new TrainingCompletion { RiderId = riderId, Version = Version, Score = score, Total = Lessons.Length, Completed = DateTime.UtcNow };
                db.Add(completion);
            }
            return new { score, total = Lessons.Length, retry, completion };
        });
    }

    public static string Review(TrainingCompletion? completion)
    {
        if (completion == null) return $"Onboarding v{Version} pending";
        var result = $"Completed v{completion.Version} · {completion.Score}/{completion.Total} · {completion.Completed:yyyy-MM-dd HH:mm} UTC";
        return completion.Version == Version ? result : result + $" · v{Version} pending";
    }
}
