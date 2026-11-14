# نقشهٔ اجرایی Notion Pomodoro

وضعیت: **اجرا آغاز شده است**؛ پیش‌بررسی فاز ۰ انجام شد، برش مستقل شمارش monotonic تایمر پیاده‌سازی شد و پوستهٔ اولیهٔ WPF با مسیرهای اصلی ساخته شد. این سند ترتیب، وابستگی، شروع و پایان هر فاز را مشخص می‌کند.

## قاعدهٔ شروع

پس از فرمان صریح «شروع کن»، اجرای کار مجاز است. همچنان:
- build/test فقط وقتی اجرا می‌شود که کاربر اجرای اعتبارسنجی را صریحاً بخواهد؛ وجود تست در مخزن به معنی اجازهٔ اجرای آن نیست.
- نوشتن در Notion فقط در workspace آزمایشی و پس از اجازهٔ روشن برای write انجام می‌شود؛ Notion Live واقعی یا دادهٔ شخصی دست‌نخورده می‌ماند.
- کاربر در ۱۲ نوامبر ۲۰۲۶ مجوز داده است هر بخش کامل‌شده با commit جداگانه به شاخهٔ جاری push شود. PR، installer واقعی و release همچنان مجوز جدا می‌خواهند.
- فایل‌های handoff و تغییر محلی موجود پیش از هر کار دوباره بررسی و حفظ می‌شوند.
- scope تصمیم‌های تأییدشده را دوباره باز نمی‌کند؛ فقط blockerهای واقعی پرسیده می‌شوند.

## وضعیت اجرای فعلی — ۱۴ نوامبر ۲۰۲۶

- فاز ۰: در پیش‌بررسی اولیه مسیر، شاخه، HEAD، وضعیت Git، فایل‌های راهنما و محیط بررسی شد؛ HEAD پایه `d96890a88755d56e66aeaf346aa2966d158cb1d4` بود.
- پس از بخش handoff و پوسته، commit `48be1adde4e5bf0b90cf9991f92d67579057c4d2` روی `main` push و با `origin/main` تطبیق داده شد.
- wiring آغازین composition root در commit `e941b99c88bc62211a50841e9311a86bda2d4d87` نیز روی `main` push و تأیید شد.
- رابط Notion در commit `7b1af27e250c93dac1abe260c64ddb420d05e026` روی `main` push و تأیید شد.
- مرز storage و محافظت DPAPI در commit `bf7c0813ce11ca11b43a3199514b0dfa6a40fc43` روی `main` push و با `origin/main` تطبیق داده شد.
- محیط: پروژه `net10.0-windows` است؛ SDK نسخهٔ `10.0.404` فقط به‌صورت محلی در `.tools/dotnet` قرار دارد. انتشار self-contained نسخهٔ `Release/win-x64` موفق شد و برنامه برای حساب کاربری نصب و به Start Menu افزوده شد. برنامه اجرا نشده و typecheck/تست‌ها اجرا نشده‌اند.
- برش مستقل آغازشده: `Domain/Timer/MonotonicCountdown.cs` شمارش runtime را با timestamp monotonic انجام می‌دهد؛ `MainWindow.xaml.cs` شروع، مکث، ادامه، پایان و خروج را به آن وصل می‌کند.
- بستن هنگام تایمر فعال اکنون تأیید می‌خواهد؛ Cancel تایمر را ادامه می‌دهد، و خروج فقط پس از checkpoint موفق انجام می‌شود. شکست checkpoint پنجره را باز نگه می‌دارد و شمارش را از زمان باقی‌مانده ادامه می‌دهد. در startup تایمر خودکار ادامه نمی‌یابد و کاربر دربارهٔ resume تصمیم می‌گیرد؛ ثبت decline به‌عنوان interrupted به قرارداد Status وابسته است. Sleep/Wake همچنان باقی است.
- پوستهٔ آغازین فاز ۲: مسیرهای Today/Tasks/Timer/History/Setup/Settings، نوار کناری جمع‌شونده با چینش RTL، حالت انتخاب‌شده و نشانگر تایمر در نوار کناری اضافه شدند. Timer به نمای فعلی وصل است؛ Today/Tasks/History/Setup هنوز برای دادهٔ اختصاصی‌شان scaffold هستند. پنجرهٔ Settings اکنون جریان محلی Google و Notion OAuth را نیز دارد. خواندن assignmentها فقط پس از ورود به Timer انجام می‌شود.
- مسیر Settings فعلاً پنجرهٔ تنظیمات موجود را از CTA باز می‌کند؛ جداسازی ViewModel و لایه‌های Application/Infrastructure هنوز انجام نشده است.
- ترکیب وابستگی‌های آغازین: `App.OnStartup` اکنون `SettingsStore`، `WindowsDpapiDataProtector`، `TimeProvider.System` و `NotionWorkspaceClientFactory` را می‌سازد و تزریق می‌کند. `MainWindow` برای storage و token protection به `ISettingsStore`/`ITokenProtector` و برای Notion به `INotionWorkspaceClient` وابسته است. فرمت قبلی DPAPI توکن حفظ شده؛ settings و timer-state در envelope نسخه‌دار DPAPI محافظت می‌شوند و فایل‌های JSON قدیمی پس از خواندن موفق به‌صورت اتمیک مهاجرت می‌کنند. خطای storage هنگام شروع پیام روشن می‌دهد و فایل اصلی را حفظ می‌کند. cache/queue هنوز پیاده نشده‌اند. نرمال‌سازی Data Mode هنوز از `NotionClient` فراخوانی می‌شود و مرزهای کامل لایه‌ای باقی مانده‌اند.
- قرارداد OAuth نسخهٔ ۱ و انتخاب Cloudflare Workers + D1 تأیید شده‌اند. Worker محلی endpointهای Google session، Notion authorization/claim، refresh/revoke و cleanup را دارد؛ اتصال credentialها به Google subject از راه `connectionHandle` انجام می‌شود.
- wiring محلی Windows برای Google Desktop OAuth با مرورگر سیستم/PKCE، session حافظه‌ای، Notion OAuth مستقل، DPAPI و refresh idempotent اضافه شده است. توکن قبلی تا ذخیرهٔ اتمیک اتصال تازه حفظ می‌شود؛ refresh ID پیش از درخواست نگه‌داری می‌شود و نتیجهٔ مبهم موجب retry کور با refresh token قدیمی نمی‌شود.
- D1 راه‌دور `notion-pomodoro-oauth` ساخته شده، migration آغازین روی آن اجرا و schema با readback تأیید شده است. شناسهٔ D1 و callback مورد انتظار در تنظیمات Wrangler ثبت شده‌اند.
- زیرساخت استفادهٔ زنده آماده است: Google Desktop client، Notion integration، secrets، namespaceهای Rate Limiting، Worker و تنظیمات عمومی برنامه پیکربندی شده‌اند. صفحهٔ رضایت Google در حالت External/Testing و فقط با حساب مالک به‌عنوان test user است؛ ورود/رضایت OAuth و اتصال end-to-end هنوز اجرا نشده‌اند. فایل `oauth-settings.json` محلی با مقادیر عمومی Worker ساخته شده است.
- رفتار خروج جدا شده است: Sign out فقط session حافظه‌ای را پاک می‌کند؛ Forget local اتصال و Google/Notion tokenهای DPAPI را از تنظیمات دستگاه حذف می‌کند؛ Revoke + forget ابتدا revoke تأییدشدهٔ Worker/Notion را می‌خواهد و بعد پاک‌سازی محلی انجام می‌شود.
- قراردادهای عمومی schema، manifest بین‌دستگاهی و idempotency provisioning همچنان باز هستند و فقط provisioning و sync وابسته را متوقف می‌کنند.
- تایمر در زمان اجرای همین process دیگر برای محاسبهٔ remaining/active duration به ساعت دیواری تکیه نمی‌کند. `EndAt` فقط برای برآورد زمان باقی‌مانده در startup recovery استفاده می‌شود؛ پس از آن state pause و کاربر پیش از resume پرسیده می‌شود. Sleep/Wake هنوز پیاده نشده است.

## ترتیب کلی

~~~mermaid
flowchart TD
  A[فرمان شروع و preflight] --> B[بستن قراردادها و blockerها]
  B --> C[بنیاد WPF و shell]
  C --> D[ذخیره‌سازی امن و هویت Google]
  D --> E[OAuth رسمی Notion]
  E --> F[Provisioning در workspace آزمایشی]
  F --> G[Today و خواندن Task]
  G --> H[ماشین حالت Timer و lifecycle]
  H --> I[Session, History و offline queue]
  I --> J[زبان، theme و دسترس‌پذیری]
  J --> K[Installer و update]
  K --> L[QA، release review و تصمیم عرضه]
  L --> M[پس از Windows: کشف Android]
~~~

امنیت، localization و accessibility از foundation به‌صورت پیوسته بررسی می‌شوند؛ فاز J آن‌ها را یک‌جا به معیار پایان می‌رساند.

## ساختار هدف پروژه و کد

### شکل پیشنهادی در این repository

برای شروع، root project و WPF/.NET 10 حفظ شوند و لایه‌ها در پوشه‌های داخل همین پروژه ساخته شوند. فایل‌ها از root جابه‌جا نشوند تا baseline کوچک و قابل‌بازبینی بماند. اگر مرز assembly واقعاً لازم شد، آن تصمیم جداگانه پس از foundation گرفته شود.

    NotionPomodoro.csproj
    App.xaml / App.xaml.cs
    Presentation/
      Shell/
      Navigation/
      Views/
        Today/
        Tasks/
        Timer/
        History/
        Setup/
        Settings/
      ViewModels/
      Components/
      Themes/
      Localization/
    Domain/
      Timer/
      Sessions/
      Tasks/
      Setup/
    Application/
      Abstractions/
      UseCases/
        Authentication/
        Provisioning/
        Tasks/
        Sessions/
        Sync/
      Contracts/
    Infrastructure/
      Notion/
      OAuth/
      Authentication/
      Storage/
      Sync/
      Windows/
    Assets/
    tests/
      NotionPomodoro.ContractTests/       (موجود)
      NotionPomodoro.DomainTests/         (پیشنهادی)
      NotionPomodoro.InfrastructureTests/ (پیشنهادی)
    PROJECT_HANDOFF/

جهت dependency پیشنهادی: Presentation → Application → Domain؛ Infrastructure قراردادهای Application را پیاده می‌کند و ترکیب وابستگی‌ها در App startup انجام می‌شود. Domain به WPF، Notion SDK و storage وابسته نمی‌شود.

### نگاشت فایل‌های فعلی به مسئولیت‌های هدف

| فعلی | جایگاه/مسئولیت آینده |
|---|---|
| MainWindow.xaml/.cs | Shell و viewهای صفحه؛ منطق use case از code-behind خارج شود |
| NotionClient.cs | adapter زیر Infrastructure/Notion، با قراردادهای read Task/write Session |
| SettingsStore.cs | Infrastructure/Storage؛ token و settings/timer-state محافظت می‌شوند؛ cache و outbox هنوز به adapter رمزگذاری‌شده نیاز دارند |
| Models.cs | مدل‌های Domain یا DTOهای Application، پس از تعیین مالکیت هر type |
| TimerMath.cs | Domain/Timer؛ مستقل از UI و ساعت دیواری |
| Localization.cs | Presentation/Localization و منابع زبان |
| SettingsWindow.xaml/.cs | Presentation/Views/Settings و view model |
| tests/NotionPomodoro.ContractTests | قراردادهای API ساختگی فعلی؛ بعداً بر اساس نیازمندی هدف بازبینی شوند |

این ساختار **پیشنهاد** است. MVVM برای shell و صفحات پیچیده ارزیابی می‌شود، اما framework/pattern/dependency خاصی تا دیدن baseline و تأیید طراحی تثبیت نمی‌شود. تاکنون `Presentation/Navigation/ShellRoute.cs` افزوده شده؛ هیچ NuGet package یا پروژهٔ جدیدی اضافه نشده است.

### مرز backend

Backend یک سرویس حداقلی مستقل از shell است که Google identity را اعتبارسنجی و OAuth code/refresh را با secret سمت سرور مبادله می‌کند. اجرای Notion API، Task read، Session write و timer sync در backend قرار نمی‌گیرند. میزبان Cloudflare Workers + D1 و قرارداد endpointها در ADR-001 و قرارداد API ثبت شده‌اند؛ ASP.NET Core صرفاً به‌خاطر مهارت موجود انتخاب نمی‌شود.

## فازها، مسیر شروع و معیار پایان

### فاز 0 — شروع و preflight

**شروع:** فرمان صریح «شروع کن».  
**کار:** مسیر/repo، branch/HEAD، git status، AGENTS.md، handoff، محیط SDK و وضعیت docs دوباره خوانده شوند. اگر worktree تغییر تازه دارد، آن تغییر حفظ و با baseline تفکیک شود. کدنویسی هنوز آغاز نمی‌شود.  
**پایان:** snapshot کوتاه branch/status/SDK و دامنهٔ مجاز کار تأیید شود؛ هر تغییر محلی متعلق به کاربر شناسایی شده باشد.  
**توقف:** repository/branch نامنتظر، فایل‌های محلی نخوانده یا تعارض با محدودیت‌های قبلی.

### فاز 1 — بستن قرارداد و blockerهای محصول/فنی

**شروع:** preflight پایان یافته باشد.  
**کار:** قراردادهای OAuth/refresh، manifest و مالکیت source ID، idempotency و operation ID، status interrupted، کل schema migration-ready، filter/sort/view config و installer/update boundary مشخص شوند. هر requirement به endpoint/property/state/readback/owner مپ شود.  
**پایان:** ADRهای لازم تصمیم ثبت‌شده یا تصمیم بازِ صریح داشته باشند؛ blockerهای P0 حل یا با محدودیت دقیق پذیرفته شوند.  
**توقف:** schema کامل در دسترس نباشد، idempotency create مبهم حل نشود، یا backend contract بدون تصمیم صاحب محصول بماند. در این حالت بخش مستقل ممکن ادامه یابد، اما write مربوطه شروع نمی‌شود.

### فاز 2 — بنیاد کد و shell

**شروع:** قراردادهای لایه‌ها و navigation تأیید شده باشند؛ baseline فاز 0 حفظ شده باشد.  
**کار:** WPF startup/resources، shell و routeهای Today/Tasks/Timer/History/Setup/Settings به‌صورت scaffold بساز؛ setup ناقص shell کاری را قفل کند؛ composition root و مرزهای Domain/Application/Infrastructure شکل بگیرند. فایل‌های فعلی مرحله‌ای منتقل شوند و هر حرکت کوچک باقی بماند.  
**پایان:** routeها، loading/empty/error/locked state و ownership لایه‌ها در UI قابل‌بازبینی باشند؛ هیچ endpoint یا Notion write ناخواسته از View/ViewModel صدا نشود.  
**توقف:** نیاز به dependency جدید یا تغییر package/solution بزرگ؛ علت و جایگزین باید پیش از افزودن بررسی شود.

### فاز 3 — ذخیره‌سازی محلی و هویت Google

**شروع:** فاز 2 مرزهای Application/Infrastructure را دارد؛ رفتار logout و retention مشخص شده باشد.  
**کار:** secure storage adapter، تنظیمات device-local، توکن Google و اتصال app identity را بساز؛ log redaction و workspace switching را تعریف کن. حفاظت settings/timer-state با DPAPI و مهاجرت اتمیک انجام شده؛ توکن Google و metadata اتصال اکنون در settings رمز‌شده نگه‌داری می‌شوند و session فقط در حافظه است. cache/queue هنوز باقی‌اند.

**پایان:** secret/token در client source/log/plaintext نیست؛ storage خراب یا logout رفتار مشخص دارد؛ timer/settings به backend فرستاده نمی‌شوند؛ cache/queue در صورت پیاده‌سازی رمزگذاری می‌شود.
**توقف:** انتخاب encryption, token lifetime یا data retention نامعلوم باشد. SDK/setup/environment changes بدون اجازهٔ لازم اجرا نمی‌شوند.

### فاز 4 — OAuth رسمی Notion و backend حداقلی

**شروع:** میزبان، endpoint contract، redirect/state، Google validation و refresh policy ثبت شده باشند. این تصمیم‌ها ثبت شده و میزبان، callback و OAuth client پیکربندی شده‌اند.
**کار:** browser-based OAuth جدا، code exchange از backend، token امن روی client، disconnect/reconnect و capability status. Notion API calls همچنان client-side هستند. اتصال محلی و جریان UI پیاده شده‌اند؛ deploy Worker انجام شده است و ورود/رضایت زنده هنوز باید از برنامهٔ Windows انجام شود.
**پایان:** محلی: OAuth success/cancel/error/revoke مسیرهای مجزا دارند؛ secret فقط backend است؛ client به workspace انتخاب‌شده وصل می‌شود. پایان استفادهٔ زنده علاوه بر این به client ID/host و deploy واقعی و تأیید دستی نیاز دارد.
**توقف:** برای تست زنده credential واقعی یا backend deployment لازم باشد و حساب/مجوز امن فراهم نباشد؛ پیاده‌سازی محلی مستقل ادامه می‌یابد.

### فاز 5 — provisioning خالی Notion

**شروع:** schema payload کامل، مالکیت/manifest و idempotency تصمیم‌شده باشند؛ OAuth فعلی کار کند؛ workspace آزمایشی خالی در دسترس باشد و write آن جداگانه مجاز شده باشد.  
**کار:** ۲۹ source، propertyها، ۹۹ relation، formula/rollup و ۸۲ view با dependency ordering بساز؛ checkpoint و readback اجرا کن؛ هیچ data row منتقل نکن.  
**پایان:** setup idempotent در اجرای تازه و retry است؛ 29/82 عین قرارداد readback می‌شود؛ setup ناقص در UI قفل می‌ماند.  
**توقف:** mismatch، capability error یا timeout مبهم ایجاد duplicate محتمل کند؛ ابتدا reconciliation، نه retry کور.

### فاز 6 — Task reader و Today

**شروع:** provisioning و source IDهای معتبر تأیید شده باشند.  
**کار:** Task/Assignment query read-only، فیلتر Today (ناتمام موعد امروز + بدون موعد)، انتخاب Task و cache رمزگذاری‌شده.  
**پایان:** Taskها فقط از workspace متصل می‌آیند؛ Today و no-due شامل‌اند؛ هیچ Task/Assignment property تغییر نمی‌کند؛ cache stale/empty/loading صریح است.  
**توقف:** schema Task/Assignment یا timezone/unfinished status مبهم باشد.

### فاز 7 — Domain Timer و lifecycle Windows

**شروع:** session states، interrupted status و قواعد Focus/Break تأیید شده باشند.  
**کار:** Focus/Break/Long Break state machine، Focus اختیاری با Task، confirmation prompts، fullscreen، close/resume, tray, Sleep/Wake. Timer clock از UI مستقل شود.  
**پیشرفت:** شمارش حین اجرا monotonic است؛ close فعال با تأیید/checkpoint امن انجام می‌شود؛ recovery پیش از resume از کاربر تصمیم می‌گیرد. sync وضعیت interrupted، tray، Sleep/Wake و fullscreen باقی‌اند.
**پایان:** هر transition از state معتبر است؛ close توقف می‌دهد؛ resume از کاربر اجازه می‌گیرد؛ decline interrupted واقعی می‌سازد؛ minimize ادامه می‌دهد؛ Sleep زمان را متوقف می‌کند.  
**توقف:** Windows event lifecycle یا schema status رفتار دقیق را اثبات نکند.

### فاز 8 — Session, History و sync queue

**شروع:** phase 7 states و phase 5 schema validation دارند؛ server-side dedupe marker مشخص است.  
**کار:** Session/Allocation مستقل، Break inheritance، فعال‌بودن offline timer، encrypted outbox، ترتیب write/readback/retry و History صفحهٔ مشترک از Notion.  
**پایان:** completed/interrupted درست‌اند؛ sync retry duplicate نمی‌سازد؛ history فقط از readback تأییدشده نشان داده می‌شود؛ Task read-only است.  
**توقف:** پاسخ create مبهم idempotent قابل‌بازیابی نباشد یا operation marker در schema پذیرفته نشده باشد.

### فاز 9 — Settings، design system، زبان و دسترس‌پذیری

**شروع:** routeها و stateهای اصلی شکل گرفته باشند.  
**کار:** theme OS/override، English default، Persian RTL واقعی، sidebar mirroring، reduced motion، keyboard/focus/screen reader, contrast/text scaling, sound/notification options.  
**پایان:** معیارهای دسترس‌پذیری/RTL از PRD در تمام صفحات pass شوند؛ رنگ تنها حامل state نباشد؛ صداها و tokens تصمیم‌شده و قابل‌تنظیم باشند.  
**توقف:** asset/brand/voice موردنیاز گم باشد؛ مقدارهای Proposed را بدون تأیید ثابت نکن.

### فاز 10 — Installer و update flow

**شروع:** app identity, product name, version scheme, signer, channel, update trust/rollback و data preservation مشخص باشند.  
**کار:** installer ویندوز و update notice؛ قبل از نصب رضایت؛ cancel، failure، rollback، uninstall و upgrade بدون دست‌زدن به user data.  
**پایان:** install/uninstall/upgrade/update روی محیط آزمایشی تکرارپذیر؛ update نامعتبر/بی‌امضا رد؛ تغییر فایل کاربر پاک نمی‌شود.  
**توقف:** certificate/signing یا channel تصمیم نشده؛ release یا امضای واقعی بدون اجازه انجام نمی‌شود.

### فاز 11 — QA و آمادگی عرضه

**شروع:** قابلیت‌های MVP و Test workspace آماده‌اند؛ کاربر اجرای آزمون‌ها/build را صریحاً مجاز کرده است.  
**کار:** contract tests، domain tests، integration/error recovery، RTL/accessibility، installer/update، privacy, offline/duplicate, manual Windows lifecycle. جداسازی PASS, FAIL, BLOCKED, SKIPPED, NOT RUN اجباری است.  
**پایان:** هر requirement وضعیت و مدرک دارد؛ تمام P0ها بسته یا release-blocked اعلام می‌شوند؛ release report از build/install/live evidence جداست.  
**توقف:** SDK درست/تست محیط/credential امن در دسترس نباشد؛ نتیجه را NOT RUN نگه دار.

### فاز 12 — Android discovery

**شروع:** Windows MVP معیارهای عرضه را گرفته باشد یا کاربر جداگانه discovery بخواهد.  
**کار:** سناریوهای offline, timer, secure storage, Notion OAuth, notifications, lifecycle و APK distribution را با گزینه‌های Kotlin/Compose و MAUI مقایسه کن.  
**پایان:** گزینه‌ها با معیار/هزینه/ریسک مستند و کاربر انتخاب کند؛ APK فقط با اجازهٔ ساخت/انتشار.  
**توقف:** از قبل framework را فرض نکن؛ Java/adb موجود معادل تصمیم نیست.

## معیارهای پایان کل پروژهٔ Windows MVP

- تمام ACهای PRD وضعیت و مدرک دارند.
- setup workspace خالی 29/82 و upgrade/retry بدون duplicate را می‌گذراند.
- Google + Notion OAuth جدا، secret backend-only و token/local data محفوظ است.
- Today/Task read-only، Focus optional، Break inheritance و interrupted lifecycle درست است.
- offline cache/queue encrypted و sync idempotent است.
- shell، language, theme, RTL, accessibility و lifecycle مطابق معیارها هستند.
- Windows installer، user-approved update و rollback بررسی شده است.
- build/test/release فقط با اجازهٔ مربوط اجرا شده؛ هیچ نتیجهٔ اجرا‌نشده pass گزارش نشده است.
- Android decision جداگانه و فقط پس از Windows انجام می‌شود.

## مسیر شروع بعد از اجازه

فرمان «شروع کن» دریافت شده و فاز ۰ انجام شده است. تصمیم‌های OAuth، Worker و wiring ویندوز ثبت شده‌اند؛ D1، migration، OAuth client، callback، secrets و deploy آماده‌اند. گام بعدی تکمیل ورود/رضایت از برنامهٔ Windows و سپس بررسی رفتار واقعی اتصال است؛ provisioning همچنان به قرارداد schema و مجوز جداگانهٔ write در workspace آزمایشی وابسته است. این سند مجوز Notion write یا release نیست.

