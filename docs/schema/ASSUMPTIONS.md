# مفروضات و موارد PENDING_EXPORT — notion-schema.v1

این سند همهٔ موارد `ASSUMPTION` (انتخاب مهندسی بدون منبع) و `PENDING_EXPORT` (نامشخص تا دریافت export) فایل `schema/notion-schema.v1.json` را فهرست می‌کند. **شِما فراتر از شش منبع export در برابر ورک‌اسپیس واقعی مالک تأیید نشده است.**

## مسدودی اصلی

فایل `schema/source/notion-export-current.md` در بازآوری سندباکس از دست رفت و commit نشد. تا بارگذاری دوباره توسط مالک، برچسب‌های EXPORT فقط بر اساس توصیف مالک در پیام تسک‌اند و `exportVerified: false` دارند.

## PENDING_EXPORT (تا دریافت export پروویژن نمی‌شوند)

| # | مورد | شمار | دلیل |
|---|---|---:|---|
| ۱ | منابع دادهٔ غیرهسته (شامل Projects) | ۲۴ | خارج از شش منبع export؛ propertyها اختراع نمی‌شوند |
| ۲ | propertyهای ۴ منبع هسته | ۵۹۱ هدف / ۵+۹+۱۴+۹ فعلی | نام/نوع/گزینه‌های دقیق از export گرفته می‌شود |
| ۳ | viewهای غیرپیش‌فرض | ۷۸ از ۸۲ | filter/sort/layout در هیچ منبعی نیست |
| ۴ | روابط به Projects | ۲ | fail-closed تا Projects وجود داشته باشد |
| ۵ | روابط منابع غیرهسته | ۹۵ − ۴ = ... (باقی ۹۹) | نام property و target نامشخص |
| ۶ | نگاشت ۱۵ auto_increment_id → unique_id و prefixها | ۱۵ | فقط شمار کل در سند ۱۹ هست |
| ۷ | ۴ view از نوع form_editor | ۴ | نگاشت به نوع رسمی form اثبات نشده |
| ۸ | فرمول‌های Time Validation و Data Check سند export | ۲ | متن دقیق از export |

## ASSUMPTION (انتخاب مهندسی)

| # | مورد | انتخاب | دلیل |
|---|---|---|---|
| ۱ | رنگ گزینهٔ Interrupted | نارنجی | تا تطبیق با legend رنگ export موقت است؛ با هیچ رنگ فعلی شناخته‌شده تداخل ندارد |
| ۲ | endpoint و بدنهٔ ساخت view | `POST data_sources/{id}/views` با `{name, type}` | فقط با fake API آزمون شده؛ با API واقعی Notion تأیید نشده |
| ۳ | سیاست view پیش‌فرض | اولین view table هر منبع هسته با default view نگاشت می‌شود | طبق مرحلهٔ ۴ سند ۱۹ تا duplicate ساخته نشود |

## آیتم‌های پذیرفته‌شدهٔ ADDITIVE

| مورد | قاعده |
|---|---|
| گزینهٔ Status = Interrupted (رنگ نارنجی) | R-10 |
| قاعدهٔ `isTest = (Data Mode == "Test")` | تصمیم ۳ — مرجع بودن Data Mode |
