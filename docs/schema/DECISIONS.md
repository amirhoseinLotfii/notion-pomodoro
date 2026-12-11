# تصمیم‌های شِما — notion-schema.v1

مرجع بازبینی: هر تصمیم اینجا همراه دلیل ثبت شده است؛ مالک می‌تواند بدون خواندن کد آن‌ها را تأیید یا رد کند. فایل شِما: `schema/notion-schema.v1.json`.

## وضعیت منابع

| منبع | وضعیت |
|---|---|
| `schema/source/notion-export-current.md` | **در دسترس نیست** — فایل آپلودشده در بازآوری سندباکس از دست رفت و هیچ مسیر بازیابی از آن باقی نماند. تا بارگذاری دوباره، همهٔ برچسب‌های EXPORT با `exportVerified: false` علامت خورده‌اند و فقط از توصیف مالک در پیام تسک منبع دارند. |
| `PROJECT_HANDOFF/19` (شمارش هدف) | ملاک هدف: ۲۹ منبع، ۸۲ view، ۹۹ رابطه، ۱۵ auto_increment_id |
| `PROJECT_HANDOFF/22` (نام/نوع ۸۲ view) | ملاک نام و نوع viewها |

## تصمیم ۱ — هدف در برابر وضعیت فعلی؛ مهاجرت فقط افزایشی

Export وضعیت فعلی کوچک‌تری نسبت به هدف سند ۱۹ نشان می‌دهد. هدف = سند ۱۹؛ وضعیت فعلی = export. هیچ property/گزینه/منبعی حذف یا تغییرنام نمی‌شود.

| منبع | export (فعلی) | هدف (سند ۱۹) | تصمیم |
|---|---:|---:|---|
| Tasks | ۵ | ۲۹ | فایل export در دسترس نیست؛ فهرست دقیق ۵ property فعلی PENDING است. هر property غایب پس از دریافت export یا ADDITIVE (اگر مسیر MVP نیاز داشته باشد) یا PENDING_EXPORT (آیتم‌های roadmap) تصمیم‌گیری می‌شود. |
| Task Assignments | ۹ | ۳۴ | همان سیال بالا |
| Sessions | ۱۴ | ۲۵ | همان سیال بالا |
| Session Allocations | ۹ | ۱۵ | همان سیال بالا |

تا زمان دریافت export، هیچ property حدسی ساخته نمی‌شود؛ provisioner مسیر شِما فقط ستون title می‌سازد. شمارش‌های بالا از پیام مالک در تسک نقل شده‌اند و به‌محض بارگذاری export تأیید/اصلاح می‌شوند.

## تصمیم ۲ — وضعیت Interrupted (R-10)

- سه گزینهٔ فعلی Status طبق export: Running، Completed، Voided (`exportVerified: false` تا بارگذاری فایل).
- گزینهٔ **Interrupted** با برچسب **ADDITIVE** بر اساس قاعدهٔ R-10 (جلسهٔ قطع‌شده به‌صورت Interrupted همگام می‌شود) اضافه شده است — این گزینه در کد فعلی (`MarkSessionInterruptedAsync`) پیاده و با تست پوشش داده شده است (نوشتن + readback).
- رنگ `orange` موقت و **ASSUMPTION** است تا با legend رنگ export تطبیق داده شود.

## تصمیم ۳ — مرجع واحد Test/Live

**Data Mode مرجع است؛ isTest مشتق.** پیشنهاد سند پذیرفته شد چون Data Mode سه‌وضعتی قابل‌گسترش است و در queryهای خواندن (GetRecentSessions/GetActiveAssignments) قبلاً ملاک است. قاعده: `isTest = (Data Mode == "Test")` و هر دو همیشه با هم نوشته می‌شوند. تست‌ها: `SessionWrite_IncludesTimezoneAndBothMinuteFields` (Test)، `LiveSessionWrite_KeepsDataModeAndIsTestInAgreement` (Live) و readback اختیاری isTest در `Readback()`.

## تصمیم ۴ — Projects و ۲۳+۱ منبع دیگر

- ۲۴ منبع (به‌جز ۴ منبع هستهٔ export و «My meetings») با `source: PENDING_EXPORT` و وضعیت «not provisioned» ثبت شده‌اند؛ propertyهای آن‌ها **اختراع نمی‌شوند**.
- دو رابطه به Projects (Task Assignments→Project و Session Allocations→Project) `PENDING_EXPORT` هستند؛ provisioner آن‌ها را **fail-closed** رد می‌کند: اگر target در manifest provision نشده باشد، هیچ رابطه‌ای ساخته نمی‌شود و ردشدن با دلیل در `SkippedItems` ثبت می‌شود (تست: `ProvisionFromSchema_FailClosedOnMissingProjects`).
- مسیر قدیمی app-core-v1 (`ProvisionCoreAsync`) که Projects را خودش می‌سازد، دست‌نخورده ماند (fallback فعلی؛ برای ساخت fresh workspace در MVP). این مسیر هرگز به منبع ناموجود رابطه نمی‌سازد چون Projects را پیش از رابطه‌ها ایجاد می‌کند.
- نوشتن در Session Allocation فقط زمانی Project را لینک می‌کند که assignment حاوی ProjectId باشد؛ نبود Projects خطای زمان پایان جلسه نمی‌دهد.

## تصمیم ۵ — ۸۲ view

فقط **۴ view پیش‌فرض** چهار منبع هسته provision می‌شوند (به view پیش‌فرضِ هنگام ساخت database نگاشت می‌شوند، نه ساخت تکراری). بقیهٔ ۷۸ view با برچسب DOC22 (نام/نوع) و `PENDING_EXPORT` (پیکربندی) ثبت و **ساخته نمی‌شوند** — چون filter/sort/layout در هیچ منبع باقی‌مانده‌ای نیست (تصریح سند ۲۲) و ساخت view بی‌پیکربندی برای نوع‌های calendar/chart/board/form گمراه‌کننده است. هدف ۸۲ در تست‌ها نگه داشته شده و شمار واقعی provisioned (۴) جداگانه assert می‌شود تا موفقیت شمار هدف، پوشش‌دهندهٔ مجموعهٔ کوچک‌تر واقعی نباشد.

## تصمیم ۶ — ۱۵ unique_id و ۴ form_editor

هر دو **PENDING_EXPORT** و به‌طور پیش‌فرض provision نمی‌شوند. چهار تست عمداً شکست‌خوردهٔ `ProvisionerTargetSchemaTests` این بخش‌ها را با نام صریح export گم‌شده نگه می‌دارند تا با موفقیت شمارش‌ها اشتباه گرفته نشوند: `TargetSchema_All29SourcesResolvedFromExport`، `TargetSchema_All82ViewsProvisionable`، `TargetSchema_UniqueIdPrefixesKnown`، `TargetSchema_NoUnresolvedItemsRemain`.

## تصمیم ۷ — فرمول‌ها

سه فرمول export (Time Validation، Data Check، Validation State) **دقیقاً** همان‌طور که هستند استفاده می‌شوند؛ فقط Validation State در هستهٔ فعلی code شده و دو فرمول Sessions از export (که فایلش در دسترس نیست) pending است. متن فرمول‌های موجود در کد بدون تغییر ماند و شکل داده با fake API تست می‌شود.

## تصمیم ۸ — روابط

روابط مطابق export/زنجیرهٔ سند ۰۸: یک‌طرفه‌ها یک‌طرفه می‌مانند (مثلاً Task Assignments→Project تا وقتی export برعکس را نشان دهد). نام property مقابل (synced) فقط برای ۴ رابطهٔ هسته در کد موجود است؛ تأیید نهایی نام‌ها و دوطرفه‌بودن با export (برچسب PENDING_EXPORT روی همهٔ روابط شِما).

## تصمیم ۹ — دادهٔ شخصی و آزمون مالک

«My meetings» و «Math Scratchpad Staging QA — Synthetic Data» در `excludedSources` با وضعیت EXCLUDED ثبت شده‌اند؛ برنامه هرگز query، نوشتن یا شمارش ردیف آن‌ها انجام نمی‌دهد و provisioner آن‌ها را skip می‌کند. Staging QA اصلاً در هدف ۲۹ سند ۱۹ نیست.

## تصمیم ۱۰ — غلط‌های تایپی export

فایل export تغییر نمی‌کند (وقتی بارگذاری شد، unchanged کامیت می‌شود). برچسب‌های «انتخاح/انتخاض» فقط label منبع‌اند؛ در شِما از نام صحیح گزینه‌ها استفاده می‌شود.
