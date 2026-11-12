# ریسک‌ها، پرسش‌های باز و محدودیت‌های بررسی

وضعیت‌ها: **Open** یعنی پاسخ/مدرک هنوز لازم است؛ **Proposed** یعنی راه پیشنهادی برای بازبینی است؛ **Blocked** یعنی ادعای آماده‌بودن یا اجرای امن بدون رفع مورد ممکن نیست. شدت P0/P1/P2 در این جدول اولویت پیشنهادی این طرح است.

## ریسک‌ها و بازدارنده‌ها

| ID | اولویت/وضعیت | موضوع | شاهد و اثر | اقدام پیشنهادی |
|---|---|---|---|---|
| R-01 | P0 / Blocked | migration schema آماده نیست | inventory ساختاری است؛ تنظیمات دقیق فرمول، rollup، گزینه‌ها، view layout، filter و sort را ندارد | پیش از provisioning، منبع کامل schema و payloadهای موردنیاز را بساز و در workspace آزمایشی خالی validate کن |
| R-02 | P0 / Open | ۱۵ auto_increment_id | API رسمی property را با unique_id مدل می‌کند؛ prefix و قابلیت ساخت دقیق برای این schema هنوز آزمایش نشده | نگاشت هر Record ID و prefix را مستند و readback آزمایش کن |
| R-03 | P0 / Open | form_editor | چهار view با این connector type وجود دارد؛ معادل رسمی form ممکن است تنظیمات متفاوتی داشته باشد | قابلیت/محدودیت رسمی و بازسازی هر فرم را جداگانه بررسی کن |
| R-04 | P0 / Blocked | duplicate در create با پاسخ timeoutشده | inventory/API reference در این بررسی idempotency key قابل اتکای create را اثبات نمی‌کند | operation ID قابل-query یا مکانیزم رسمی equivalent طراحی کن؛ تا آن زمان timeout را reconciliation-required نگه دار |
| R-05 | P0 / Open | manifest بین دستگاه‌ها | local-only ID manifest نصب دوباره/دستگاه دوم را پوشش نمی‌دهد؛ metadata backend یا marker در Notion تصمیم نشده | محل پایدار شناسه‌ها و مالکیت را انتخاب کن؛ بدون آن reuse چنددستگاهی را وعده نده |
| R-06 | P0 / Partial | OAuth عملیاتی | Cloudflare Workers + D1 و قرارداد API نسخهٔ ۱ پذیرفته شده و Worker محلی endpointهای session/Notion/refresh/revoke دارد؛ registration، host/callback واقعی، Worker secrets، deploy و اتصال WPF باقی‌اند | اول اتصال Windows را به قرارداد محلی ببند؛ برای استفادهٔ زنده OAuth clientها و resourceهای Cloudflare را جداگانه پیکربندی و با رفتار واقعی Notion اعتبارسنجی کن؛ secret در client ممنوع |
| R-07 | P0 / Open | workspace ownership | ساخت در Private تأیید شده؛ reuse نیازمند ID و اعتبارسنجی مالکیت است | مکانیزم مالکیت قابل‌اعتماد و تست حساب/Workspace متصل را اثبات کن؛ name-only هرگز کافی نیست |
| R-08 | P1 / Open | migration با customizations | relation/formula/viewهای کاربر ممکن است بعد از نسخهٔ قبلی تغییر کرده باشند | baseline/fingerprint افزایشی بساز؛ mismatch را گزارش کن و حذف/rename خودکار نکن |
| R-09 | P1 / Open | آفلاین و token refresh | cache/queue رمزگذاری و sync idempotent لازم است؛ قرارداد انقضا/refresh و raceها بسته نشده | ADR-002 و ADR-005؛ آزمون expiration، reconnect، revoke و crash |
| R-10 | P1 / Partial | lifecycle و ساعت سیستم | شمارش runtime تایمر monotonic است؛ close با تأیید/checkpoint انجام می‌شود و startup برای resume prompt می‌دهد. اگر کاربر decline کند، status interrupted هنوز به Notion sync نمی‌شود. `EndAt` برای recovery، Sleep/Wake و power loss در Windows اعتبارسنجی نشده‌اند | قرارداد Status را ببند و decline را به interrupted وصل کن؛ checkpoint برای Sleep/Wake بساز؛ timestamp دیواری را فقط برای recovery/report نگه دار و crash/resume را در lifecycle واقعی بررسی کن |
| R-11 | P1 / Open | تغییر ناخواستهٔ Task | کد فعلی Live، assignment با وضعیت Not Started را به In Progress می‌برد؛ هدف جدید read-only است | قرارداد read-only را معیار پذیرش قرار بده و رفتار موجود را در طراحی آینده اصلاح کن |
| R-12 | P1 / Open | تغییر وضعیت interrupted | کد فعلی stop را Completed و skip را Voided ثبت می‌کند؛ مقدار interrupted هدف در schema فعلی/مرجع باید وجود داشته باشد | گزینهٔ Status در Sessions و فرمول‌های وابسته را readback کن؛ schema migration را تصویب/تطبیق بده |
| R-13 | P1 / Open | نصب و update | مخزن single-file portable را توصیف می‌کند؛ installer، signing، کانال update و rollback تعریف نشده‌اند | ADR عرضه با معیارهای امضا، approval، خاموش‌کردن update و rollback تهیه شود |
| R-14 | P2 / Open | جزئیات visual | عدد token، breakpoint، برند رنگ و صدای نهایی تعیین نشده‌اند | پیشنهادها را جدا از تصمیم محصول نگه دار؛ design review بعدی |
| R-15 | P2 / Open | Android | framework تعمداً انتخاب نشده است؛ Java/adb نصب بودن، تصمیم معماری را عوض نمی‌کند | پس از Windows با مقایسهٔ نیاز واقعی تصمیم بگیر |
| R-16 | P1 / Partial | وضعیت مهارت‌ها | گزارش قبلی از ۸ custom، ۵۶ دانلود، ۳۹ فعال و ۱۷ قرنطینه می‌گوید؛ گزارش خام دیگر صفر دانلود/نصب و DNS failure می‌گوید. نمونهٔ Codex workflow به‌دلیل 401 تکمیل نشده. اکنون چهار مهارت رسمی user-level نصب و فایلشان تأیید شده، اما activation در turn بعد هنوز راستی‌آزمایی نشده است | گزارش‌های قبلی را جدا نگه دار؛ نصب جدید فقط در 24_SKILLS_RESEARCH_AND_INSTALLATION.md ثبت شده. وضعیت ۸ مهارت custom پروژه همچنان Unknown است |
| R-17 | P1 / Not run | build/test | پروژه net10.0-windows است؛ در بررسی قبلی SDK هدف موجود نبود و اجرای build/test نیز صریحاً درخواست نشده است | اجرای بعدی فقط با درخواست صریح و SDK هدف؛ test source را pass اعلام نکن |

## پرسش‌های معماری واقعاً باز

1. کدام domain/callback ثابت برای Worker ثبت می‌شود و Google Desktop client و Notion integration با چه تنظیمات نهایی ساخته می‌شوند؟ انتخاب میزبان و قرارداد API مشخص است.
2. manifest IDهای ۲۹ source و ۸۲ view چگونه بین نصب مجدد و دستگاه دوم بازیابی می‌شود، بدون ساخت سرویس syncِ دادهٔ کاربر؟
3. برای create که server پذیرفته ولی response گم شده، operation ID در Notion کجا ذخیره/query می‌شود؟ آیا property افزایشیِ app-owned پذیرفته می‌شود؟
4. کدام source schema کامل به‌عنوان migration source استفاده می‌شود تا filter/sort/formula/rollup/view layout عیناً قابل‌بازسازی باشد؟
5. ۱۵ ID و چهار form_editor به کدام نوع و config رسمی Notion نگاشت می‌شوند؟
6. آیا وضعیت interrupted در تمام schemaهای هدف مجاز است؟ اگر نه، migration افزایشی دقیق چیست؟
7. signing/update channel و rollback Windows installer چه قرارداد و مالک عملیاتی دارد؟
8. کدام token/settings/cache cipher/store برای .NET/WPF انتخاب می‌شود و رفتار backup/revocation چیست؟
9. چه آیکون، صدا، contrast target و breakpointهایی در design review نهایی می‌شوند؟
10. Android پس از Windows: native stack یا گزینهٔ دیگر؟ فعلاً هیچ گزینه‌ای انتخاب نشده است.

## محدودیت‌های واقعی محیط و وضعیت منابع

- سیستم بررسی Windows؛ PowerShell 7.6.9.
- dotnet در C:\Program Files\dotnet\dotnet.exe موجود است؛ --list-sdks خالی و runtime نصب‌شده 8.0.13 است. پروژه net10.0-windows است؛ build/test اجرا نشده است.
- Android SDK platform-tools/adb 34.0.1 و Java 8.0.471 دیده شد؛ برای انتخاب Android framework یا build کافی تلقی نمی‌شود.
- Repository در مسیر C:\Users\Ziprin\Desktop\vibe\notion-pomodoro به‌صورت clone تازه ساخته شد؛ branch main و HEAD برابر d96890a88755d56e66aeaf346aa2966d158cb1d4 است.
- پیش از افزودن این مستندات clone تمیز بود؛ پس از آن، فقط فایل‌های PROJECT_HANDOFF افزوده شده‌اند.
- مسیر قبلی /workspace/notion-pomodoro در این محیط وجود نداشت؛ منبع GitHub و تمام ۱۷ سند Drive باز شدند.
- محتواهای Product Discovery، ممیزی schema، گزارش مهارت و routing در Drive خوانده شدند. منبع schema فقط ساختاری است، نه payload migration.
- هیچ Notion record خوانده یا نوشته نشد؛ صرفاً اسناد handoff و ساختار فهرست Drive خوانده شدند. هیچ تغییر GitHub یا انتشار انجام نشد.
- در این بررسی چهار مهارت رسمی user-level نصب شدند؛ activation در turn بعد هنوز اثبات نشده است. هشت مهارت custom پروژه از Drive دوباره نصب نشدند و وجود/activation آن‌ها در این clone اثبات نشده است.

## تضاد پیاده‌سازی با هدف که قبل از کدنویسی باید در قرارداد حل شود

| مورد | وضعیت baseline | هدف تأییدشده | مرجع |
|---|---|---|---|
| ورود | token Internal در Settings | Google sign-in + OAuth جداگانه Notion | README.fa.md:11-13؛ REQ-AUTH-* |
| دیتابیس | پنج source ID در NotionClient ثابت | ساختار کامل هر workspace با IDهای آن کاربر | NotionClient.cs:10-15؛ REQ-DB-001/002 |
| UI mode | Test/Live picker و نوشتن Live | Live-only در UI | SettingsWindow.xaml:34؛ README.fa.md:28-29؛ REQ-DB-003 |
| Focus | انتخاب Task اجباری | Task اختیاری | MainWindow.xaml.cs:152-158؛ REQ-TASK-002 |
| Task status | Live شروع Focus می‌تواند Status را تغییر دهد | Taskها read-only | MainWindow.xaml.cs:183-186؛ NotionClient.cs:260-269؛ REQ-DATA-001 |
| Session status | Finished => Completed، skip => Voided | ناتمام => interrupted | NotionClient.cs:219-227؛ REQ-SESSION-002 |
| Break relation | allocation فعلی بدون relation Task/Project | Break Task Focus قبلی را به ارث می‌برد | NotionClient.cs:196-215؛ REQ-SESSION-001 |
| Local security | token و settings/timer-state با DPAPI؛ cache/queue هنوز نیست | token/cache/queue رمزگذاری‌شده | ADR-002؛ `SettingsStore` و `WindowsDpapiDataProtector`؛ REQ-OFF-001 |
| Close/reopen | close بی‌هشدار pause می‌کند؛ reopen dialog تأیید ندارد؛ اگر state غیرpaused باشد auto-resume می‌شود | هشدار close، توقف، سپس recovery prompt | MainWindow.xaml.cs:424-435, 395-420؛ REQ-LIFE-001/002 |
| Shell/delivery | پنجرهٔ تایمر و portable single-file | Today/Tasks/Timer/History/Setup/Settings + installer/update | README.fa.md:1-7؛ REQ-PLAT-002/REL-001 |

در ممیزی baseline کد منبع تغییر نکرده بود. پس از آغاز اجرا در ۱۲ نوامبر ۲۰۲۶، `Domain/Timer/MonotonicCountdown.cs` برای شمارش زمان runtime افزوده شد و `MainWindow.xaml.cs` از آن استفاده می‌کند. همچنین پوستهٔ ناوبری آغازین به `MainWindow.xaml` و `App.xaml` اضافه شد، متن‌های مسیرها در `Localization.cs` قرار گرفتند و `Presentation/Navigation/ShellRoute.cs` مسیرها را مشخص می‌کند. `App.OnStartup` اکنون `SettingsStore`، `WindowsDpapiDataProtector`، `TimeProvider.System` و `NotionWorkspaceClientFactory` را می‌سازد؛ `MainWindow` از قراردادهای `ISettingsStore`، `ITokenProtector` و `INotionWorkspaceClient` استفاده می‌کند. قالب DPAPI توکن حفظ شده و settings/timer-state با envelope نسخه‌دار رمزگذاری می‌شوند؛ فایل‌های plaintext قدیمی پس از parse موفق اتمیک مهاجرت می‌کنند. خطای امن storage هنگام شروع به کاربر نشان داده می‌شود و فایل اصلی حفظ می‌شود. نرمال‌سازی Data Mode همچنان به `NotionClient` وابسته است. Today/Tasks/History/Setup/Settings فعلاً نمای scaffold هستند؛ Timer نمای قدیمی را نگه می‌دارد و مسیر Settings پنجرهٔ تنظیمات موجود را باز می‌کند. build/test اجرا نشده‌اند؛ SDK .NET 10 در بررسی قبلی موجود نبود و اجرای آزمون نیز جداگانه درخواست نشده است. بازیابی پس از crash هنوز از timestamp دیواری `EndAt` استفاده می‌کند.

