# گزارش ممیزی آمادگی تجاری Notion Pomodoro

**تاریخ:** ۱۵ نوامبر ۲۰۲۶
**مبنای بررسی:** مخزن `notion-pomodoro`، شاخهٔ `main`، commit `47557f90ed39daf90086b9e177806b3f19af7ac6`
**دامنه:** نیازمندی‌های محصول در `PROJECT_HANDOFF/02_COMPLETE_REQUIREMENTS.md`، طرح provisioning و sync، جریان‌های کاربر و QA، کد برنامهٔ Windows و Cloudflare Worker، تست‌های موجود، و اسناد رسمی Google، Notion، Cloudflare و Microsoft.

## جمع‌بندی

این نسخه برای عرضهٔ تجاری چندکاربره آماده نیست. مشکل اصلی ورود Google نیست: کد ورود desktop از PKCE و loopback استفاده می‌کند و اتصال ذخیره‌شده بین صفحه‌های برنامه مشترک است. گلوگاه اصلی بعد از ورود است: برنامه پنج شناسهٔ ثابت از فضای کاری سازنده را می‌خواند، ساختار مستقل Notion برای هر کاربر ایجاد نمی‌کند و صفحهٔ Setup هم provisioning یا بررسی تکمیل راه‌اندازی انجام نمی‌دهد. در نتیجه، «ورود موفق» به‌تنهایی فضای کاری همکار را به دیتابیس‌های خودش وصل نمی‌کند.

همچنین چند رفتار موجود با نیازمندی‌های تأییدشده تعارض مستقیم دارد: برنامه به‌صورت پیش‌فرض در حالت Test است، هنگام شروع Focus وضعیت Assignment را در Notion تغییر می‌دهد، Focus بدون Task را رد می‌کند، Break ارتباط Focus قبلی را نمی‌گیرد و توقف زودهنگام می‌تواند نشست را Completed ثبت کند.

تست‌های فعلی همگی سبز شدند، اما بخشی از آن‌ها همان رفتارهای ناسازگار را به‌عنوان رفتار مورد انتظار تثبیت کرده‌اند. سبز بودن این مجموعه به معنی قبولی در نیازمندی‌های محصول نیست.

## یافته‌های اولویت‌دار

### مسدودکننده‌های عرضه — P0

| شناسه | یافته و شاهد | اثر برای کاربر |
|---|---|---|
| P0-01 | **برای هر فضای کاری جدید، provisioning وجود ندارد.** در [`NotionClient.cs:11-16`](../NotionClient.cs) پنج ID ثابت برای Assignments، Tasks، Sessions، Allocations و Projects تعریف شده‌اند. این client فقط query و ساخت/ویرایش page را دارد؛ در [`NotionClient.cs:311-313`](../NotionClient.cs) ایجاد page به source ID ثابت وابسته است. کدی برای ساخت ۲۹ منبع، ۹۹ relation، ۸۲ view، manifest، تشخیص مالکیت یا checkpoint در برنامه پیدا نشد. | کاربر همکار ممکن است Google و Notion را تأیید کند، ولی برنامه هنوز IDهای فضای کاری دیگری را درخواست می‌کند. دیتابیس‌های خودش ساخته یا به‌صورت امن شناسایی نمی‌شوند؛ خطای دسترسی یا فهرست خالی پس از ورود محتمل است. این با `REQ-DB-001/002` و `REQ-SETUP-003` تعارض دارد. |
| P0-02 | **حالت Test در محصول قابل انتخاب و پیش‌فرض است.** [`SettingsWindow.xaml:30-35`](../SettingsWindow.xaml) گزینه‌های Test و Live را نمایش می‌دهد؛ `NotionClient.NormalizeDataMode` نیز هر مقداری جز Live را Test می‌کند (`NotionClient.cs:395`). تست موجود هم صریحاً تأیید می‌کند تنظیم تازه Test است. | نصب تازه ممکن است فقط داده‌های Test را بخواند و نشست‌ها را در Test بنویسد، درحالی‌که کاربر انتظار دادهٔ Live را دارد. این می‌تواند به‌شکل «ورود انجام شد ولی داده‌ها نیست» دیده شود و با `REQ-DB-003` تعارض دارد. |
| P0-03 | **شروع Focus یک property تسک را تغییر می‌دهد.** در [`MainWindow.xaml.cs:533-536`](../MainWindow.xaml.cs)، اگر Assignment در Live با وضعیت `Not Started` باشد، `UpdateAssignmentInProgressAsync` اجرا می‌شود؛ این تابع در [`NotionClient.cs:300-308`](../NotionClient.cs) به صفحهٔ Assignment درخواست PATCH می‌فرستد و `Status` را `In Progress` می‌کند. | استفاده از اپ بدون اجازهٔ جداگانه، دادهٔ کاربر را تغییر می‌دهد. این نقض مستقیم `REQ-DATA-001` است که خواندن تسک و نوشتن Session را مجاز می‌داند، اما تغییر Status را ممنوع می‌کند. تست موجود «تغییر به In Progress» را پاس می‌داند؛ آن تست با قرارداد محصول باید جایگزین شود. |

### نقص‌های کارکردی و sync — P1

| شناسه | یافته و شاهد | اثر / نیازمندی |
|---|---|---|
| P1-01 | **صفحهٔ Setup وضعیت provisioning را نشان نمی‌دهد.** مسیر Setup در [`MainWindow.xaml.cs:161-199`](../MainWindow.xaml.cs) فقط متن ثابت route را می‌چیند و دکمه را به Settings می‌برد؛ وجود توکن، مالکیت sourceها و تکمیل ۲۹/۸۲ را بررسی نمی‌کند. اتصال ذخیره‌شده برای صفحات در متن locale مشترک اعلام شده (`Localization.cs:38-41, 49-52`) اما این با «workspace آماده است» یکی نیست. | توضیح فنی تصویرها: Notion OAuth می‌تواند کامل شود و اتصال در Settings ذخیره شود، ولی Setup هنوز provisioning انجام نمی‌دهد. پس برگشت از callback معادل تکمیل Setup نیست. متن تصویرهای قبلی با متن فعلی مخزن یکی نیست؛ چون این نوبت رابط را اجرا نکردم، مشخص نیست کدام build روی دستگاه باز بوده است. |
| P1-02 | **فیلتر Today از Planned Start برای جایگزین Due Date استفاده می‌کند.** [`NotionClient.cs:57-61`](../NotionClient.cs) مقدار `Planned Start ?? Due Date` را مبنا می‌گیرد. نیازمندی می‌گوید Today شامل تسک‌های ناتمام با Due Date امروز و تسک‌های بی‌موعد باشد (`02_COMPLETE_REQUIREMENTS.md:106-109`). | مثال بازتولید منطقی: اگر Planned Start فردا و Due Date امروز باشد، تسک از Today حذف می‌شود؛ اگر Planned Start داشته باشد، Due Date ملاک قرار نمی‌گیرد. تست فعلی فقط تاریخ ساده و حالت بی‌تاریخ را پوشش می‌دهد، نه تعارض دو تاریخ یا مرز timezone. |
| P1-03 | **Focus بدون Task رد می‌شود.** [`MainWindow.xaml.cs:502-508`](../MainWindow.xaml.cs) وقتی TaskPicker خالی است پیش از ساخت Session خارج می‌شود. | تعارض مستقیم با `REQ-TASK-002` و `QA-SESSION-01`. |
| P1-04 | **Break رابطهٔ Focus قبلی را به ارث نمی‌برد.** در [`MainWindow.xaml.cs:502-504`](../MainWindow.xaml.cs) Assignment فقط برای Focus انتخاب می‌شود؛ در [`NotionClient.cs:250-255`](../NotionClient.cs) relationهای Task Assignment و Project فقط برای Allocation از نوع Focus نوشته می‌شوند. تست فعلی هم پاس شدن «Break بدون رابطه» را انتظار دارد. | Break کاربر به تسک قبلی وصل نمی‌شود؛ تعارض با `REQ-SESSION-001` و `QA-SESSION-02`. |
| P1-05 | **وضعیت نشست نیمه‌تمام درست ثبت نمی‌شود.** Stop عادی `voided:false` را فراخوانی می‌کند (`MainWindow.xaml.cs:93, 588-603`) و `UpdateSessionAsync` هر نشست غیر voided را `Completed` می‌نویسد (`NotionClient.cs:259-267`). Skip وضعیت `Voided` می‌نویسد و مسیر readback را زود برمی‌گرداند (`NotionClient.cs:275-280`). در recovery هم انتخاب No شاخهٔ ثبت Interrupted ندارد (`MainWindow.xaml.cs:822-837`). | توقف زودهنگام می‌تواند در History Completed دیده شود؛ رد ادامه پس از بازگشایی نشست را خاتمه نمی‌دهد و Task picker تازه نمی‌آورد. نیازمندی `REQ-SESSION-002` و `REQ-LIFE-002` وضعیت `Interrupted` و عدم شمارش به‌عنوان چرخهٔ کامل را می‌خواهد. |
| P1-06 | **offline cache و صف ارسال پیاده نشده‌اند.** [`SettingsStore.cs:30-40`](../Infrastructure/Storage/SettingsStore.cs) فقط Settings و TimerState را ذخیره می‌کند. `MainWindow.StartPeriodAsync` پیش از اجرای timer باید Session و Allocation را مستقیماً در Notion بسازد (`MainWindow.xaml.cs:526-532`). صف Session/Allocation و cache فهرست تسک‌ها پیدا نشد. | پس از قطع اینترنت، برنامه نمی‌تواند فاز معمولی را شروع و بعداً sync کند؛ با `REQ-OFF-001/002` تعارض دارد. DPAPI از Settings و TimerState محافظت می‌کند، اما جای cache/queue رمزگذاری‌شده را نمی‌گیرد. |
| P1-07 | **Notion 429/529 و Retry-After مدیریت نمی‌شوند؛ ایجادهای مبهم reconcile نمی‌شوند.** [`NotionClient.cs:315-359`](../NotionClient.cs) تنها 401 را با refresh تکرار می‌کند؛ سایر پاسخ‌های ناموفق مستقیم exception می‌شوند. `CreatePageAsync` درخواست POST بدون operation ID دارد (`NotionClient.cs:311-313`). | بارخوانی assignmentها چندین GET ترتیبی برای Task و Subtask انجام می‌دهد؛ با workspace بزرگ احتمال برخورد به rate limit بیشتر می‌شود. اگر Notion یک POST را ثبت کند ولی پاسخ به برنامه نرسد، برنامه ID ثبت‌شده را ندارد و سازوکار app-level برای کشف آن پیش از تلاش مجدد وجود ندارد. این با `QA-OFF-02` و راهنمای رسمی Retry-After تعارض دارد. Worker برای **refresh توکن Notion** idempotency دارد؛ این تضمین شامل ساخت Session/Allocation در Notion نیست. |
| P1-08 | **قابلیت‌های تأییدشدهٔ چرخهٔ Pomodoro غایب‌اند.** در کد تایمر فقط مدت Focus و Break ساده و یک صدای پایان دیده می‌شود (`MainWindow.xaml.cs:510-515, 635-642`). Long Break بعد از چهار Focus، تنظیم صدا/بی‌صدا، صدای جداگانه، prompt تأیید فاز بعد و حالت Fullscreen فقط با شمارشگر، در کد پیدا نشد. | تعارض با `REQ-TIMER-001/002/003` و `REQ-UI-001`. پایان timer فاز را ذخیره می‌کند، ولی از کاربر دربارهٔ شروع Break یا Focus بعدی نمی‌پرسد. |
| P1-09 | **Minimize به tray و Sleep/Wake مدیریت نشده‌اند.** Close با timer فعال pause و state را ذخیره می‌کند (`MainWindow.xaml.cs:840-909`) و startup recovery prompt دارد؛ ولی کد tray یا power-mode handler پیدا نشد. انتخاب No در recovery فقط نشست را paused رها می‌کند. | بخش close/reopen تا حدی وجود دارد، ولی بخش decline، tray و Sleep/Wake از `REQ-LIFE-002/003` برآورده/اثبات نشده است. |
| P1-10 | **بستهٔ نصب و مسیر update وجود ندارد.** [`NotionPomodoro.csproj:1-20`](../NotionPomodoro.csproj) خروجی self-contained و single-file را تنظیم می‌کند؛ در مخزن پروژهٔ MSI/MSIX/installer، امضا، feed نسخه، تأیید update یا rollback پیدا نشد. | EXE قابل build با installer قابل‌اعتماد و به‌روزرسانی کنترل‌شده برابر نیست. نیازمندی `REQ-PLAT-002/REQ-REL-001` هنوز برآورده نشده است. |

### تجربهٔ کاربری و وضعیت اتصال — P2

| شناسه | یافته و شاهد | اثر |
|---|---|---|
| P2-01 | **برچسب Connected از اعتبار فعلی توکن خبر نمی‌دهد.** [`SettingsWindow.xaml.cs:328-367`](../SettingsWindow.xaml.cs) فقط وجود توکن و metadata ذخیره‌شده را می‌سنجد؛ آزمون API انجام نمی‌دهد. | پس از revoke یا انقضای دسترسی ممکن است Settings هنوز «Google و Notion وصل‌اند» نشان دهد تا اولین درخواست واقعی خطا بدهد. متن دقیق‌تر باید «اطلاعات اتصال روی این دستگاه ذخیره است» باشد تا نتیجهٔ یک اتصال آزموده‌شده تلقی نشود. |
| P2-02 | **زیرعنوان Settings در عرض پنجره بریده می‌شود.** [`SettingsWindow.xaml:11-23`](../SettingsWindow.xaml) ستون زبان را در کنار متن می‌گذارد و TextBlock زیرعنوان در خط ۱۵ `TextWrapping` ندارد. تصویر ارسالی کاربر هم انتهای جمله را بریده نشان می‌دهد. | در اندازهٔ پنجرهٔ فعلی بخشی از متن راهنما دیده نمی‌شود. |
| P2-03 | **آزمون UI/accessibility اجرا نشده است.** کد برای بعضی کنترل‌ها `AutomationProperties.Name` دارد و راست‌به‌چپ در `Localization.Apply` تنظیم می‌شود (`Localization.cs:207-210`؛ `MainWindow.xaml.cs:413-452`). | وجود نام دسترس‌پذیری در XAML اثبات نمی‌کند Tab، screen reader، کنتراست، بزرگ‌نمایی متن یا رفتار RTL در پنجرهٔ واقعی درست است. طبق درخواست این مرحله از ایجنت سیستم/Computer Use برای کلیک و تست رابط استفاده نشد؛ بنابراین این بخش `NOT RUN` است. |

## بررسی ثبت‌نام همکاران و OAuth

- **Google:** برنامهٔ desktop در [`OAuthDesktopClient.cs:218-240`](../Infrastructure/OAuth/OAuthDesktopClient.cs) فقط `openid` می‌خواهد و از loopback، state و PKCE استفاده می‌کند؛ secret در client قرار ندارد. تست Worker هم ارسال verifier/redirect و محرمانه‌ماندن پاسخ خطا را بررسی می‌کند.
- **حالت External/Testing:** تصویر Google Cloud حالت External/Testing و یک test user را نشان می‌دهد. طبق [راهنمای رسمی وضعیت OAuth گوگل](https://developers.google.com/identity/protocols/oauth2/production-readiness/overview)، محدودیت allowlist برای اپی که فقط scopeهای پایهٔ هویت (`openid`, `email`, `profile`) می‌خواهد استثنا دارد. چون client فعلی فقط `openid` می‌خواهد، تصویر تک‌کاربره به‌تنهایی ثابت نمی‌کند ورود Google همکاران بسته است؛ با این حال صفحهٔ هشدار Testing دیده می‌شود و مدیر Google Workspace می‌تواند برنامه را مسدود کند. ورود زنده با حساب دوم در این ممیزی انجام نشد.
- **Notion:** مستند رسمی [Public integration](https://developers.notion.com/guides/connections-and-tokens/public-integrations/overview) می‌گوید اتصال باید در صورت عرضه به همه روی `Any workspace` باشد و هر کاربر جداگانه authorize کند؛ token هر کاربر به workspace خودش محدود است. تنظیم فعلی Notion Developer Portal از اینجا خوانده نشد، پس scope واقعی آن `NOT VERIFIED` است. حساب/فضای کاری Notion جدید باید از مسیر خود Notion در اختیار کاربر باشد؛ OAuth مجوز می‌دهد و خود برنامه می‌تواند محتوای workspace را پس از مجوز بسازد، ولی در این مخزن ساخت workspace یا ساخت ساختار Notion پیاده نشده است.
- **ساخت داده و view:** Notion در [راهنمای راه‌اندازی محتوای workspace](https://developers.notion.com/guides/connections-and-tokens/oauth-integrations/preparing-for-users) ایجاد database/page در بخش Private را پس از OAuth پشتیبانی می‌کند. مرجع رسمی [Create a view](https://developers.notion.com/reference/create-view) انواع رسمی مانند table، board، calendar، form و chart را ثبت کرده است. پس اصل provisioning در API شدنی است، اما کد اپ آن را انجام نمی‌دهد. Inventory موجود فقط شمار filter/sort و نام/نوع view را دارد؛ خود شروط، فرمول‌ها، rollupها و تنظیمات کامل ۸۲ view موجود نیستند (`19_NOTION_PROVISIONING_AND_SYNC.md:63-70`).
- **محدودیت API:** [راهنمای رسمی محدودیت درخواست Notion](https://developers.notion.com/reference/request-limits) رعایت `Retry-After` برای 429/529، backoff محدود و تکرار 5xx فقط برای عملیات idempotent یا دارای محافظ idempotency را توصیه می‌کند؛ کلاینت فعلی چنین سیاستی ندارد.
- **ذخیرهٔ اعتبارنامه:** تنظیمات و timer-state محلی با DPAPI محافظت و اتمیک نوشته می‌شوند (`SettingsStore.cs:71-117`). [مستند Microsoft برای ProtectedData](https://learn.microsoft.com/en-us/dotnet/api/system.security.cryptography.protecteddata) تأیید می‌کند DPAPI به Windows وابسته است و با scope کاربر، داده را برای همان کاربر Windows محافظت می‌کند. بنابراین ذخیرهٔ ورود روی همان پروفایل قابل‌قبول است، اما این به معنی انتقال خودکار login به رایانه یا Windows user دیگر نیست.
- **Worker secrets:** secretهای OAuth باید در secret binding سمت Worker بمانند؛ [مستند Cloudflare](https://developers.cloudflare.com/workers/configuration/secrets) می‌گوید secret binding رمزگذاری می‌شود و مقدار پس از تنظیم از Wrangler/dashboard قابل مشاهده نیست. در این گزارش هیچ مقدار credentialی چاپ یا ثبت نشده است.
- **بستهٔ Windows:** [راهنمای Microsoft دربارهٔ امضای MSIX](https://learn.microsoft.com/en-us/windows/msix/package/signing-package-overview) می‌گوید بسته برای نصب باید امضا و در دستگاه مورداعتماد باشد. مخزن فعلی فقط خروجی EXE را پیکربندی می‌کند و امضای بسته یا update را تعریف نکرده است.

## پوشش تست در این اجرا

| فرمان | نتیجه | دامنه و محدودیت |
|---|---|---|
| `.tools/dotnet/dotnet.exe run --project tests/NotionPomodoro.ContractTests/NotionPomodoro.ContractTests.csproj -c Release` | **PASS — 38 checks** | HTTP ساختگی/RecordingHandler؛ هیچ درخواست واقعی Notion یا Google ندارد. چند تست، رفتار نامنطبق بالا را هم «PASS» می‌کنند. |
| `.tools/dotnet/dotnet.exe build .\NotionPomodoro.csproj -c Release --no-restore` | **PASS — 0 warning, 0 error** | build پروژهٔ WPF برای `net10.0-windows/win-x64`؛ به معنی اجرای پنجره یا صحت نصب نیست. |
| `npm test` در `backend/notion-pomodoro-oauth-worker` | **PASS — 3 tests** | فقط helperهای تبادل کد Google با PKCE، refresh و پنهان‌کردن جزئیات خطا؛ routeها، D1، Google زنده و Notion OAuth انتهابه‌انتها پوشش ندارند. |
| `npm run typecheck` در Worker | **PASS** | Wrangler types و TypeScript؛ رفتار runtime، secretهای واقعی و deployment را اثبات نمی‌کند. |

### نتیجه بر اساس ماتریس QA محصول

- **PASS محدود:** کد compile می‌شود؛ تست‌های قراردادی با پاسخ ساختگی پاس می‌شوند؛ تنظیمات DPAPIمحور است؛ بخشی از Google PKCE/loopback و Notion token refresh در source وجود دارد.
- **FAIL بر اساس source:** `QA-SETUP-01/02/03/04/05/06`، `QA-TASK-02`، `QA-SESSION-01/02/03`، `QA-OFF-01/02`، بخش‌هایی از `QA-TIMER-01/02` و `QA-LIFE-01/02/03`، `QA-UI-01` و `QA-REL-01` با یافته‌های بالا.
- **NOT RUN:** ورود زندهٔ Google و Notion با حساب دوم، scope واقعی Notion Any workspace، provisioning در workspace آزمایشی خالی، readback زندهٔ ۲۹ source/۸۲ view، آزمون شبکهٔ قطع/429/529، تست تصویری و screen reader، Sleep/Wake، امضای نصب و update. هیچ write یا provisioning به Notion واقعی انجام نشد.
- تست TDD به‌صورت RED→GREEN برای اصلاحات شروع نشد، چون دامنهٔ این مرحله ممیزی و گزارش بوده و مجوز اصلاح کد هنوز داده نشده است. در مرحلهٔ اصلاح باید برای هر یافته ابتدا regression test شکست‌خوردهٔ مطابق نیازمندی نوشته شود؛ سپس کوچک‌ترین تغییر لازم سبز شود و تست‌های قبلی تکرار شوند.

## روش و مرز اطمینان

- مهارت‌های `bug-hunter`، `api-contract-testing`، `test-driven-development` و ممیزی رابط `better-interface` با زیرمهارت‌های accessibility، layout، writing، typography، colors و UI اعمال شدند.
- برای تطبیق رفتاری از نیازمندی‌های دست‌نویس handoff استفاده شد؛ متن داخل اسکرین‌شات‌ها فقط شاهد وضعیت رابط بود، نه دستور اجرایی.
- تحقیق بیرونی از Tavily انجام و نکته‌های فنی با مستندات رسمی Google، Notion، Cloudflare و Microsoft تطبیق داده شد.
- این ممیزی source/test محور است. Computer Use یا ایجنت سیستم برای کنترل پنجرهٔ نصب‌شده به‌کار نرفت؛ بنابراین نسخهٔ نصب‌شده و source فعلی در یک اجرای زنده با هم مقایسه نشدند.
- تنها فایل این تغییر گزارش ممیزی است. کد محصول، تنظیمات OAuth، Cloudflare، Google Cloud، Notion و Git history تغییر نکرده‌اند؛ push/deploy هم انجام نشده است.

## کار بعدی

پس از بررسی گزارش، اصلاح را از سه مسدودکنندهٔ P0 شروع کن: (۱) manifest/provisioning اختصاصی برای workspace هر کاربر، (۲) حذف Test mode از UI و تثبیت Live، و (۳) حذف تمام writeهای Task/Assignment. سپس تست‌های regression را با اولویت sessionهای بدون Task، inheritance برای Break، interruption/recovery، offline و idempotency گسترش بده. برای provisioning واقعی، یک workspace آزمایشی خالی و حساب Notion جدا از داده‌های شخصی لازم است.

## الحاقیهٔ اجرای تست‌های آفلاین — ۱۵ نوامبر ۲۰۲۶

این الحاقیه روی HEAD فعلی `0a4f103e721aa2e3293210a4f7cde9641c1adacb` اجرا شده است. بخش‌های اصلی گزارش بالا بر مبنای commit قدیمی‌تر `47557f90ed39daf90086b9e177806b3f19af7ac6` نوشته شده‌اند؛ نتایج تازه فقط دامنه‌های زیر را دوباره آزموده‌اند و جای ممیزی کامل آن یافته‌ها را نمی‌گیرند.

### نتایج جدید

| فرمان | نتیجه | دامنه |
|---|---|---|
| `.tools/dotnet/dotnet.exe run --project tests/NotionPomodoro.ContractTests/NotionPomodoro.ContractTests.csproj -c Release` | **PASS — 88 قرارداد** | تایمر و شمارشگر monotonic، جداسازی حساب/workspace، ساخت و بازیابی پنج دیتابیس اصلی، relationها، کوئری Today/Tasks و pagination، History، ثبت Focus/Break، readback، retry توکن 401، و routing صفحه‌ها با handlerهای ساختگی. |
| `.tools/dotnet/dotnet.exe build NotionPomodoro.csproj -c Release` | **PASS — صفر هشدار، صفر خطا** | build برنامهٔ WPF برای `net10.0-windows/win-x64`؛ اجرای پنجره یا نصب را اثبات نمی‌کند. |
| `npm test` در `backend/notion-pomodoro-oauth-worker` | **PASS — 20 تست Node** | helperهای Google و Notion به‌علاوهٔ routeهای Worker برای صدور/تمدید session، تأیید JWT، مالکیت حساب، OAuth Notion، callback و replay، refresh/revoke، محدودیت درخواست، پاک‌سازی زمان‌بندی‌شده و پاک‌کردن handoff. |
| `npm run typecheck` در Worker | **PASS** | تولید نوع‌های Wrangler و بررسی TypeScript. |

### تنوع و حجم سناریوها

- ۱۰۰٬۰۰۰ ورودی قطعی برای invariantهای پیشرفت تایمر بررسی شد.
- ۱۰۰٬۰۰۰ حالت digest و UUID با ورودی معتبر و نامعتبر بررسی شد.
- ۳۲ retry موازی با یک `requestId` باید همان تلاش OAuth را برگرداند و فقط یک ردیف بسازد.
- ۱۶ callback هم‌زمان باید کد Notion را فقط یک بار مبادله کنند؛ چهار درخواست هم‌زمان Notion با 401 نیز باید یک refresh توکن مشترک داشته باشند.
- مسیرهای خطا شامل audience اشتباه Google، رد/اختلال provider، state/verifier/مالکیت نامعتبر، انقضای handoff، پاسخ مبهم و تکرار callback، revoke ناموفق، rate limit و دادهٔ ناقص پوشش داده شدند.

این عددها تعداد اجرای یک جریان واقعی با ۱۰۰٬۰۰۰ حساب یا workspace نیستند؛ موارد بزرگ، ورودی‌های قطعی برای قواعد مرزی هستند.

### مرز اطمینان

- در این اجرا هیچ UI زنده، پنجرهٔ Google/Notion، Cloudflare production یا درخواست شبکه‌ای به Google/Notion فراخوانی نشد. Worker route با `fetch` ساختگی و D1 حافظه‌ای اجرا شد؛ برنامهٔ دسکتاپ با `HttpMessageHandler` ساختگی آزموده شد.
- fake D1 منطق شرطی SQL routeها را برای آزمون بازسازی می‌کند؛ این اجرا سازگاری واقعی SQLite/D1، تراکنش‌های هم‌زمان Cloudflare یا تنظیمات bindingهای production را اثبات نمی‌کند.
- مسیر بازکردن مرورگر سیستم، تأیید consent در Google/Notion، نصب/امضای بسته و رفتار نسخهٔ نصب‌شده آزموده نشدند. نتیجهٔ این گزارش را نباید به‌عنوان تأیید نهایی عرضهٔ تجاری یا صفر بودن باگ‌ها تعبیر کرد.
- Node هنگام اجرای تست‌ها هشدار مربوط به API آزمایشی type transformation و loader می‌دهد؛ همهٔ ۲۰ تست با exit code صفر تمام شدند.

در این مرحله فقط پوشش آزمون و فرمان اجرای آن گسترش یافت؛ کد production، تنظیمات OAuth و Cloudflare و اتصال زنده تغییر نکردند.

## الحاقیهٔ تکمیلی تست‌ها — ۱۵ نوامبر ۲۰۲۶

این اجرا بعد از الحاقیهٔ قبلی، ماتریس ورودی OAuth و خطای ذخیره‌سازی D1 را گسترش داد. هیچ‌یک از تست‌های جدید رفتار ناسازگار در کد production نشان نداد؛ در نتیجه در این مرحله اصلاح production انجام نشد.

| فرمان | نتیجه | دامنه |
|---|---|---|
| `node --experimental-test-coverage --experimental-transform-types --experimental-loader ./tests/typescript-js-loader.mjs --test tests/*.test.mjs` در پوشهٔ Worker | **PASS — 149 مورد؛ صفر شکست** | آزمون‌های Worker و API با provider و D1 ساختگی؛ پوشش کل سورس Worker برابر ۹۶٫۱۴٪ خط و ۹۱٫۲۹٪ شاخه است. `routes.ts` به ۸۳٫۴۲٪ خط و ۸۱٫۰۳٪ شاخه رسیده است. |
| `.\node_modules\.bin\tsc.cmd --noEmit` در پوشهٔ Worker | **PASS** | بررسی TypeScript بدون تولید فایل. |
| `.tools/dotnet/dotnet.exe run --project tests/NotionPomodoro.ContractTests/NotionPomodoro.ContractTests.csproj -c Release` | **PASS — 88 قرارداد** | همان دامنهٔ desktop ثبت‌شده در الحاقیهٔ پیشین. |
| `.tools/dotnet/dotnet.exe build NotionPomodoro.csproj -c Release` | **PASS — صفر هشدار، صفر خطا** | build برنامهٔ WPF. |
| `git diff --check` | **PASS** | بدون خطای whitespace؛ Git یک یادآوری تبدیل LF به CRLF برای `package.json` چاپ کرد. |

### سناریوهای اضافه‌شده

- ماتریس ورودی Google برای نبودن/خرابی بدنه، محدودیت طول code، طول و نویسه‌های PKCE، بازهٔ پورت‌های loopback، host/path/query/fragment و اطلاعات کاربر در URL.
- callbackهای Notion برای state نامعتبر، code/error بیش‌ازحدطولانی و state ناشناخته؛ ورودی نامعتبر پیش از خواندن D1 متوقف می‌شود.
- پاسخ‌های rate limit، خطای limiter، خطای `run` و `first` در D1، پاسخ ناموفق D1 و نبود ردیف پس از درج، با بررسی پنهان ماندن جزئیات داخلی.
- سناریوهای معتبر مرزی PKCE (۴۳ و ۱۲۸ نویسه) و پورت (۱ و ۶۵۵۳۵) به endpoint ساختگی Google رسیدند؛ هیچ درخواست واقعی ساخته نشد.
- تست‌های قطعی قبلی یک میلیون ورودی digest/UUID و ۱۰۰٬۰۰۰ ورودی تایمر همچنان در suite کامل اجرا می‌شوند. این‌ها تست ورودی/قاعده‌اند و شبیه‌سازی یک میلیون حساب یا تراکنش ابری نیستند.

### محدودیت باقی‌مانده

- مسیرهای نادر رقابت و انقضای state در `routes.ts` هنوز همهٔ شاخه‌ها را پوشش نمی‌دهند؛ گزارش پوشش ۸۱٫۰۳٪ شاخه برای آن فایل را نشان می‌دهد. خطاهای هم‌زمان واقعی D1 و سازگاری Cloudflare را فقط با fake D1 نمی‌توان اثبات کرد.
- Google/Notion، پنجرهٔ consent، Worker production، workspace واقعی و برنامهٔ نصب‌شده در این اجرا فراخوانی یا باز نشده‌اند. تست‌های جاری آفلاین‌اند و تضمین صفر باگ یا آمادگی تجاری نمی‌دهند.
- Node برای loader و type stripping هشدار experimental چاپ می‌کند؛ اجرای ۱۴۹ مورد با exit code صفر تمام شد.
