using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace NotionPomodoro;

public static class Localization
{
    private static readonly Dictionary<string, (string English, string Persian)> Texts = new()
    {
        ["window.main"] = ("Notion Pomodoro", "پومودوروی نوشن"),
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
        ["shell.page.today.state"] = ("No active assignments today", "امروز واگذاری فعالی نیست"),
        ["shell.page.today.description"] = ("Active assignments for the selected day will appear here.", "واگذاری‌های فعال روز انتخاب‌شده اینجا نمایش داده می‌شوند."),
        ["shell.page.tasks.title"] = ("Tasks", "تسک‌ها"),
        ["shell.page.tasks.subtitle"] = ("Browse tasks from your connected workspace.", "تسک‌های فضای کاری متصل را ببین."),
        ["shell.page.tasks.state"] = ("No active assignments", "واگذاری فعالی نیست"),
        ["shell.page.tasks.description"] = ("Active assignments from the selected Notion data mode will appear here.", "واگذاری‌های فعالِ حالت دادهٔ انتخاب‌شدهٔ نوشن اینجا نمایش داده می‌شوند."),
        ["shell.page.history.title"] = ("History", "تاریخچه"),
        ["shell.page.history.subtitle"] = ("Review completed and interrupted sessions.", "نشست‌های کامل و ناتمام را مرور کن."),
        ["shell.page.history.state"] = ("No sessions yet", "هنوز نشستی ثبت نشده"),
        ["shell.page.history.description"] = ("Recent sessions from the selected Notion data mode will appear here.", "نشست‌های اخیرِ حالت دادهٔ انتخاب‌شدهٔ نوشن اینجا نمایش داده می‌شوند."),
        ["shell.page.setup.title"] = ("Workspace setup", "راه‌اندازی فضای کاری"),
        ["shell.page.setup.subtitle"] = ("Connect and prepare your Notion workspace.", "فضای کاری نوشن را وصل و آماده کن."),
        ["shell.page.setup.state"] = ("Manage your workspace connection", "مدیریت اتصال فضای کاری"),
        ["shell.page.setup.description"] = ("The saved Google and Notion connection is shared across the app.", "اتصال ذخیره‌شدهٔ Google و نوشن در همهٔ صفحه‌های برنامه استفاده می‌شود."),
        ["shell.page.settings.title"] = ("Settings", "تنظیمات"),
        ["shell.page.settings.subtitle"] = ("Choose how the timer and workspace connection work.", "رفتار تایمر و اتصال فضای کاری را تنظیم کن."),
        ["shell.page.settings.state"] = ("Settings are being moved into the app shell", "تنظیمات در حال انتقال به صفحهٔ اصلی برنامه است"),
        ["shell.page.settings.description"] = ("Your current timer and Notion connection options are available in the existing settings window.", "گزینه‌های فعلی تایمر و اتصال نوشن در پنجرهٔ تنظیمات موجود هستند."),
        ["shell.action.setup"] = ("Open setup", "رفتن به راه‌اندازی"),
        ["shell.action.settings"] = ("Open settings", "بازکردن تنظیمات"),
        ["shell.action.refresh"] = ("Refresh", "بارگذاری دوباره"),
        ["shell.data.connect.title"] = ("Connect Notion to view your workspace", "برای دیدن فضای کاری، نوشن را وصل کن"),
        ["shell.data.connect.description"] = ("Connect once in Settings. The saved connection is shared by Today, Tasks, Timer, and History.", "یک‌بار از تنظیمات وصل شو؛ امروز، کارها، زمان‌سنج و تاریخچه از همان اتصال ذخیره‌شده استفاده می‌کنند."),
        ["shell.data.setup.pending.title"] = ("Preparing your Notion workspace", "در حال آماده‌سازی فضای کاری نوشن"),
        ["shell.data.setup.pending.description"] = ("The app will create and verify its required databases in your connected workspace.", "برنامه پایگاه‌داده‌های لازم را در فضای کاری متصل‌شده می‌سازد و بررسی می‌کند."),
        ["shell.data.loading.title"] = ("Loading from Notion…", "در حال خواندن از نوشن..."),
        ["shell.data.loading.description"] = ("Using the saved workspace connection.", "از اتصال ذخیره‌شدهٔ فضای کاری استفاده می‌شود."),
        ["shell.data.error.title"] = ("Could not load workspace data", "خواندن اطلاعات فضای کاری ناموفق بود"),
        ["shell.data.empty.today.title"] = ("No active assignments for this day", "برای این روز واگذاری فعالی نیست"),
        ["shell.data.empty.today.description"] = ("Try another date or review all active assignments in Tasks.", "تاریخ دیگری را انتخاب کن یا همهٔ واگذاری‌های فعال را در کارها ببین."),
        ["shell.data.empty.tasks.title"] = ("No active assignments", "واگذاری فعالی نیست"),
        ["shell.data.empty.tasks.description"] = ("There are no active assignments in the selected data mode.", "در حالت دادهٔ انتخاب‌شده واگذاری فعالی وجود ندارد."),
        ["shell.data.empty.history.title"] = ("No sessions found", "نشستی پیدا نشد"),
        ["shell.data.empty.history.description"] = ("Completed, interrupted, and running sessions will appear here.", "نشست‌های کامل، ردشده و در حال اجرا اینجا نمایش داده می‌شوند."),
        ["shell.data.caption.loading"] = ("Connecting to Notion…", "در حال اتصال به نوشن..."),
        ["shell.data.caption.count"] = ("{0} items · {1} mode", "{0} مورد · حالت {1}"),
        ["shell.data.loaded"] = ("Loaded {0} items for {1}.", "{0} مورد برای {1} بارگذاری شد."),
        ["shell.data.mode.test"] = ("Test", "آزمایشی"),
        ["shell.data.mode.live"] = ("Live", "واقعی"),
        ["shell.data.date.unknown"] = ("Date not set", "بدون تاریخ"),
        ["shell.data.minutes.unknown"] = ("—", "—"),
        ["shell.data.minutes.details"] = ("Goal {0} min · active {1} min", "هدف {0} دقیقه · فعال {1} دقیقه"),
        ["shell.data.status.notstarted"] = ("Not started", "شروع‌نشده"),
        ["shell.data.status.inprogress"] = ("In progress", "در حال انجام"),
        ["shell.data.status.done"] = ("Done", "انجام‌شده"),
        ["shell.data.status.cancelled"] = ("Cancelled", "لغوشده"),
        ["shell.data.status.completed"] = ("Completed", "کامل‌شده"),
        ["shell.data.status.voided"] = ("Interrupted / skipped", "ناتمام / ردشده"),
        ["shell.data.status.running"] = ("Running", "در حال اجرا"),
        ["shell.data.status.interrupted"] = ("Interrupted", "ناتمام"),
        ["shell.data.sync.pending"] = ("{0} pending sync", "{0} در انتظار همگام‌سازی"),
        ["shell.data.sync.reconciliation"] = ("{0} need reconciliation", "{0} نیازمند بررسی تطبیق"),
        ["shell.data.filter.empty.title"] = ("No sessions match this filter", "هیچ نشستی با این صافی هم‌خوان نیست"),
        ["shell.data.filter.empty.description"] = ("Choose another status to see more sessions.", "وضعیت دیگری را انتخاب کن تا نشست‌های بیشتری ببینی."),
        ["shell.history.filter.all"] = ("All", "همه"),
        ["shell.history.filter.completed"] = ("Completed", "کامل‌شده"),
        ["shell.history.filter.interrupted"] = ("Interrupted", "ناتمام"),
        ["shell.history.filter.voided"] = ("Skipped", "ردشده"),
        ["shell.data.session.focus"] = ("Focus", "تمرکز"),
        ["shell.data.session.break"] = ("Break", "استراحت"),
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
        ["main.interruptedsynced"] = ("The unfinished session was saved as Interrupted in Notion.", "نشست نیمه‌تمام با وضعیت Interrupted در نوشن ثبت شد."),
        ["main.interruptedqueued"] = ("The unfinished session is saved locally and will sync to Notion when the connection returns.", "نشست نیمه‌تمام محلی ذخیره شد و با بازگشت اتصال در نوشن ثبت می‌شود."),
        ["main.cachedassignments"] = ("Notion is unreachable. Showing the last saved assignments for this day.", "دسترسی به نوشن ممکن نیست؛ آخرین واگذاری‌های ذخیره‌شدهٔ این روز نمایش داده می‌شود."),
        ["main.syncqueueflushed"] = ("{0} pending session update(s) were synced to Notion.", "{0} به‌روزرسانی در انتظار نشست در نوشن ثبت شد."),
        ["main.recoveryconfirmtitle"] = ("Resume the saved timer?", "تایمر ذخیره‌شده ادامه پیدا کند؟"),
        ["main.recoveryconfirm"] = ("An unfinished timer was found. Resume it now? Choose No to leave it paused for now.", "یک تایمر نیمه‌تمام پیدا شد. اکنون ادامه پیدا کند؟ اگر «نه» را انتخاب کنی، تایمر فعلاً متوقف می‌ماند."),
        ["main.expired"] = ("The timer ended while the app was closed. Finish or skip the session.", "زمان‌سنج هنگام بسته‌بودن برنامه به پایان رسیده؛ برای ثبت یا ردکردن نشست اقدام کن."),
        ["main.closeconfirmtitle"] = ("Pause timer and close?", "تایمر متوقف و برنامه بسته شود؟"),
        ["main.closeconfirm"] = ("A timer is running. Close Notion Pomodoro and pause it now? You can resume it when you reopen the app.", "یک تایمر در حال اجراست. برنامه بسته و تایمر متوقف شود؟ هنگام بازکردن دوبارهٔ برنامه می‌توانی آن را ادامه بدهی."),
        ["main.closebusy"] = ("Wait for the current operation to finish before closing the app.", "برای بستن برنامه صبر کن عملیات فعلی تمام شود."),
        ["main.settingssaved"] = ("Settings saved.", "تنظیمات ذخیره شد."),
        ["main.signedout"] = ("Signed out. The saved Notion connection remains available.", "از نشست خارج شدی؛ اتصال ذخیره‌شدهٔ نوشن باقی ماند."),
        ["main.oauthackpending"] = ("The connection is saved. The server cleanup acknowledgement will retry when needed.", "اتصال ذخیره شد؛ تأیید پاک‌سازی سرور در فرصت بعدی دوباره انجام می‌شود."),
        ["main.revokesavedfailed"] = ("Notion confirmed revocation, but local cleanup could not be saved. The old local credentials remain on this device.", "نوشن لغو دسترسی را تأیید کرد، اما پاک‌سازی محلی ذخیره نشد؛ اطلاعات قبلی روی این دستگاه باقی مانده است."),
        ["main.oauthsignin"] = ("Google sign-in needs attention. Reconnect Google and Notion from Settings.", "ورود Google نیاز به بررسی دارد؛ از تنظیمات Google و نوشن را دوباره وصل کن."),
        ["main.oauthreconnect"] = ("The Notion connection needs to be reconnected from Settings. Existing local credentials are kept until a replacement is saved.", "اتصال نوشن باید از تنظیمات دوباره برقرار شود؛ اطلاعات محلی قبلی تا ذخیرهٔ جایگزین حفظ می‌شوند."),
        ["main.oauthrefreshpending"] = ("Notion is still processing the token refresh. Try again later; the current saved credentials are kept.", "نوشن هنوز در حال پردازش توکن تازه‌سازی است. بعداً دوباره تلاش کن؛ اطلاعات ذخیره‌شدهٔ فعلی حفظ می‌شوند."),
        ["main.oautherror"] = ("The secure connection could not be completed. Check the OAuth setup and try again.", "اتصال امن کامل نشد؛ تنظیمات OAuth را بررسی و دوباره تلاش کن."),
        ["main.oauthconfigure"] = ("Set workerBaseUrl and googleDesktopClientId in this file, then reopen Settings:\n{0}", "مقدارهای workerBaseUrl و googleDesktopClientId را در این فایل وارد کن و تنظیمات را دوباره باز کن:\n{0}"),
        ["main.connecttoken"] = ("Add your Notion Internal Connection token in Settings.", "برای اتصال، از تنظیمات برنامه توکن Internal Connection نوشن را وارد کن."),
        ["settings.window"] = ("Settings", "تنظیمات"),
        ["settings.heading"] = ("Settings", "تنظیمات تایمر"),
        ["settings.subtitle"] = ("Choose a language, set timer lengths, and manage Notion.", "مدت‌های پیش‌فرض و اتصال نوشن را مدیریت کن."),
        ["settings.language"] = ("Language", "زبان"),
        ["settings.language.english"] = ("English", "انگلیسی"),
        ["settings.language.persian"] = ("Persian", "فارسی"),
        ["settings.theme"] = ("Theme", "پوسته"),
        ["settings.theme.system"] = ("System", "مطابق سیستم"),
        ["settings.theme.light"] = ("Light", "روشن"),
        ["settings.theme.dark"] = ("Dark", "تیره"),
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
        ["settings.connectoauth"] = ("Connect Google and Notion", "اتصال گوگل و نوشن"),
        ["settings.revoke"] = ("Revoke Notion access and forget locally", "لغو دسترسی نوشن و پاک کردن اتصال از این دستگاه"),
        ["settings.forgetlocal"] = ("Forget connection on this device", "پاک کردن اتصال از این دستگاه"),
        ["settings.logout"] = ("Sign out and keep connection", "خروج با حفظ اتصال"),
        ["settings.cancel"] = ("Cancel", "انصراف"),
        ["settings.save"] = ("Save settings", "ذخیرهٔ تنظیمات"),
        ["settings.connected"] = ("Connection: token saved on this device", "وضعیت اتصال: توکن روی این دستگاه ذخیره شده است"),
        ["settings.connected.oauth"] = ("Google and Notion are connected to {0}.", "Google و نوشن به فضای «{0}» وصل هستند."),
        ["settings.notconnected"] = ("Connection: no token added", "وضعیت اتصال: توکن وارد نشده است"),
        ["settings.connectionfailed"] = ("Connection failed — check your network and reconnect.", "اتصال ناموفق بود — شبکه را بررسی کن و دوباره وصل شو."),
        ["settings.appearance"] = ("Appearance", "ظاهر برنامه"),
        ["settings.appearancehint"] = ("Language and theme apply immediately.", "زبان و پوسته بلافاصله اعمال می‌شوند."),
        ["settings.logoutblocked"] = ("Connection changes are disabled while a timer is active.", "تا پایان بازهٔ فعال، تغییر اتصال ممکن نیست."),
        ["settings.oauth.configure"] = ("Set workerBaseUrl and googleDesktopClientId in this file, then reopen Settings:\n{0}", "مقدارهای workerBaseUrl و googleDesktopClientId را در این فایل وارد کن و تنظیمات را دوباره باز کن:\n{0}"),
        ["settings.oauth.ready"] = ("Connection received. Save settings to store it securely on this device.", "اتصال دریافت شد. برای ذخیرهٔ امن روی این دستگاه، «ذخیرهٔ تنظیمات» را بزن."),
        ["settings.oauth.error"] = ("The OAuth connection could not be completed. Check the configuration and try again.", "اتصال OAuth کامل نشد. تنظیمات را بررسی کن و دوباره تلاش کن."),
        ["settings.oauth.cancelled"] = ("The connection was cancelled. Existing credentials are unchanged.", "اتصال لغو شد؛ اطلاعات قبلی بدون تغییر باقی ماند."),
        ["settings.oauth.revokeconfirmtitle"] = ("Revoke Notion access?", "دسترسی نوشن لغو شود؟"),
        ["settings.oauth.revokeconfirm"] = ("Notion will be asked to revoke this connection. Local credentials are removed only after the server confirms the revocation.", "از نوشن درخواست لغو این اتصال می‌شود. اطلاعات محلی فقط پس از تأیید موفق سرور پاک خواهد شد."),
        ["settings.oauth.revoking"] = ("Waiting for Notion to confirm revocation…", "در انتظار تأیید لغو دسترسی از نوشن…"),
        ["settings.oauth.revokeerror"] = ("Remote revocation was not confirmed. Local credentials are still saved. You can choose Forget local connection separately.", "لغو دسترسی از راه دور تأیید نشد و اطلاعات محلی حفظ شد. اگر می‌خواهی، جداگانه «پاک‌کردن اتصال محلی» را انتخاب کن."),
        ["settings.oauth.revokeok"] = ("Notion confirmed revocation. The local connection will now be removed.", "نوشن لغو دسترسی را تأیید کرد؛ اتصال محلی هم پاک می‌شود."),
        ["settings.oauth.forgetconfirmtitle"] = ("Forget this local connection?", "اتصال محلی پاک شود؟"),
        ["settings.oauth.forgetconfirm"] = ("This removes the saved Google and Notion credentials from this app. It does not revoke access at Notion.", "اطلاعات ذخیره‌شدهٔ Google و نوشن از این برنامه پاک می‌شود؛ این کار دسترسی را در نوشن لغو نمی‌کند."),
        ["settings.oauth.forgetok"] = ("Local connection data was removed.", "اطلاعات اتصال محلی پاک شد."),
        ["settings.invalidfocus"] = ("Focus duration must be between 1 and 240 minutes.", "مدت تمرکز باید عددی بین ۱ تا ۲۴۰ دقیقه باشد."),
        ["settings.invalidbreak"] = ("Break duration must be between 1 and 240 minutes.", "مدت استراحت باید عددی بین ۱ تا ۲۴۰ دقیقه باشد."),
        ["settings.completionsound"] = ("Play a sound when a block completes", "پس از پایان هر بازه صدا پخش شود."),
        ["settings.focusplan"] = ("Suggest a focus plan from my tasks (preview, no external service yet)", "پیشنهاد برنامهٔ تمرکز از تسک‌های من (پیش‌نمایش؛ هنوز سرویس بیرونی ندارد).")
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

        // The visual tree alone misses page content that has never been
        // rendered (e.g. a route hidden since startup), so also walk the
        // logical tree, which contains all parsed XAML regardless of
        // visibility or render state.
        VisitLogical(window);

        void Localize(FrameworkElement element)
        {
            var localized = Get(language, element.Uid);
            switch (element)
            {
                case Window childWindow: childWindow.Title = localized; break;
                case TextBlock textBlock: textBlock.Text = localized; break;
                case Button button: button.Content = localized; break;
                case CheckBox checkBox: checkBox.Content = localized; break;
                case ComboBoxItem comboBoxItem: comboBoxItem.Content = localized; break;
            }
        }

        void Visit(DependencyObject parent)
        {
            var count = VisualTreeHelper.GetChildrenCount(parent);
            for (var index = 0; index < count; index++)
            {
                var child = VisualTreeHelper.GetChild(parent, index);
                if (child is FrameworkElement element && !string.IsNullOrWhiteSpace(element.Uid))
                {
                    Localize(element);
                }
                Visit(child);
            }
        }

        void VisitLogical(DependencyObject parent)
        {
            foreach (var child in LogicalTreeHelper.GetChildren(parent))
            {
                if (child is not DependencyObject dependencyObject) continue;
                if (child is FrameworkElement element && !string.IsNullOrWhiteSpace(element.Uid))
                {
                    Localize(element);
                }
                VisitLogical(dependencyObject);
            }
        }
    }
}
