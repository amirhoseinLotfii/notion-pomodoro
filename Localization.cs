using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace NotionPomodoro;

public static class Localization
{
    private static readonly Dictionary<string, (string English, string Persian)> Texts = new()
    {
        ["window.main"] = ("Notion Pomodoro", "تایمر پومودورو نوشن"),
        ["shell.brand"] = ("Notion Pomodoro", "پومودورو نوشن"),
        ["shell.tagline"] = ("Focus at your pace", "با ریتم خودت تمرکز کن"),
        ["shell.nav.today"] = ("Today", "امروز"),
        ["shell.nav.tasks"] = ("Tasks", "تسک‌ها"),
        ["shell.nav.timer"] = ("Timer", "تایمر"),
        ["shell.nav.history"] = ("History", "تاریخچه"),
        ["shell.nav.setup"] = ("Setup", "راه‌اندازی"),
        ["shell.nav.settings"] = ("Settings", "تنظیمات"),
        ["shell.nav.selected"] = ("selected", "انتخاب‌شده"),
        ["shell.compacttimer"] = ("Active timer", "تایمر فعال"),
        ["shell.compact.running"] = ("Running", "در حال اجرا"),
        ["shell.compact.paused"] = ("Paused", "متوقف‌شده"),
        ["shell.sidebar.expand"] = ("Expand sidebar", "بازکردن نوار کناری"),
        ["shell.sidebar.collapse"] = ("Collapse sidebar", "جمع‌کردن نوار کناری"),
        ["shell.page.today.title"] = ("Today", "امروز"),
        ["shell.page.today.subtitle"] = ("Your daily focus and tasks.", "تمرکز و تسک‌های روزانهٔ تو."),
        ["shell.page.today.state"] = ("Workspace setup is required", "راه‌اندازی فضای کاری لازم است"),
        ["shell.page.today.description"] = ("Today's tasks will appear here after workspace connection and task sync are ready.", "تسک‌های امروز پس از آماده‌شدن اتصال فضای کاری و همگام‌سازی اینجا نمایش داده می‌شوند."),
        ["shell.page.tasks.title"] = ("Tasks", "تسک‌ها"),
        ["shell.page.tasks.subtitle"] = ("Browse tasks from your connected workspace.", "تسک‌های فضای کاری متصل را ببین."),
        ["shell.page.tasks.state"] = ("Task sync is not connected yet", "همگام‌سازی تسک‌ها هنوز آماده نیست"),
        ["shell.page.tasks.description"] = ("This page will show tasks after the workspace reader and setup flow are ready.", "این صفحه پس از آماده‌شدن راه‌اندازی و خواندن فضای کاری، تسک‌ها را نشان می‌دهد."),
        ["shell.page.history.title"] = ("History", "تاریخچه"),
        ["shell.page.history.subtitle"] = ("Review completed and interrupted sessions.", "نشست‌های کامل و ناتمام را مرور کن."),
        ["shell.page.history.state"] = ("Session history is not connected yet", "تاریخچهٔ نشست‌ها هنوز آماده نیست"),
        ["shell.page.history.description"] = ("This page will show verified sessions after the history sync is implemented.", "این صفحه پس از پیاده‌سازی همگام‌سازی، نشست‌های تأییدشده را نشان می‌دهد."),
        ["shell.page.setup.title"] = ("Workspace setup", "راه‌اندازی فضای کاری"),
        ["shell.page.setup.subtitle"] = ("Connect and prepare your Notion workspace.", "فضای کاری نوشن را وصل و آماده کن."),
        ["shell.page.setup.state"] = ("The new connection flow is not connected yet", "روش جدید اتصال هنوز آماده نیست"),
        ["shell.page.setup.description"] = ("Google sign-in and Notion OAuth will be added in a later implementation step. Current connection settings remain available.", "ورود با Google و اتصال OAuth نوشن در گام بعدی پیاده‌سازی می‌شوند. تنظیمات اتصال فعلی همچنان در دسترس است."),
        ["shell.page.settings.title"] = ("Settings", "تنظیمات"),
        ["shell.page.settings.subtitle"] = ("Choose how the timer and workspace connection work.", "رفتار تایمر و اتصال فضای کاری را تنظیم کن."),
        ["shell.page.settings.state"] = ("Settings are being moved into the app shell", "تنظیمات در حال انتقال به صفحهٔ اصلی برنامه است"),
        ["shell.page.settings.description"] = ("Your current timer and Notion connection options are available in the existing settings window.", "گزینه‌های فعلی تایمر و اتصال نوشن در پنجرهٔ تنظیمات موجود هستند."),
        ["shell.action.setup"] = ("Open setup", "رفتن به راه‌اندازی"),
        ["shell.action.settings"] = ("Open settings", "بازکردن تنظیمات"),
        ["main.heading"] = ("Focus with Notion tasks", "تمرکز با تسک‌های نوشن"),
        ["main.subtitle"] = ("One focus block at a time. Progress is saved to Notion.", "یک بازهٔ تمرکز در هر بار؛ پیشرفتت در نوشن ثبت می‌شود."),
        ["main.connection"] = ("Notion", "اتصال نوشن"),
        ["main.settings"] = ("Settings", "تنظیمات"),
        ["main.days"] = ("Tasks by day", "تسک‌های روز"),
        ["main.previous"] = ("‹ Previous", "روز قبل ‹"),
        ["main.yesterday"] = ("Yesterday", "دیروز"),
        ["main.today"] = ("Today", "امروز"),
        ["main.selectedday"] = ("Selected day", "روز انتخاب‌شده"),
        ["main.next"] = ("Next ›", "› روز بعد"),
        ["main.tasklabel"] = ("Task and assignment", "تسک و واگذاری"),
        ["main.tasktip"] = ("Select an assignment", "واگذاری را انتخاب کن"),
        ["main.load"] = ("Load tasks", "بارگذاری تسک‌ها"),
        ["main.ready"] = ("Ready?", "آماده‌ای؟"),
        ["main.remaining"] = ("Time remaining", "زمان باقی‌مانده"),
        ["main.pomocountempty"] = ("Select a task to see its completed Pomodoros.", "برای دیدن تعداد پومودوروهای کامل‌شده، یک تسک انتخاب کن."),
        ["main.pomocount"] = ("Completed focus Pomodoros: {0}", "پومودوروی تمرکز کامل‌شده: {0}"),
        ["main.pomocountloading"] = ("Loading Pomodoro count…", "در حال بارگذاری تعداد پومودوروها..."),
        ["main.pomocounterror"] = ("Pomodoro count unavailable", "شمارش پومودورو در دسترس نیست"),
        ["main.duration"] = ("Focus {0} min  ·  Break {1} min", "تمرکز {0} دقیقه  ·  استراحت {1} دقیقه"),
        ["main.startfocus"] = ("Start focus", "شروع تمرکز"),
        ["main.startbreak"] = ("Start break", "شروع استراحت"),
        ["main.pause"] = ("Pause", "مکث"),
        ["main.resume"] = ("Resume", "ادامه"),
        ["main.finish"] = ("Finish", "پایان"),
        ["main.skip"] = ("Skip", "ردکردن"),
        ["main.finishhint"] = ("Finish to save the active time for this block.", "با «پایان»، زمان سپری‌شده در نشست ثبت می‌شود."),
        ["main.connecthint"] = ("Connect Notion and load your assignments to begin.", "برای شروع، نوشن را وصل و واگذاری‌ها را بارگذاری کن."),
        ["main.savedhint.connect"] = ("Connect Notion to save focus blocks", "برای ثبت بازه‌ها، نوشن را وصل کن"),
        ["main.savedhint.unchecked"] = ("Token is saved; Notion access has not been verified yet", "توکن ذخیره است؛ دسترسی نوشن هنوز بررسی نشده"),
        ["main.savedhint.connected"] = ("Focus blocks will be saved in {0} mode", "بازه‌ها در حالت {0} ذخیره می‌شوند"),
        ["main.savedhint.failed"] = ("Notion connection or database access needs attention", "اتصال نوشن یا دسترسی دیتابیس نیاز به بررسی دارد"),
        ["main.connected"] = ("Connected to Notion", "نوشن وصل است"),
        ["main.savedtoken"] = ("Token saved · not checked", "توکن ذخیره است · هنوز بررسی نشده"),
        ["main.connectionfailed"] = ("Connection issue", "مشکل در اتصال"),
        ["main.needsconnection"] = ("Connect Notion", "اتصال لازم است"),
        ["main.mode.test"] = ("Test", "آزمایشی"),
        ["main.mode.live"] = ("Live", "واقعی"),
        ["main.loading"] = ("Loading assignments for the selected day…", "در حال خواندن تسک‌های روز انتخاب‌شده از نوشن..."),
        ["main.noassignments"] = ("No active assignments for {0} in {1} mode. Check the date and data mode.", "برای {0} در حالت {1} واگذاری فعالی نیست؛ تاریخ و حالت داده را بررسی کن."),
        ["main.assignmentsloaded"] = ("{0} assignments loaded for {1}.", "{0} واگذاری برای {1} بارگذاری شد."),
        ["main.focusstart"] = ("Select a day and load its tasks before starting focus.", "برای شروع تمرکز، روز موردنظر را انتخاب و تسک‌های آن را بارگذاری کن."),
        ["main.invalidduration"] = ("Set the duration in Settings to a value from 1 to 240 minutes.", "مدت را از تنظیمات روی عددی بین ۱ تا ۲۴۰ دقیقه بگذار."),
        ["main.creating"] = ("Creating a session in Notion…", "در حال ایجاد نشست در نوشن..."),
        ["main.focus"] = ("Focus", "تمرکز"),
        ["main.break"] = ("Break", "استراحت"),
        ["main.periodstarted"] = ("{0} started. The session was saved to Notion.", "{0} شروع شد؛ نشست در نوشن ثبت شد."),
        ["main.finishing"] = ("Updating the session in Notion…", "در حال به‌روزرسانی پایان نشست در نوشن..."),
        ["main.skipped"] = ("This block was skipped and marked Voided in Notion.", "این بازه رد شد و نشست در نوشن با وضعیت Voided ثبت شد."),
        ["main.completedverified"] = ("Session saved and verified in Notion.", "نشست در نوشن ثبت و اعتبارسنجی شد."),
        ["main.completedpending"] = ("Session saved; Notion validation is still pending.", "نشست در نوشن ثبت شد؛ اعتبارسنجی هنوز در انتظار است."),
        ["main.periodstartedwarning"] = ("{0} started, but the assignment status could not be updated: {1}", "{0} شروع شد، اما وضعیت واگذاری به‌روزرسانی نشد: {1}"),
        ["main.opentask"] = ("Open task in Notion", "بازکردن تسک در نوشن"),
        ["main.openfailed"] = ("Could not open the task in your browser: {0}", "بازکردن تسک در مرورگر ناموفق بود: {0}"),
        ["main.recovered"] = ("An unfinished session was restored.", "نشست نیمه‌تمام از اجرای قبل بازیابی شد."),
        ["main.recoveryconfirmtitle"] = ("Resume the saved timer?", "تایمر ذخیره‌شده ادامه پیدا کند؟"),
        ["main.recoveryconfirm"] = ("An unfinished timer was found. Resume it now? Choose No to leave it paused for now.", "یک تایمر نیمه‌تمام پیدا شد. اکنون ادامه پیدا کند؟ اگر «نه» را انتخاب کنی، تایمر فعلاً متوقف می‌ماند."),
        ["main.expired"] = ("The timer ended while the app was closed. Finish or skip the session.", "زمان‌سنج هنگام بسته‌بودن برنامه به پایان رسیده؛ برای ثبت یا ردکردن نشست اقدام کن."),
        ["main.closeconfirmtitle"] = ("Pause timer and close?", "تایمر متوقف و برنامه بسته شود؟"),
        ["main.closeconfirm"] = ("A timer is running. Close Notion Pomodoro and pause it now? You can resume it when you reopen the app.", "یک تایمر در حال اجراست. برنامه بسته و تایمر متوقف شود؟ هنگام بازکردن دوبارهٔ برنامه می‌توانی آن را ادامه بدهی."),
        ["main.closebusy"] = ("Wait for the current operation to finish before closing the app.", "برای بستن برنامه صبر کن عملیات فعلی تمام شود."),
        ["main.settingssaved"] = ("Settings saved.", "تنظیمات ذخیره شد."),
        ["main.connecttoken"] = ("Add your Notion Internal Connection token in Settings.", "برای اتصال، از تنظیمات برنامه توکن Internal Connection نوشن را وارد کن."),
        ["settings.window"] = ("Settings", "تنظیمات"),
        ["settings.heading"] = ("Settings", "تنظیمات تایمر"),
        ["settings.subtitle"] = ("Choose a language, set timer lengths, and manage Notion.", "مدت‌های پیش‌فرض و اتصال نوشن را مدیریت کن."),
        ["settings.language"] = ("Language", "زبان"),
        ["settings.focusgroup"] = ("Timer lengths", "مدت بازه‌ها"),
        ["settings.focushint"] = ("These defaults apply to new blocks.", "این مقدارها برای بازه‌های بعدی استفاده می‌شوند."),
        ["settings.datamode"] = ("Notion data mode", "حالت دادهٔ نوشن"),
        ["settings.modehint"] = ("Test keeps timer data separate from live task assignments. Live writes to real tasks and sessions.", "حالت Test دادهٔ تایمر را از واگذاری‌های واقعی جدا نگه می‌دارد. حالت Live در تسک‌ها و نشست‌های واقعی می‌نویسد."),
        ["settings.mode.test"] = ("Test · isolated data", "Test · دادهٔ آزمایشی"),
        ["settings.mode.live"] = ("Live · real work", "Live · کار واقعی"),
        ["settings.liveconfirmtitle"] = ("Enable Live mode?", "حالت Live فعال شود؟"),
        ["settings.liveconfirm"] = ("Live mode writes sessions and allocations to Notion, links them to the selected assignment and project, and changes a Not Started assignment to In Progress. Continue?", "حالت Live نشست و تخصیص را در نوشن ثبت و به واگذاری و پروژهٔ انتخاب‌شده وصل می‌کند؛ واگذاری Not Started را هم به In Progress تغییر می‌دهد. ادامه می‌دهی؟"),
        ["settings.focus"] = ("Focus · minutes", "تمرکز · دقیقه"),
        ["settings.break"] = ("Break · minutes", "استراحت · دقیقه"),
        ["settings.notion"] = ("Notion connection", "اتصال به نوشن"),
        ["settings.tokenlabel"] = ("Internal Connection token", "توکن Internal Connection"),
        ["settings.tokenname"] = ("Notion connection token", "توکن اتصال نوشن"),
        ["settings.paste"] = ("Import from clipboard", "خواندن از کلیپ‌بورد"),
        ["settings.tokenhint"] = ("A saved token stays hidden. Leave this field blank to keep it.", "توکن ذخیره‌شده پنهان می‌ماند؛ برای نگه‌داشتنش این کادر را خالی بگذار."),
        ["settings.tokenhint.empty"] = ("Enter a token or import one from the clipboard, then save settings.", "توکن را وارد کن یا از کلیپ‌بورد بخوان و بعد تنظیمات را ذخیره کن."),
        ["settings.tokenhint.saved"] = ("A token is saved and hidden. Leave this field blank to keep it, or enter/import a token to replace it.", "توکن ذخیره‌شده پنهان است. برای نگه‌داشتنش کادر را خالی بگذار؛ برای جایگزینی توکن تازه وارد یا از کلیپ‌بورد بخوان."),
        ["settings.tokenhint.ready"] = ("Token ready. Save settings to apply it; the clipboard has been cleared.", "توکن آماده است. برای ثبت، تنظیمات را ذخیره کن؛ کلیپ‌بورد هم پاک شده است."),
        ["settings.logout"] = ("Log out", "خروج از حساب"),
        ["settings.cancel"] = ("Cancel", "انصراف"),
        ["settings.save"] = ("Save settings", "ذخیرهٔ تنظیمات"),
        ["settings.connected"] = ("Connection: token saved on this device", "وضعیت اتصال: توکن روی این دستگاه ذخیره شده است"),
        ["settings.notconnected"] = ("Connection: no token added", "وضعیت اتصال: توکن وارد نشده است"),
        ["settings.tokenready"] = ("Connection: token ready to save", "وضعیت اتصال: توکن آمادهٔ ذخیره است"),
        ["settings.logoutblocked"] = ("Log out after the active timer ends.", "تا پایان بازهٔ فعال، خروج از حساب ممکن نیست."),
        ["settings.noclipboard"] = ("The clipboard does not contain a token.", "کلیپ‌بورد متن توکن ندارد."),
        ["settings.tokenimported"] = ("Token encrypted and clipboard cleared. Save settings to apply it.", "توکن رمزنگاری شد و کلیپ‌بورد پاک شد. برای ثبت، «ذخیرهٔ تنظیمات» را بزن."),
        ["settings.tokenerror"] = ("Could not read or encrypt the token. Try again.", "خواندن یا رمزنگاری توکن ناموفق بود؛ دوباره تلاش کن."),
        ["settings.invalidfocus"] = ("Focus duration must be between 1 and 240 minutes.", "مدت تمرکز باید عددی بین ۱ تا ۲۴۰ دقیقه باشد."),
        ["settings.invalidbreak"] = ("Break duration must be between 1 and 240 minutes.", "مدت استراحت باید عددی بین ۱ تا ۲۴۰ دقیقه باشد.")
    };

    public static string Get(string? language, string key, params object[] args)
    {
        if (!Texts.TryGetValue(key, out var values)) return key;
        var value = language == "fa" ? values.Persian : values.English;
        return args.Length == 0 ? value : string.Format(System.Globalization.CultureInfo.InvariantCulture, value, args);
    }

    public static void Apply(Window window, string? language)
    {
        var isPersian = language == "fa";
        window.FlowDirection = isPersian ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        if (!string.IsNullOrWhiteSpace(window.Uid)) window.Title = Get(language, window.Uid);
        Visit(window);

        void Visit(DependencyObject parent)
        {
            var count = VisualTreeHelper.GetChildrenCount(parent);
            for (var index = 0; index < count; index++)
            {
                var child = VisualTreeHelper.GetChild(parent, index);
                if (child is FrameworkElement element && !string.IsNullOrWhiteSpace(element.Uid))
                {
                    var localized = Get(language, element.Uid);
                    switch (element)
                    {
                        case Window childWindow: childWindow.Title = localized; break;
                        case TextBlock textBlock: textBlock.Text = localized; break;
                        case Button button: button.Content = localized; break;
                    }
                }
                Visit(child);
            }
        }
    }
}
