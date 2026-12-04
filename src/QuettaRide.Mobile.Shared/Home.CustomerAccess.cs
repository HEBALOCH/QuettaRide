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
        Start(signup ? "signup" : "login", signup ? L("Sign up", "اکاؤنٹ بنائیں") : L("Sign in", "سائن ان کریں"));
        ScenicSheet(out var sheet);
        sheet.Add(ScenicTitle(signup ? L("Create account", "اکاؤنٹ بنائیں") : L("Welcome", "خوش آمدید")));
        sheet.Add(new Label { Text = L("Start with your mobile number.", "پہلے اپنا موبائل نمبر درج کریں۔"), TextColor = C("#6B5A3E"), FontSize = 14, HorizontalTextAlignment = TextAlignment.Center });
        var number = ScenicInput("03XX XXXXXXX", phone, Keyboard.Telephone, false, out var box);
        number.TextChanged += (_, e) => phone = e.NewTextValue ?? "";
        sheet.Add(box);
        Task Next()
        {
            phone = ReadMobileNumber(number);
            SignPassword(signup);
            return Task.CompletedTask;
        }
        number.Completed += (_, _) => _ = Run(Next);
        sheet.Add(ScenicGold(L("Next", "آگے"), Next));
        sheet.Add(ScenicLine(signup ? L("Already have an account? Sign in", "پہلے سے اکاؤنٹ ہے؟ سائن ان کریں") : L("Don't have an account? Sign up", "اکاؤنٹ نہیں؟ سائن اپ کریں"),
            () => { SignNumber(!signup); return Task.CompletedTask; }));
        if (showConnection)
        {
            var host = ScenicInput(L("API server", "اے پی آئی سرور"), serverDraft.Length > 0 ? serverDraft : api.Address, Keyboard.Url, false, out var hostBox);
            host.TextChanged += (_, e) => serverDraft = e.NewTextValue ?? "";
            sheet.Add(hostBox);
        }
        else sheet.Add(ScenicLine(L("Connection settings", "کنکشن کی ترتیبات"), () => { showConnection = true; SignNumber(signup); return Task.CompletedTask; }));
    }

    void SignPassword(bool signup)
    {
        Start(signup ? "signup" : "login", signup ? L("Create your password", "پاس ورڈ بنائیں") : L("Welcome back", "خوش آمدید"));
        ScenicSheet(out var sheet);
        sheet.Add(ScenicTitle(signup ? L("Create account", "اکاؤنٹ بنائیں") : L("Welcome back", "خوش آمدید")));
        sheet.Add(new Label { Text = phone, TextColor = C("#1F2937"), FontSize = 16, HorizontalTextAlignment = TextAlignment.Center });
        var password = ScenicInput(L("Password", "پاس ورڈ"), "", Keyboard.Default, true, out var box);
        var eye = new Button { Text = L("Show", "دکھائیں"), TextColor = C("#E0B15A"), BackgroundColor = Colors.Transparent, FontSize = 13, Padding = new Thickness(8, 0) };
        eye.Clicked += (_, _) => { password.IsPassword = !password.IsPassword; eye.Text = password.IsPassword ? L("Show", "دکھائیں") : L("Hide", "چھپائیں"); };
        var row = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
        box.Content = row;
        row.Add(password);
        row.Add(eye, 1, 0);
        sheet.Add(box);
        if (signup) sheet.Add(new Label { Text = L("At least 8 characters. Next you add your details.", "کم از کم 8 حروف۔ پھر باقی تفصیل۔"), TextColor = C("#6B5A3E"), FontSize = 13, HorizontalTextAlignment = TextAlignment.Center });
        async Task Submit()
        {
            var value = signup ? ReadNewPassword(password) : password.Text ?? "";
            if (value.Length == 0) { password.Focus(); throw new Exception(L("Enter your password.", "اپنا پاس ورڈ درج کریں۔")); }
            if (showConnection && serverDraft.Length > 0) api.SetAddress(serverDraft);
            var session = await api.Call("auth/customer/" + (signup ? "signup" : "login"), new { phone, password = value });
            await api.Save(session);
            password.Text = "";
            if (signup) { CustomerAccountDetails(); return; }
            Start("loading", L("Preparing your ride...", "آپ کی سواری تیار ہو رہی ہے..."));
            await Dashboard();
        }
        password.Completed += (_, _) => _ = Run(Submit);
        sheet.Add(ScenicGold(signup ? L("Create account", "اکاؤنٹ بنائیں") : L("Sign in", "سائن ان کریں"), Submit));
        if (!signup)
        {
            var forgot = new Button { Text = L("Forgot password?", "پاس ورڈ بھول گئے؟"), TextColor = C("#E0B15A"), BackgroundColor = Colors.Transparent, TextTransform = TextTransform.None };
            forgot.Clicked += (_, _) => _ = Run(() => { CustomerRecovery(false); return Task.CompletedTask; });
            sheet.Add(forgot);
            sheet.Add(ScenicLine(L("Sign in via SMS (OTP)", "ایس ایم ایس سے سائن ان کریں"), () => { PhoneLogin(); return Task.CompletedTask; }));
        }
        sheet.Add(ScenicLine(L("Change number", "نمبر تبدیل کریں"), () => { SignNumber(signup); return Task.CompletedTask; }));
        if (!signup) sheet.Add(ScenicLine(L("Don't have an account? Sign up", "اکاؤنٹ نہیں ہے؟ سائن اپ کریں"), () => { SignNumber(true); return Task.CompletedTask; }));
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
