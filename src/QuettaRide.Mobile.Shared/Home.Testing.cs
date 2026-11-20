namespace QuettaRide.Mobile;

public partial class Home
{
    void TestLogin()
    {
        Start("login", L("Test sign-in", "ٹیسٹ سائن اِن"));
        WelcomeScene();
        var role = Partner ? "Partner" : "Customer";
        var number = TestDevice.Identify(role, api.TestSecret).Number;
        Card(Stat(L("Your test number", "آپ کا ٹیسٹ نمبر"), number));
        var invite = Field(L("Private testing code", "نجی ٹیسٹ کوڈ"), api.TestInvite, Keyboard.Text);
        invite.IsPassword = true;
        Text(Partner
            ? L("Go online at Quetta Railway Station to receive test rides.", "ٹیسٹ سواری کے لیے کوئٹہ ریلوے اسٹیشن پر آن لائن جائیں۔")
            : L("Choose Quetta Railway Station as pickup to find a test rider.", "ٹیسٹ رائیڈر کے لیے کوئٹہ ریلوے اسٹیشن سے سواری بک کریں۔"));
        Button(Partner ? L("Sign in as test rider", "ٹیسٹ رائیڈر سائن اِن") : L("Sign in as test customer", "ٹیسٹ کسٹمر سائن اِن"), async () =>
        {
            var code = invite.Text?.Trim() ?? "";
            if (code.Length == 0) { invite.Focus(); throw new Exception(L("Enter your testing code.", "اپنا ٹیسٹ کوڈ درج کریں۔")); }
            var session = await api.Call("testing/device", new { role, secret = api.TestSecret, invite = code });
            await api.RememberTestInvite(code);
            await api.Save(session);
            await Dashboard();
        });
    }
}
