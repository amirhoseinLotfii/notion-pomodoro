# User Flows و QA Matrix

وضعیت: جریان‌ها و آزمون‌ها برای تحویل آینده تعریف شده‌اند. هیچ آزمون برنامه، build، Notion write یا live verification در این نوبت اجرا نشده است.

## Flow A — ورود نخست و بازکردن shell

1. برنامه باز می‌شود و وضعیت ورود/setup را نشان می‌دهد.
2. کاربر Google sign-in را کامل می‌کند؛ backend اعتبار هویت را بررسی می‌کند.
3. کاربر دکمهٔ «اتصال Notion» را انتخاب می‌کند و مجوز OAuth مستقل را در browser می‌دهد.
4. client code را به backend امن می‌فرستد؛ token قابل‌استفاده فقط در storage امن محلی می‌ماند.
5. setup manifest/IDهای قبلی را بررسی می‌کند.
6. اگر ساختار معتبر نبود، ساخت کامل/بازیابی مطابق provisioning plan انجام می‌شود.
7. readback همهٔ منابع/viewها تأیید می‌شود؛ سپس Today باز می‌شود.

حالت‌ها:
- Google لغو/خطا: کاربر در ورود می‌ماند و وضعیت retryable می‌بیند.
- OAuth لغو: Google login محفوظ می‌ماند ولی اتصال Notion «انجام نشده» است.
- دسترسی ناکافی یا schema mismatch: shell کاری قفل؛ گزارش گام و repair path نمایان.
- disconnect: token و دسترسی محلی پاک/باطل می‌شود؛ دادهٔ Notion حذف نمی‌شود.

## Flow B — setup تازه یا ادامه از checkpoint

- **Fresh:** manifest معتبر وجود ندارد → identity و OAuth → ساخت sourceها → properties/relations → formulas/rollups → views → readback → complete.
- **Resume:** checkpoint خوانده می‌شود → IDهای تأییدشده readback می‌شوند → status عملیات ارسال‌شده reconcile می‌شود → فقط عملیات pending ادامه می‌یابد.
- **Existing app structure:** IDها + workspace + ساختار تطبیق داده می‌شوند → همان ساختار reuse می‌شود.
- **Name-only match:** رد می‌شود؛ دیتابیس هم‌نام ولی بی‌مدرک به‌عنوان متعلق به اپ پذیرفته نمی‌شود.

پیشرفت باید تعداد عملیات واقعی confirmed را منعکس کند. Retry بعد از write مبهم با reconciliation شروع می‌شود، نه create مجدد کور.

## Flow C — Today و شروع کار

1. Today باز می‌شود؛ Task cache معتبر نمایش داده یا تازه‌سازی می‌شود.
2. فهرست شامل ناتمام‌های موعد امروز و ناتمام‌های بدون موعد است.
3. کاربر Task را انتخاب می‌کند یا Focus را بدون Task شروع می‌کند.
4. اگر Task انتخاب نشده، رابطهٔ Task/Project در Focus Allocation خالی می‌ماند.
5. شروع Focus هیچ Task/Assignment property را تغییر نمی‌دهد.
6. در زمان offline از cache تازهٔ آخرین sync استفاده می‌شود؛ تازگی/زمان sync در UI قابل‌مشاهده است.

## Flow D — Focus، Break و پایان

- شروع Focus → ساخت Session Focus مستقل → ساخت Allocation Focus مستقل → timer اجرا.
- پایان طبیعی → active duration محاسبه می‌شود → رکوردها update/readback می‌شوند → prompt آغاز Break (یا Long Break) می‌آید.
- پایان Break → رکورد Break بسته می‌شود → prompt آغاز Focus بعدی می‌آید.
- هر دو prompt به رضایت کاربر نیاز دارند؛ auto-transition وجود ندارد.
- Break Allocation رابطهٔ Task Focus قبل را ارث می‌برد؛ اگر Focus بی‌Task بوده، رابطه خالی است.
- دکمهٔ stop/skip زودهنگام → مدت فعال واقعی و interrupted در Notion؛ چرخه کامل شمرده نمی‌شود.
- Fullscreen تنها رقم countdown را نمایش می‌دهد؛ پایان در fullscreen، 00:00/اعلان را نشان می‌دهد؛ prompt انتقال پس از خروج ظاهر می‌شود.

## Flow E — close/reopen، رد resume، minimize و Sleep

### بستن کامل
1. هنگام timer فعال، Close هشدار می‌دهد.
2. Cancel: timer و UI بدون تغییر می‌ماند.
3. تأیید Close: deadline باقی‌مانده ذخیره می‌شود؛ timer متوقف و process بسته می‌شود.
4. reopen: prompt با Task/نوع/remaining نشان داده می‌شود.
5. تأیید resume: همان جلسه با باقی‌مانده ادامه دارد.
6. رد resume: جلسهٔ قبلی با duration واقعی interrupted ثبت می‌شود؛ Task picker نشان داده می‌شود؛ Focus تازه پس از انتخاب Task شروع می‌شود.

### Minimize و Sleep
- Minimize: پنجره مخفی/کمینه، tray/background؛ timer ادامه می‌دهد.
- Sleep: timer pause، remaining ذخیره، recovery prompt پس از wake.
- Shut down/reboot باید مانند recovery ایمن رفتار کند؛ timer هنگام process بسته جلو نمی‌رود.

## Flow F — offline و reconnect

1. پس از setup موفق و sync Task، شبکه قطع می‌شود.
2. Timer آفلاین اجرا و Session/Allocation intent در queue رمزگذاری‌شده ذخیره می‌شوند.
3. برنامه در restart، state/queue را از storage امن دستگاه بازیابی می‌کند.
4. reconnect: queue براساس رابطه و ترتیب sync می‌شود؛ readback هر رکورد انجام می‌شود.
5. موفقیت، retryable failure، permanent failure و reconciliation-required از هم جدا نشان داده می‌شوند.
6. برای create با پاسخ گمشده، عملیات مجدد فقط وقتی انجام می‌شود که dedupe marker/ID وضعیت قبلی را روشن کند؛ وگرنه operator/user recovery لازم است.

## Flow G — زبان، theme و دسترس‌پذیری

- اجرای نخست از Windows theme پیروی می‌کند؛ کاربر override روشن/تیره می‌دهد.
- English default است؛ Persian همهٔ shell را RTL و mirror می‌کند: متن، ترتیب خواندن، alignment، ناوبری و sidebar سمت راست.
- Tab/Shift+Tab، arrow keys، Enter/Space و Escape به‌درستی کار می‌کنند.
- focus indicator، screen-reader names، state غیررنگی، اندازهٔ متن و reduced motion بررسی می‌شوند.
- Fullscreen با Escape یا کلیک بسته می‌شود؛ focus keyboard به control قبلی بازمی‌گردد.

## QA Matrix

همهٔ ردیف‌های زیر **Planned / NOT RUN** هستند. پوشش از REQ-QA-001 و معیارهای PRD مشتق شده است.

| ID | دامنه | سناریو | پذیرش / شواهد لازم |
|---|---|---|---|
| QA-AUTH-01 | ورود | Google موفق، لغو، انقضای token و هویت نامعتبر | backend فقط هویت معتبر را می‌پذیرد؛ secret در client نیست |
| QA-AUTH-02 | OAuth Notion | اجازه، لغو، code نامعتبر، refresh/revoke | Google و Notion جدا؛ هیچ token/code در log نیست |
| QA-SETUP-01 | provisioning | workspace آزمایشی خالی، ایجاد همهٔ منابع | 29 source، 82 view، readback معتبر، صفر row کپی‌شده |
| QA-SETUP-02 | setup تکراری | اجرای setup با manifest معتبر | reuse همان IDها؛ بدون duplicate |
| QA-SETUP-03 | ownership | دیتابیس هم‌نام اما بدون ID marker | reuse رد می‌شود |
| QA-SETUP-04 | checkpoint | قطع process/network بعد از هر گام | resume از آخرین confirmed بدون duplicate |
| QA-SETUP-05 | schema | unique_id، optionها، formula، rollup، relation cycles، form/chart/calendar | mapping رسمی و readback؛ unsupported با error صریح |
| QA-SETUP-06 | view fidelity | 82 view با exact filters/sorts/layouts | مطابقت کامل با منبع؛ تا وقتی config کامل نیست **Blocked** |
| QA-DATA-01 | privacy | setup و query | هیچ rowی از workspace مرجع خوانده/کپی نمی‌شود |
| QA-TASK-01 | Today | due امروز، no due، complete/cancelled، timezone edge | ناتمام‌های مقرر دیده می‌شوند؛ done/cancelled حذف |
| QA-TASK-02 | read-only | شروع/پایان Focus با Task | Task/Assignment property در Notion تغییر نمی‌کند |
| QA-SESSION-01 | Focus بی‌Task | Focus بدون picker selection | Session/Allocation ساخته؛ relation خالی |
| QA-SESSION-02 | Break inheritance | Focus taskدار و بی‌Task | Break همان relation یا رابطه خالی را می‌گیرد |
| QA-SESSION-03 | interruption | stop، skip، close decline، crash | duration واقعی؛ status interrupted؛ شمارش کامل افزایش نمی‌یابد |
| QA-SESSION-04 | readback | response مغایر یا relation ناقص | verified نمایش داده نمی‌شود؛ state pending/error می‌ماند |
| QA-OFF-01 | offline | cache بعد از setup، timer و صف محلی | timer کار می‌کند؛ token/cache/queue encrypted |
| QA-OFF-02 | sync retry | reconnect، 429/529، Retry-After، timeout مبهم | bounded retry؛ readback؛ duplicate-free |
| QA-TIMER-01 | چرخه | 25/5، تنظیم دلخواه، Long Break بعد از 4 | شمارنده و انتقال‌ها دقیق |
| QA-TIMER-02 | prompt | پایان Focus/Break | فاز بعدی تنها با تأیید شروع می‌شود |
| QA-LIFE-01 | close/reopen | cancel/confirm، resume/decline | pause روی close؛ resume prompt؛ decline => interrupted + picker |
| QA-LIFE-02 | system | minimize/tray، sleep/wake، shutdown/reboot | tray ادامه؛ Sleep/exit زمان را متوقف |
| QA-UI-01 | fullscreen | خروج با Escape/click، پایان timer | فقط digits؛ پایان 00:00 و prompt بعد از خروج |
| QA-L10N-01 | RTL/theme | English/Persian، تغییر theme و restart | ترتیب/جهت درست و theme پایدار |
| QA-A11Y-01 | دسترس‌پذیری | keyboard, screen reader, contrast, text scaling, reduced motion | بدون وابستگی صرف به رنگ؛ تمام کنترل‌ها نام/تمرکز دارند |
| QA-REL-01 | installer/update | نصب، upgrade، approval، cancel، rollback | نسخهٔ امضاشده؛ نصب فقط پس از اجازه؛ rollback امن |
| QA-ANDROID-01 | موبایل | انتخاب framework و APK | خارج از Windows MVP؛ **NOT PLANNED FOR CURRENT VALIDATION** |

## شواهد baseline موجود

فایل tests/NotionPomodoro.ContractTests/Program.cs شامل آزمون‌های قراردادی با HTTP response ساختگی و RecordingHandler است؛ source code آزمون، نتیجهٔ اجرای موفق نیست. آن آزمون‌ها رفتار فعلی مانند Live status update را هم بررسی می‌کنند که با قرارداد آیندهٔ REQ-DATA-001 ناسازگار است و باید هنگام پیاده‌سازی قرارداد جدید بازنگری شود.

این نوبت build و test اجرا نکرده است. دلیل اول دستور صریح محدودیت همین مرحله است؛ افزون‌براین .NET SDK در محیط حاضر نصب نیست و پروژه target net10.0-windows دارد. هیچ live Notion write یا تست connector اجرا نشده است.

