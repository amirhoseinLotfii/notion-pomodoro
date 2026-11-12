# Complete Requirements

## قرارداد وضعیت و منشأ

- Priority: P0 ضروری برای راه‌اندازی و هسته؛ P1 مهم برای نسخهٔ نخست؛ P2 مرحلهٔ بعد یا تکمیل.
- Decision: Confirmed یعنی انتخاب کاربر تأیید شده است.
- Implementation: Requested یعنی هنوز نباید پیاده‌سازی‌شده فرض شود.
- Source references به فایل‌های این بسته و تصمیم‌های چت اشاره دارند. رونوشت کامل زمان‌دار در دسترس نیست.
- همهٔ موارد این سند، نیازمندی محصول هدف هستند؛ وجودشان به معنی پیاده‌سازی نیست. اگر وضعیت پیاده‌سازی جداگانه نیامده، آن را Requested/Planned بدان و برای وضعیت واقعی از فایل `10_IMPLEMENTATION_STATUS.md` استفاده کن.
- عناوین، هدف، شرح، اولویت و معیار پذیرش در هر Requirement ثبت شده‌اند. وابستگی‌های صریح کنار همان مورد ذکر شده‌اند؛ هرجا منبع گفتگو وابستگی خاصی تعیین نکرده، آن را در «ردیابی تصمیم و منشأ» حدس نزده‌ایم.

## Product, Platform, Release

### REQ-PLAT-001 — حفظ فناوری Windows
شرح: WPF/XAML، C# و .NET 10 موجود حفظ شوند؛ بازنویسی/مهاجرت Stack انجام نشود.  
هدف: نگه‌داشتن برنامه و Repository موجود.  
Priority: P0. Decision: Confirmed. Implementation: Requested for future changes.  
Dependencies: ندارد.  
Acceptance: معماری هدف، تغییر را در Stack فعلی توضیح دهد و هیچ برنامهٔ مهاجرتی بدون تأیید ارائه نکند.

### REQ-PLAT-002 — برنامهٔ Windows نصب‌شدنی
شرح: محصول Windows بستهٔ نصب واقعی داشته باشد، نه فقط portable EXE.  
Priority: P1. Decision: Confirmed. Dependencies: Build/release pipeline.  
Acceptance: برنامه در ویندوز نصب‌شده دیده شود؛ uninstall و نصب نسخهٔ جدید برنامه‌ریزی شده باشند.

### REQ-REL-001 — تأیید به‌روزرسانی
شرح: برنامه نسخهٔ جدید را اعلام کند و قبل از نصب از کاربر اجازه بگیرد.  
Priority: P1. Decision: Confirmed. Dependencies: installer/update mechanism.  
Acceptance: به‌روزرسانی بی‌اجازه نصب نشود؛ failure و rollback طراحی شوند.

### REQ-MOB-001 — Android بعد از Windows
شرح: Android مرحلهٔ آینده و اولین خروجی APK مستقیم است؛ Framework انتخاب نشده.  
Priority: P2. Decision: Confirmed. Status: Planned/Framework undecided.  
Acceptance: هیچ Framework خاصی در معماری جاری تثبیت نشود؛ APK/device/emulator QA در نقشهٔ آینده باشد.

## Identity, OAuth, Notion Provisioning

### REQ-AUTH-001 — Google sign-in
شرح: کاربر با هویت Google وارد اپ شود.  
Priority: P0. Decision: Confirmed. Dependencies: OAuth client, minimal backend.  
Acceptance: هویت Google از مجوز Notion جدا مدل شود.

### REQ-AUTH-002 — OAuth جداگانهٔ Notion
شرح: اتصال Notion با مجوز صریح کاربر انجام شود.  
Priority: P0. Decision: Confirmed.  
Acceptance: توکن Notion فقط بعد از جریان OAuth معتبر باشد و در logها افشا نشود.

### REQ-AUTH-003 — یک Workspace در نسخهٔ نخست
شرح: هر Google account یک Notion workspace متصل دارد و می‌تواند آن را قطع و جایگزین کند.  
Priority: P1. Decision: Confirmed.  
Acceptance: معماری چند workspace هم‌زمان را برای MVP لازم نگیرد.

### REQ-ARCH-001 — سرویس احراز هویت حداقلی
شرح: سرویس برای Google verification و OAuth code exchange؛ فراخوانی Notion مستقیم از Client.  
Priority: P0. Decision: Confirmed at architecture level. Hosting/framework unspecified.  
Acceptance: client secret در برنامهٔ دسکتاپ قرار نگیرد؛ طرح secret management مستند شود.

### REQ-AUTH-004 — ذخیره‌سازی امن محلی
شرح: توکن‌ها در storage امن سیستم‌عامل ذخیره شوند؛ cache نیز رمزگذاری شود.  
Priority: P0. Decision: Confirmed at principle level.  
Acceptance: token در source, git, terminal logs یا chat ظاهر نشود؛ تکنولوژی دقیق جزو ADR است.

### REQ-SETUP-001 — قفل MVP تا راه‌اندازی اولیه
شرح: در اولین ورود، اپ تا تکمیل Notion OAuth و schema verification استفاده‌پذیر نباشد.  
Priority: P0. Decision: Confirmed.  
Acceptance: Today و تایمر تا setup موفق نمایان/فعال نشوند.

### REQ-SETUP-002 — ساخت خودکار در Private
شرح: بعد از OAuth، ساختار خالی در بخش Private کاربر ایجاد شود؛ انتخاب parent page داخل اپ لازم نیست.  
Priority: P0. Decision: Confirmed.  
Acceptance: ساخت در workspace مجاز کاربر باشد و به workspace توسعه‌دهنده وصل نشود.

### REQ-DB-001 — ساخت همهٔ ۲۹ منابع داده و ۸۲ نما
شرح: کل ساختار ممیزی‌شده، از جمله بخش‌های learning/habits/QA، برای هر کاربر ساخته شود؛ هیچ row data کپی نشود.  
Priority: P0. Decision: Confirmed after count disclosure.  
Dependencies: schema inventory, Notion API capability.  
Acceptance: نام‌ها، property types, options, relations و views از manifest معتبر بازسازی شوند؛ دادهٔ نمونه ایجاد نشود.

### REQ-DB-002 — استفادهٔ مجدد امن
شرح: فقط ساختارهای app-owned با IDs ثبت‌شده و validation معتبر reuse شوند؛ نام یکسان کافی نیست.  
Priority: P0. Decision: Confirmed.  
Acceptance: ساختار مشابه ولی نامرتبط به‌طور خودکار انتخاب نشود.

### REQ-DB-003 — Live-only در برنامه
شرح: فیلدها/نماهای Test/QA در Notion حفظ شوند؛ UI برنامه Test mode نداشته باشد و فقط Live records بسازد.  
Priority: P0. Decision: Confirmed, supersedes earlier “remove testing schema” interpretation.  
Acceptance: همهٔ writeهای برنامه Live باشند و UI toggle تست نداشته باشد.

### REQ-DB-004 — افزایشی و غیرمخرب
شرح: migration فقط اجزای لازم را اضافه کند؛ propertyهای موجود، داده و سفارشی‌سازی کاربر حذف یا rename نشوند.  
Priority: P0. Decision: Confirmed.  
Acceptance: differential migration و idempotency در طرح وجود داشته باشند.

### REQ-SETUP-003 — پیشرفت و ادامه‌پذیری
شرح: setup مرحله و شمارنده نشان دهد؛ هر مرحله validate شود و پس از خطای موقت از آخرین مرحله ادامه یابد.  
Priority: P0. Decision: Confirmed.  
Acceptance: progress واقعی، checkpoint، retry و no-duplicate behavior تعریف شوند.

## Tasks, Session Data, Offline

### REQ-DATA-001 — Read tasks, write sessions
شرح: تسک‌ها خوانده شوند؛ Focus/Break history نوشته شود؛ سایر task properties تغییر نکنند.  
Priority: P0. Decision: Confirmed.  
Acceptance: هیچ update به Status/Done/دیگر properties تسک انجام نشود مگر تصمیم جدید کاربر.

### REQ-TASK-001 — Today filter
شرح: Today تسک‌های ناتمامِ due today و تسک‌های ناتمام بدون موعد را نشان دهد. الگو فیلد Due Date دارد.  
Priority: P1. Decision: Confirmed.  
Acceptance: completed/archived items به‌صورت پیش‌فرض فیلتر شوند؛ منطق دقیق mapping از schema مستند شود.

### REQ-TASK-002 — Focus بدون تسک مجاز
شرح: کاربر بتواند Focus بی‌تسک شروع کند.  
Priority: P1. Decision: Confirmed.  
Acceptance: relation تسک در session/allocations در این حالت خالی بماند.

### REQ-SESSION-001 — Focus/Break مستقل
شرح: هر Focus و Break رکورد جدا داشته باشند؛ Break task relation همان Focus را به ارث ببرد.  
Priority: P1. Decision: Confirmed.  
Acceptance: رابطهٔ مدل و session type برای هر فاز مشخص باشد.

### REQ-SESSION-002 — ثبت جلسهٔ ناتمام
شرح: جلسهٔ ناتمام مدت واقعی و وضعیت جدا داشته باشد، در Notion ثبت شود و complete cycle حساب نشود.  
Priority: P1. Decision: Confirmed.  
Acceptance: status distinction و aggregate metrics تعریف شوند.

### REQ-OFF-001 — دسترسی آفلاین پس از setup
شرح: تایمر بعد از onboarding بدون اینترنت کار کند؛ task list آخرین sync به‌صورت رمزگذاری‌شده روی دستگاه cache شود.  
Priority: P1. Decision: Confirmed.  
Acceptance: وضعیت freshness و آفلاین بودن در UI مشخص باشد.

### REQ-OFF-002 — Queue و sync پس از reconnect
شرح: session records آفلاین در صف بمانند و بعداً به Notion همگام شوند.  
Priority: P0. Decision: Confirmed.  
Acceptance: idempotency جلوی duplicate rows را بگیرد؛ خطاهای دائمی و موقت تفکیک شوند.

### REQ-DEVICE-001 — تایمر محلی هر دستگاه
شرح: active timer و settings بین Windows/Android sync نشوند؛ Notion history مشترک باشد.  
Priority: P1. Decision: Confirmed.  
Acceptance: backend sync service برای timer state در scope MVP نباشد.

## Timer, Lifecycle, Interaction

### REQ-TIMER-001 — مدت‌ها و چرخه
شرح: Focus=25m و Break=5m پیش‌فرض؛ قابل‌تنظیم؛ Long Break بعد از 4 Focus با interval/duration قابل‌تنظیم.  
Priority: P1. Decision: Confirmed.  
Acceptance: تنظیمات persist شوند و timer logic بر اساس state/domain باشد.

### REQ-TIMER-002 — صدا و اعلان
شرح: 6–7 صدای کوتاه، mute، volume مطابق system، صدای جدا برای Focus/Break؛ پایان هر فاز اعلان+صدا.  
Priority: P1. Decision: Confirmed.  
Acceptance: preferenceها در settings ذخیره شوند و silent/off حالت معتبر باشد.

### REQ-TIMER-003 — تأیید انتقال فاز
شرح: پایان Focus بپرسد Break شروع شود یا نه؛ پایان Break برای Focus بعدی تأیید بخواهد.  
Priority: P1. Decision: Confirmed.  
Acceptance: هیچ phase خودکار بدون تأیید کاربر آغاز نشود.

### REQ-UI-001 — Fullscreen timer
شرح: تمام‌صفحه فقط عدد countdown را نشان دهد؛ خروج Escape یا کلیک؛ پایان در fullscreen 00:00+notification/sound و prompt پس از exit.  
Priority: P1. Decision: Confirmed.  
Acceptance: interactionهای fullscreen و keyboard testable باشند.

### REQ-LIFE-001 — خروج کامل و recovery
شرح: هنگام خروج با timer فعال هشدار؛ با تأیید آخرین remaining time ذخیره و process بسته شود؛ تایمر در زمان بسته‌بودن جلو نرود؛ بازگشت سؤال ادامه دهد.  
Priority: P0. Decision: Confirmed.  
Acceptance: crash/reopen, normal exit و recovery deterministically مشخص شوند.

### REQ-LIFE-002 — رد ادامه پس از recovery
شرح: اگر ادامه رد شد، جلسه interrupted ثبت شود، task picker بیاید و timer تازه پس از انتخاب تسک شروع شود.  
Priority: P1. Decision: Confirmed.  
Acceptance: previous record حفظ شود و complete نشود.

### REQ-LIFE-003 — Minimize و Sleep
شرح: minimize زمان را ادامه می‌دهد و اپ در tray/background فعال است؛ Sleep تایمر را متوقف و بعد از wake prompt recovery می‌دهد.  
Priority: P1. Decision: Confirmed.  
Acceptance: رفتار minimize با terminate فرق داشته باشد؛ sleep elapsed time را به Pomodoro اضافه نکند.

## UI, Localization, Accessibility

### REQ-UX-001 — ظاهر آرام و بومی
Priority: P1. Decision: Confirmed. Acceptance: native controls و آرام/متمرکز بودن جهت طراحی حفظ شود.

### REQ-UX-002 — تم
شرح: در شروع از system theme پیروی و override دستی فراهم شود. Priority: P1. Confirmed.

### REQ-L10N-001 — زبان
شرح: English default؛ Persian selectable؛ RTL کامل. Priority: P0. Confirmed. Acceptance: alignment, reading order, controls, navigation و mixed text آزمایش‌پذیر باشند.

### REQ-UX-003 — ناوبری
شرح: collapsible sidebar؛ در فارسی سمت راست؛ بخش‌های Today, Tasks, History, Settings. Priority: P1. Confirmed.

### REQ-A11Y-001 — حرکت و دسترس‌پذیری
شرح: motion ظریف و کاربردی؛ احترام به OS reduced-motion. Priority: P1. Confirmed.

## Release, QA, Documentation

### REQ-QA-001 — ماتریس آزمون
شرح: برنامهٔ QA شامل timer accuracy/recovery, API contracts, offline/idempotency, accessibility, visual QA, security و installer/update باشد. Priority: P1. Requested; test plan required, execution not authorized by this handoff.
### REQ-DOC-001 — گزارش صادقانه
شرح: هر test/build/write اجرا‌نشده صریحاً Not run ثبت شود. Priority: P0. Confirmed.

## ردیابی منشأ و آخرین تصمیم معتبر

منشأ همهٔ موارد زیر پیام‌های کاربر در همین گفتگو است؛ برای نیازمندی‌هایی که از چند پاسخ ساخته شده‌اند، مرجع تصمیم نهایی در ستون آخر آمده است. متن کامل/زمان‌دار برخی پیام‌های قدیمی در دسترس نبود؛ برای همین ردیابی به شناسهٔ Decision Log و بخش زمانی ارجاع می‌دهد، نه timestamp ساختگی.

| Requirement IDs | منشأ درخواست | هدف/دلیل مشترک | آخرین تصمیم معتبر |
|---|---|---|---|
| REQ-PLAT-001 | درخواست اولیهٔ حفظ اپ و repository | توسعهٔ محصول موجود بدون مهاجرت فناوری | D-01 |
| REQ-PLAT-002, REQ-REL-001 | پاسخ‌های کاربر دربارهٔ نصب برنامه روی دستگاه و به‌روزرسانی | توزیع Windows به‌صورت برنامهٔ نصب‌شده و قابل‌کنترل | D-15 |
| REQ-MOB-001 | پاسخ‌های کاربر دربارهٔ APK و به‌تعویق‌انداختن انتخاب framework | حفظ اختیار انتخاب stack پس از آماده‌شدن Windows | D-16 |
| REQ-AUTH-001, REQ-AUTH-002 | پاسخ‌های کاربر دربارهٔ Google social login و اجازهٔ جداگانهٔ Notion | تفکیک هویت اپ از دسترسی workspace | D-04, D-05 |
| REQ-AUTH-003 | تصمیم نسخهٔ نخست دربارهٔ حساب و workspace | محدودکردن پیچیدگی MVP و امکان قطع/تعویض اتصال | D-06 |
| REQ-ARCH-001, REQ-AUTH-004 | پاسخ کاربر دربارهٔ روش OAuth و حفظ اعتبارنامه | حفاظت از secret و توکن؛ جزئیات hosting هنوز باز است | D-05, D-23 |
| REQ-SETUP-001, REQ-SETUP-002, REQ-SETUP-003 | پاسخ‌های کاربر دربارهٔ راه‌اندازی خودکار، محل ایجاد و پیشرفت | onboarding قابل‌اعتماد بدون ساخت دستی توسط کاربر | D-09, D-10, D-14 |
| REQ-DB-001 | درخواست صریح ساخت کل ساختار بدون داده؛ سپس انتخاب همهٔ منابع | فراهم‌کردن workspace مستقل با همان ساختار، بدون اطلاعات شخصی | D-07, D-08 |
| REQ-DB-002 | پاسخ دربارهٔ بررسی ساختار موجود و تشخیص مالکیت | جلوگیری از اتصال تصادفی به دیتابیس هم‌نامِ نامرتبط | D-11 |
| REQ-DB-003 | پاسخ نهایی دربارهٔ حفظ کل ساختار و اجرای Live در اپ | نگه‌داشتن QA/Test در template بدون امکان نوشتن تستی از UI | D-13 |
| REQ-DB-004 | تصمیم دربارهٔ ساخت و به‌روزرسانی ساختار | جلوگیری از حذف داده یا تغییرات سفارشی کاربر | D-12 |
| REQ-DATA-001 | الزامات ادغام Notion و رفتار read/write ثبت‌شده در اسناد پروژه | خواندن کارها و نگهداری تاریخچه بدون تغییر وضعیت تسک | D-18؛ جزئیات API نیازمند بازبینی schema است |
| REQ-TASK-001, REQ-TASK-002 | پاسخ‌های کاربر دربارهٔ صفحهٔ Today و امکان Focus بدون انتخاب کار | شروع سریع و پشتیبانی از تسک‌های موعددار/بدون موعد | D-17 |
| REQ-SESSION-001 | پاسخ‌های کاربر دربارهٔ ثبت Focus و Break در Notion | تاریخچهٔ قابل‌تفکیک و رابطهٔ Break با کار قبلی | D-18 |
| REQ-SESSION-002, REQ-LIFE-002 | پاسخ‌های کاربر دربارهٔ توقف/عدم ادامهٔ Pomodoro | ثبت درست جلسهٔ نیمه‌تمام و جلوگیری از شمارش تکمیل نادرست | D-19, D-21 |
| REQ-OFF-001, REQ-OFF-002, REQ-DEVICE-001 | تصمیم‌های کاربر دربارهٔ استفادهٔ آفلاین و همگام‌سازی | ادامهٔ کار پس از setup، با تاریخچهٔ مشترک اما تایمر محلی | D-23 |
| REQ-TIMER-001, REQ-TIMER-002 | پاسخ‌های کاربر دربارهٔ زمان‌ها، چرخه و صدا | رفتار قابل‌تنظیم و تحت کنترل کاربر | D-20 |
| REQ-TIMER-003 | پاسخ کاربر دربارهٔ تأیید جابه‌جایی فاز | جلوگیری از شروع بی‌اجازهٔ فاز بعد | D-24 |
| REQ-UI-001 | پاسخ کاربر دربارهٔ تمام‌صفحه و نمایش صرفاً عدد countdown | تمرکز در حالت تمام‌صفحه | D-25 |
| REQ-LIFE-001, REQ-LIFE-003 | پاسخ‌های کاربر دربارهٔ بستن اپ، tray، لپ‌تاپ و Sleep | توقف قطعی و بازیابی وضعیت بدون جلو رفتن مخفی تایمر | D-21, D-22 |
| REQ-UX-001, REQ-UX-002, REQ-UX-003, REQ-L10N-001, REQ-A11Y-001 | انتخاب‌های کاربر دربارهٔ ظاهر، تم، زبان، RTL و حرکت | رابط آرام، بومی، قابل‌دسترس و درست برای فارسی | D-02, D-03 |
| REQ-QA-001, REQ-DOC-001 | دستور اولیهٔ نصب/اعتبارسنجی و گزارش نهایی صادقانه | جلوگیری از ادعای تست یا نصب بدون شواهد | درخواست اولیهٔ کاربر و D-23؛ اجرای تست محصول در این handoff انجام نشده است |


