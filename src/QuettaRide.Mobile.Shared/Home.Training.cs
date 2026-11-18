using System.Text.Json.Nodes;

namespace QuettaRide.Mobile;

public partial class Home
{
    readonly Dictionary<string, string> trainingAnswers = [];
    int trainingVersion;

    string TrainingText(JsonNode? words) => words.Str(ur ? "ur" : "en");

    async Task Training(bool keepAnswers = false)
    {
        var course = await api.Call("partner/training");
        var version = course["version"]!.GetValue<int>();
        if (!keepAnswers || version != trainingVersion) trainingAnswers.Clear();
        trainingVersion = version;
        Start("training", L("Partner onboarding", "پارٹنر کی تربیت"));
        if (course["completion"] is JsonNode done)
        {
            Card(Stat(L("Training completed", "تربیت مکمل ہوئی"), TripDate(done.Str("completed"))),
                 Caption($"{L("Version", "ورژن")} {version} · {done.Num("score")}/{done.Num("total")}"));
        }
        else Notice(L("Read each lesson and answer all three questions correctly to complete onboarding.",
            "تربیت مکمل کرنے کے لیے ہر سبق پڑھیں اور تینوں سوالوں کے درست جواب دیں۔"));

        foreach (var lesson in course["lessons"]!.AsArray().OfType<JsonNode>())
        {
            Section(TrainingText(lesson["title"]));
            Card(Caption(TrainingText(lesson["body"])));
            if (course["completion"] != null) continue;
            string lessonId = lesson.Str("id");
            var answers = new VerticalStackLayout { Spacing = 4 };
            answers.Add(Copy(TrainingText(lesson["question"]), 16, true));
            foreach (var choice in lesson["choices"]!.AsArray().OfType<JsonNode>())
            {
                string optionId = choice.Str("id");
                var radio = new RadioButton
                {
                    Content = TrainingText(choice["text"]), GroupName = "training-" + lessonId,
                    MinimumHeightRequest = 48, FontSize = 15,
                    IsChecked = trainingAnswers.GetValueOrDefault(lessonId) == optionId
                };
                radio.SetAppThemeColor(RadioButton.TextColorProperty, C("#172D27"), C("#EFF7F2"));
                radio.CheckedChanged += (_, e) => { if (e.Value) trainingAnswers[lessonId] = optionId; };
                answers.Add(radio);
            }
            Card(answers);
        }

        if (course["completion"] == null)
            Button(L("Check my answers", "میرے جواب جانچیں"), async () =>
            {
                if (trainingAnswers.Count < course["lessons"]!.AsArray().Count)
                {
                    Feedback(L("Choose one answer for each question.", "ہر سوال کے لیے ایک جواب منتخب کریں۔"), true);
                    return;
                }
                var graded = await api.Call("partner/training", new { version, answers = trainingAnswers });
                if (graded["completion"] != null) { await Training(); return; }
                var retry = graded["retry"]!.AsArray().Select(item => item!.GetValue<string>()).ToHashSet();
                var topics = course["lessons"]!.AsArray().OfType<JsonNode>().Where(item => retry.Contains(item.Str("id")))
                    .Select(item => TrainingText(item["title"]));
                Feedback($"{graded.Num("score")}/{graded.Num("total")} · {L("Review", "دوبارہ دیکھیں")} {string.Join(ur ? "، " : ", ", topics)}", true);
            });
        Back();
    }
}