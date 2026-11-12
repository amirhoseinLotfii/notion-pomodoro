# Notion Provisioning و Sync

وضعیت: الزامات محصول برای ۲۹ منبع داده و ۸۲ نما تأیید شده‌اند. این سند طرح فنی قابل‌بازبینی است؛ هیچ create/update/delete به Notion انجام نشده است.

## Source of truth و مرز داده

مبنای ساختار، فایل Product Discovery/notion-schema-inventory.json با تولید 2026-11-11 و ممیزی فقط‌خواندنی است. گزارش هیچ row یا مقدار شخصی ندارد. هدف ساخت ساختاری خالی در Private workspace خود کاربر است؛ از دیتابیس شخصی توسعه‌دهنده خواندن/کپی انجام نمی‌شود.

تصمیم‌های محصول:
- تمام ۲۹ منبع و ۸۲ view، شامل Study/Learning، Habits و QA/Test، در ساختار تازه وجود داشته باشند.
- Test/QA schema حفظ شود؛ UI برنامه حالت Test ندارد و اپ فقط رکوردهای Live خودش را می‌نویسد.
- ساختار موجود فقط با IDهای ذخیره‌شده و اعتبارسنجی مالکیت/ساختار مجدداً استفاده می‌شود؛ نام به‌تنهایی معیار نیست.
- migration افزایشی است؛ حذف/rename و بازنویسی customization ممنوع.
- برنامه Taskها را می‌خواند و سابقهٔ Session/Allocation می‌نویسد؛ propertyهای Task را تغییر نمی‌دهد.

## فهرست ساختار مبنا

ستون «Relation» تعداد رابطه‌هایی است که در inventory برای منبع مبدأ ثبت شده؛ «Views» تعداد نماهای ذخیره‌شده در همان منبع است.

| منبع دادهٔ دقیق | Properties | Relations | Views |
|---|---:|---:|---:|
| ⏱️ Sessions | 25 | 2 | 1 |
| ✍️ Math Attempts | 19 | 2 | 1 |
| 📝 Assessments | 13 | 2 | 1 |
| 🧠 Skills | 19 | 2 | 1 |
| Assessments | 31 | 6 | 9 |
| Concepts | 18 | 1 | 1 |
| Daily Reports | 19 | 1 | 1 |
| Events | 26 | 8 | 2 |
| Goals | 16 | 5 | 1 |
| Habit Log | 9 | 1 | 1 |
| Habits | 9 | 2 | 1 |
| Key Results | 8 | 1 | 1 |
| Math Attempts | 64 | 5 | 5 |
| Math Exercises | 17 | 4 | 3 |
| Mistake Types | 5 | 1 | 1 |
| Mistakes | 17 | 2 | 1 |
| My meetings | 3 | 0 | 1 |
| Plans | 9 | 3 | 1 |
| Projects | 31 | 8 | 1 |
| Resources | 18 | 4 | 1 |
| Session Allocations | 15 | 4 | 4 |
| Sessions | 65 | 7 | 19 |
| Skills | 27 | 8 | 6 |
| Stats | 10 | 0 | 1 |
| Status Log | 7 | 1 | 1 |
| Strategies | 7 | 1 | 1 |
| Task Assignments | 34 | 8 | 7 |
| Tasks | 29 | 8 | 2 |
| Weekly Reviews | 21 | 2 | 6 |
| **جمع** | — | **99** | **82** |

شمار نوع view: 62 table، 4 calendar، 4 form_editor، 10 chart، 2 board. در 44 view دست‌کم یک filter و در 17 view دست‌کم یک sort گزارش شده است. شمارش وجود filter/sort جایگزین محتوای واقعی تنظیمات نیست.

نام و نوع هر یک از ۸۲ view به‌همراه شمار filter/sort در 22_SCHEMA_VIEW_CHECKLIST.md ردیف شده است.

نام‌های دارای emoji و بدون emoji، مانند Sessions/⏱️ Sessions و Skills/🧠 Skills، منبع مستقل‌اند. ادغام یا انتخاب بر اساس شباهت اسم ممنوع.

زنجیرهٔ مهم برای MVP که در handoff ثبت شده:
Sessions ← Session Allocations ← Task Assignments ← Tasks.
Inventory همچنین نام و target هر relation را گزارش می‌کند؛ بااین‌حال جزئیات تنظیمات API، دوطرفه‌بودن/نام property مقابل و رفتار ایجاد واقعی باید در schema readback تأیید شوند.

## محدودیت آمادگی migration

Inventory مرجع، payload قابل‌ارسال به API نیست:
- ۱۵ property با نوع نمایشی auto_increment_id و نام Record ID دارد؛ باید با نوع رسمی unique_id تطبیق و برای هر prefix اعتبارسنجی شوند. در API رسمی Notion مقدار عددی unique_id خودکار اختصاص داده می‌شود و توسط client نوشته نمی‌شود؛ [Data source property object](https://developers.notion.com/reference/property-object).
- چهار فرم با نوع connector یعنی form_editor گزارش شده‌اند. API رسمی view نوع form را می‌شناسد، اما هم‌ارزی تنظیمات و تجربهٔ این form_editorها اثبات نشده است؛ [Create a view](https://developers.notion.com/reference/create-view).
- فرمول‌ها، Rollupها، گزینه‌ها و جزئیات دقیق ۸۲ view (شرط‌های filter، sort، layout/config) به‌شکل payload کامل در inventory نیستند.
- propertyها شمارش و نوع دارند؛ migration باید گزینه‌ها/فرمول‌ها/رابطه‌ها را از منبع مرجع کامل بگیرد و پیش از ساخت، نگاشت را اعتبارسنجی کند.
- هیچ schema provisioning واقعی یا آزمون API در این handoff انجام نشده است.

## طرح provisioning پیشنهادی

### مرحلهٔ 0 — احراز و مجوز

1. Google identity برنامه را بررسی می‌کند؛ بعد کاربر Notion OAuth مستقل را اجازه می‌دهد.
2. Notion workspace از مسیر رسمی OAuth انتخاب می‌شود؛ انتخاب parent page به کاربر تحمیل نمی‌شود.
3. پس از OAuth، ساخت محتوا بدون تعامل اضافه ممکن است. حذف parent در درخواست، محتوای integration را در بخش Private کاربر قرار می‌دهد؛ این رفتار در [Preparing for users](https://developers.notion.com/guides/connections-and-tokens/oauth-integrations/preparing-for-users) توضیح داده شده است.
4. حداقل capabilityهای لازم برای ایجاد/ویرایش content و views بررسی می‌شود؛ نبود دسترسی با خطای مشخص متوقف می‌شود.

### مرحلهٔ 1 — بازیابی یا تشخیص setup قبلی

1. manifest با ۲۹ source ID و ۸۲ view IDهای ثبت‌شده خوانده شود.
2. هر ID با workspace اتصال‌داده‌شده، source title/type و checksum ساختار مورد انتظار readback شود.
3. reuse فقط وقتی همهٔ موارد قابل‌مالکیت و ساختاری سازگارند مجاز است.
4. اگر manifest ناقص/نامعتبر است، در هر منبع IDدارشده تطبیق انجام شود؛ صرفاً نام matching کافی نیست.
5. مشکل unresolved ownership به حالت repair/manual recovery با توضیح می‌رود؛ ساخت موازی روی احتمال duplicate، خودکار ادامه پیدا نمی‌کند.

**پیشنهاد باز:** manifest پایدار بین نصب دوباره یا دستگاه دوم باید کجا بماند؟ فقط ذخیرهٔ محلی به‌تنهایی برای دستگاه تازه کافی نیست. نامزدها در ADR-003 هستند؛ انتخاب backend metadata یا صفحهٔ marker در Notion هنوز تأیید نشده است.

### مرحلهٔ 2 — ایجاد منابع پایه

1. پیش از شروع، کل source manifest و mapping property/viewها parse و خطاهای نام/نوع/وابستگی گزارش شوند.
2. ۲۹ data source ایجاد شوند تا ID همهٔ مقصدهای relation موجود باشد.
3. database پیش‌فرض ایجادشده هنگام ساخت data source ثبت شود؛ Notion برای database ساخته‌شده یک data source و default table view برمی‌گرداند. همان table view با جدول هدف تطبیق داده شود تا duplicate view ساخته نشود.
4. فقط propertyهای مستقل پایه ساخته شوند؛ relation/rollupهای وابسته به source IDها پس از آماده‌شدن همهٔ sourceها اضافه شوند.

### مرحلهٔ 3 — Relation، formula و rollup

1. ۹۹ relation با source و target دقیق inventory به مقصدهای IDدار وصل شوند.
2. ساختار چرخه‌ای است؛ بنابراین همهٔ sourceها پیش از افزودن linkها موجود باشند.
3. formulaها و rollupها پس از رابطه/Propertyهای وابسته ایجاد شوند.
4. نوع و optionهای select/multi-select/number/date/text/title و propertyهای سیستم با readback بررسی شوند.
5. اختلاف با schema منبع خودکار با حذف/rename اصلاح نشود؛ setup متوقف و جزئیات mismatch نمایش داده شود.

### مرحلهٔ 4 — نماها

1. ۸۲ view با نوع رسمی سازگار ساخته/تطبیق شوند.
2. ۶۲ table باید با view پیش‌فرض یا view مورد انتظار mapping شود؛ ساخت table اضافی بر اساس شمارش صرف ممنوع.
3. calendar/chart/board/form باید به payload/config رسمی نگاشت شوند.
4. چون filter/sortهای واقعی inventory نشده‌اند، برای هر view نام/type کافی نیست. قبل از provisioning قابل‌قبول، فایل schema مرجع با مقدارهای کامل view configs لازم است.
5. پس از ایجاد هر view، ID و type و پیکربندی readback شوند.

### مرحلهٔ 5 — تأیید و بازکردن برنامه

Setup فقط وقتی complete است که:
- تمام ۲۹ source ID معتبر و متعلق به workspace مجاز باشند.
- هر source properties و relations مورد انتظار را پس از readback داشته باشد.
- هر ۸۲ view ثبت و type/configهای مورد انتظار تأیید شده باشد.
- manifest با checkpoint آخر ذخیره شده باشد.
- هیچ row شخصی منتقل نشده باشد.
- ساختار partial در UI به‌عنوان «آماده» نشان داده نشود.

## پیشرفت، checkpoint و بازیابی

**پیشنهاد:** برای هر گام یک رکورد محلی رمزگذاری‌شده با operation ID، schema version، source/view identity، attempt count، وضعیت و زمان last response ذخیره شود. وضعیت‌های پیشنهادی: pending، sending، confirmed، retry-after، reconciliation-required، blocked، failed-terminal.

- پیشرفت از عملیات confirmed / کل عملیات مشتق می‌شود؛ progress bar ساختگی یا مرحلهٔ API که هنوز اجرا نشده نشان داده نمی‌شود.
- پس از crash، operationهای confirmed حفظ و عملیات sending با readback reconcile می‌شوند.
- 429 و 529 با رعایت Retry-After و سقف تلاش retry می‌شوند؛ سایر خطاها براساس کد/status دسته‌بندی می‌شوند. [Request limits](https://developers.notion.com/reference/request-limits).
- create timeout مبهم است؛ قبل از retry لازم است ID پاسخ قبلی یا marker عملیاتی در Notion پیدا شود.
- وقتی تطبیق امن ناممکن است، وضعیت blocked نشان داده می‌شود و duplicate ساخته نمی‌شود.

## قرارداد خواندن Task و نوشتن تاریخچه

- Today می‌خواند: Tasks، Task Assignments و relationهای لازم؛ کارهای ناتمام موعد امروز و بدون موعد را نشان می‌دهد.
- Task properties فقط read-only هستند؛ شروع Focus status Task/Assignment را تغییر نمی‌دهد.
- هر Focus و Break یک Session و یک Session Allocation دارد.
- Break relation را از Focus قبل به ارث می‌برد؛ Focus بی‌Task باعث relation خالی در Break می‌شود.
- پایان کامل: duration واقعی فعال، endedAt و status کامل.
- interrupted: duration واقعی فعال، endedAt و status interrupted؛ در شمار Focusهای کامل وارد نمی‌شود.
- رکوردهای Live-only با قرارداد schema همان workspace نوشته می‌شوند. Test mode از UI و درخواست نوشتن اپ حذف است.
- Session/Allocation قبل و بعد از write readback می‌شوند؛ verified یعنی تمام relation/propertyهای لازم مطابق‌اند.

## Idempotency برای Session/Allocation

Notion create در سند فعلی این handoff، idempotency key ورودیِ قابل‌استفادهٔ client را اثبات نمی‌کند. یک درخواست ممکن است در سرور موفق شود ولی پاسخ آن به client نرسد؛ retry ساده می‌تواند duplicate بسازد.

**پیشنهاد مشروط:** operation UUID پایدار برای هر Session/Allocation در property قابل-query و app-owned ذخیره شود، یا مکانیزم رسمی معادل با مدرک API انتخاب شود. این property می‌تواند migration افزایشی باشد، اما تغییر schema و نام دقیق آن تا ADR/تأیید نهایی باز است. تا پیش از آن:
- برای پاسخ مبهم auto-create تکراری اجرا نشود.
- مورد به reconciliation-required برود.
- UI sync ناموفق یا نامطمئن را پنهان نکند.
- نیازمندی idempotent sync هنوز برای پیاده‌سازی full **Blocked** است.

## رفتار sync آفلاین

1. پس از setup، snapshot Taskهای موردنیاز با workspace ID و زمان آخرین refresh رمزگذاری‌شده ذخیره شود.
2. در قطع شبکه، timer ادامه می‌یابد و پایان Session/Allocation در صف encrypted نگهداری می‌شود.
3. هر operation رابطهٔ منطقی با Focus/Break و operation UUID پایدار دارد.
4. reconnect، صف را با ترتیب رابطه‌ها می‌فرستد؛ backoff دارای سقف و UI وضعیت دارد.
5. موفقیت فقط پس از readback تأیید می‌شود.
6. timeout نامطمئن reconcile می‌شود؛ duplicate-avoidance باید قبل از ادعای sync idempotent طراحی شود.

## آزمون‌های لازم پیش از اجرا

- فقط workspace آزمایشی خالی و مجاز؛ هرگز workspace واقعی/Live کاربر.
- ایجاد ۲۹/۸۲، relationهای چرخه‌ای، formulas/rollups، انواع view و readback.
- interrupt پس از هر checkpoint و resume؛ تست timeout پس از create.
- setup تکراری، reconnect، 429/529، Retry-After، 401/403 و revocation.
- invariant عدم کپی rowها و عدم update Task.
- هیچ‌یک از این آزمون‌ها در این نوبت اجرا نشده است.

