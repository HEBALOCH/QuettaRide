namespace QuettaRide.Mobile;

public partial class Home
{
    Entry MobileNumberField()
    {
        var number = Field(L("Mobile number", "موبائل نمبر"), phone, Keyboard.Telephone);
        number.Placeholder = "03XX XXXXXXX";
        number.TextChanged += (_, e) => phone = e.NewTextValue ?? "";
        return number;
    }

    string ReadMobileNumber(Entry field)
    {
        var value = System.Text.RegularExpressions.Regex.Replace(field.Text ?? "", @"[\s()-]", "");
        if (value.StartsWith("03")) value = "+92" + value[1..];
        if (value.StartsWith("923")) value = "+" + value;
        if (System.Text.RegularExpressions.Regex.IsMatch(value, @"^\+923[0-9]{9}$")) return value;
        field.Focus();
        throw new Exception(L("Enter a Pakistani mobile number, for example 0300 1234567.", "پاکستانی موبائل نمبر درج کریں، مثلاً 0300 1234567۔"));
    }

    Entry CustomerPassword(string label)
    {
        var password = Field(label);
        password.IsPassword = true;
        password.MaxLength = 128;
        return password;
    }

    string ReadNewPassword(Entry entry)
    {
        if (entry.Text is { Length: >= 8 } value && !string.IsNullOrWhiteSpace(value)) return value;
        entry.Focus();
        throw new Exception(L("Use at least 8 characters for your password.", "پاس ورڈ کم از کم 8 حروف کا رکھیں۔"));
    }

    void CustomerLogin(bool signup) => SignNumber(signup);

    void SignNumber(bool signup)
    {
        var title = signup ? L("Sign up", "اکاؤنٹ بنائیں") : L("Sign in", "سائن ان کریں");
        Start(signup ? "signup" : "login", title);
        if (!signup) WelcomeScene();
        Text(L("Start with your mobile number.", "پہلے اپنا موبائل نمبر درج کریں۔"), 14);
        var number = MobileNumberField();
        number.ReturnType = ReturnType.Done;
        number.Completed += (_, _) => _ = Run(Next);
        Task Next()
        {
            phone = ReadMobileNumber(number);
            SignPassword(signup);
            return Task.CompletedTask;
        }
        Button(L("Next", "آگے"), Next);
        Button(signup ? L("Already have an account? Sign in", "پہلے سے اکاؤنٹ ہے؟ سائن ان کریں") : L("Sign up", "اکاؤنٹ بنائیں"),
            () => { SignNumber(!signup); return Task.CompletedTask; }, true);
        if (showConnection)
        {
            var host = Field(L("API server", "اے پی آئی سرور"), serverDraft.Length > 0 ? serverDraft : api.Address, Keyboard.Url);
            host.TextChanged += (_, e) => serverDraft = e.NewTextValue ?? "";
        }
        else Link(L("Connection settings", "کنکشن کی ترتیبات"), "", () => { showConnection = true; SignNumber(signup); return Task.CompletedTask; });
    }

    void SignPassword(bool signup)
    {
        Start(signup ? "signup" : "login", signup ? L("Create your password", "پاس ورڈ بنائیں") : L("Welcome back", "خوش آمدید"));
        Text(phone, 15);
        if (signup) Text(L("Use at least 8 characters. Next you can add your name and the rest.", "کم از کم 8 حروف۔ اگلے مرحلے میں نام اور باقی تفصیل۔"), 14);
        var password = CustomerPassword(L("Password", "پاس ورڈ"));
        async Task Submit()
        {
            var value = signup ? ReadNewPassword(password) : password.Text ?? "";
            if (value.Length == 0) { password.Focus(); throw new Exception(L("Enter your password.", "اپنا پاس ورڈ درج کریں۔")); }
            if (showConnection && serverDraft.Length > 0) api.SetAddress(serverDraft);
            var session = await api.Call("auth/customer/" + (signup ? "signup" : "login"), new { phone, password = value });
            await api.Save(session);
            password.Text = "";
            if (signup) { CustomerAccountDetails(); return; }
            Start("loading", L("Opening your account", "آپ کا اکاؤنٹ کھل رہا ہے"));
            await Dashboard();
        }
        password.Completed += (_, _) => _ = Run(Submit);
        Button(signup ? L("Create account", "اکاؤنٹ بنائیں") : L("Sign in", "سائن ان کریں"), Submit);
        if (!signup)
        {
            Link(L("Forgot password?", "پاس ورڈ بھول گئے؟"), "", () => { CustomerRecovery(false); return Task.CompletedTask; });
            Link(L("Sign in with an existing SMS account", "پرانے اکاؤنٹ میں ایس ایم ایس سے سائن ان کریں"), "", () => { PhoneLogin(); return Task.CompletedTask; });
        }
        Link(L("Use a different number", "دوسرا نمبر استعمال کریں"), "", () => { SignNumber(signup); return Task.CompletedTask; });
    }

    void CustomerAccountDetails()
    {
        Start("accountdetails", L("Secure your account", "اپنا اکاؤنٹ محفوظ کریں"));
        Notice(L("You're signed in. Add your CNIC to your profile and an email you can access. We'll send password reset codes there so you can get back to your account and ride history.",
            "آپ سائن ان ہو چکے ہیں۔ اپنا شناختی کارڈ نمبر اور قابل رسائی ای میل درج کریں۔ پاس ورڈ دوبارہ بنانے کا کوڈ اسی ای میل پر آئے گا تاکہ آپ اپنے اکاؤنٹ اور سفر کی تفصیل تک دوبارہ رسائی حاصل کر سکیں۔"));
        var cnic = Field(L("CNIC number", "شناختی کارڈ نمبر"), keyboard: Keyboard.Numeric);
        cnic.Placeholder = "XXXXX-XXXXXXX-X";
        cnic.MaxLength = 15;
        var email = Field(L("Recovery email", "اکاؤنٹ بحالی کی ای میل"), keyboard: Keyboard.Email);
        email.Placeholder = "name@example.com";
        email.MaxLength = 254;
        cnic.ReturnType = ReturnType.Next;
        cnic.Completed += (_, _) => email.Focus();
        async Task Save()
        {
            await api.Call("customer/account-details", new { cnic = cnic.Text ?? "", email = email.Text ?? "" });
            Start("loading", L("Opening ride booking", "بکنگ کھل رہی ہے"));
            await Dashboard();
        }
        email.Completed += (_, _) => _ = Run(Save);
        Button(L("Save and book a ride", "محفوظ کریں اور سواری بک کریں"), Save);
        Link(L("Sign out", "سائن آؤٹ"), "", async () => { await api.Call("auth/logout", new { }); EndSession(); });
    }

    void CustomerRecovery(bool hasCode)
    {
        Start(hasCode ? "reset" : "recovery", L("Reset your password", "پاس ورڈ دوبارہ بنائیں"));
        if (hasCode)
        {
            Notice(L("If the details match, check your email for an 8-digit code. It expires in 10 minutes.", "اگر تفصیلات درست ہیں تو اپنی ای میل میں 8 ہندسوں کا کوڈ دیکھیں۔ یہ 10 منٹ کے لیے کارآمد ہے۔"));
            var code = Field(L("Email code", "ای میل کوڈ"), keyboard: Keyboard.Numeric);
            code.MaxLength = 8;
            var password = CustomerPassword(L("New password (at least 8 characters)", "نیا پاس ورڈ (کم از کم 8 حروف)"));
            Button(L("Save new password", "نیا پاس ورڈ محفوظ کریں"), async () =>
            {
                await api.Call("auth/customer/reset", new { phone, code = code.Text ?? "", password = ReadNewPassword(password) });
                CustomerLogin(false);
                Feedback(L("Password updated. Sign in with your new password.", "پاس ورڈ تبدیل ہو گیا۔ نئے پاس ورڈ سے سائن ان کریں۔"));
            });
            Link(L("Request another code", "نیا کوڈ منگوائیں"), "", () => { CustomerRecovery(false); return Task.CompletedTask; });
        }
        else
        {
            var number = MobileNumberField();
            var email = Field(L("Recovery email", "اکاؤنٹ بحالی کی ای میل"), keyboard: Keyboard.Email);
            Button(L("Send reset code", "کوڈ بھیجیں"), async () =>
            {
                phone = ReadMobileNumber(number);
                await api.Call("auth/customer/recovery", new { phone, email = email.Text ?? "" });
                CustomerRecovery(true);
            });
        }
        Link(L("Back to sign in", "سائن ان پر واپس جائیں"), "", () => { Login(); return Task.CompletedTask; });
    }
}
