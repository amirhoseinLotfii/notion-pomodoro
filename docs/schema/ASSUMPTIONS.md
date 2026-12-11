# مفروضات بازسازی شِما — notion-schema.v1

این سند همهٔ مفروضات فایل `schema/notion-schema.v1.json` را فهرست می‌کند. فایل مذکور یک **پیش‌نویس (DRAFT)** است که پس از گم‌شدن `Product Discovery/notion-schema-inventory.json` فقط از سه سند باقی‌مانده بازسازی شده است و **تا تأیید مالک نباید برای provisioning واقعی Notion به‌کار رود**.

## منبع بازسازی

- `PROJECT_HANDOFF/19_NOTION_PROVISIONING_AND_SYNC.md` — شمار property/relation/view هر ۲۹ منبع، جمع ۹۹ رابطه و ۸۲ view، انواع view و طرح checkpoint/بازیابی.
- `PROJECT_HANDOFF/22_SCHEMA_VIEW_CHECKLIST.md` — نام، نوع و شمار filter/sort هر ۸۲ view.
- `PROJECT_HANDOFF/08_DATABASE_API_INTEGRATIONS.md` — زنجیرهٔ اصلی روابط و معنای فیلدها.

هر مقداری که در این سه سند نبود، در JSON با `"status": "ASSUMPTION"` و دلیل مشخص علامت خورده است. هیچ مقداری خارج از اسناد به‌عنوان fact ثبت نشده است.

## چه چیزهایی fact است (از اسناد)

- شمار ۲۹ منبع، ۸۲ view، ۹۹ رابطه؛ انواع view: ۶۲ table، ۴ calendar، ۴ form_editor، ۱۰ chart، ۲ board؛ ۴۴ view با filter و ۱۷ view با sort.
- نام و نوع گزارش‌شدهٔ هر ۸۲ view و شمار filter/sort آن‌ها (سند ۲۲).
- شمار property و relation هر منبع (سند ۱۹).
- ۶ رابطهٔ fact زنجیرهٔ اصلی (سند ۰۸ + کد فعلی app-core-v1): Subtasks، Task، Project (دو رابطهٔ Task Assignments)، و سه رابطهٔ Session Allocations.

## مفروضات (ASSUMPTION)

| # | موضوع | شرح | ریسک اگر نادرست باشد |
|---|---|---|---|
| ۱ | propertyهای همهٔ منابع | نام، نوع و گزینه‌های دقیق ۵۹۱ property شناخته‌شده نیست؛ فقط شمار هر منبع معلوم است. Provisioner فعلاً فقط ستون title می‌سازد. | ساختار ناقص؛ خواندن/نوشتن داده روی منابع غیرهسته ممکن نمی‌شود |
| ۲ | ۹۳ رابطهٔ باقی‌مانده از ۹۹ | نام property و target این روابط فقط در inventory گم‌شده بود | روابط حلقه‌ای و cross-source ساخته نمی‌شوند |
| ۳ | پیکربندی هر ۸۲ view | مقادیر filter، sort، layout و پیکربندی chart/board هرگز به payload مهاجرت منتشر نشده بودند (تصریح سند ۲۲) | viewها فقط نام/type دارند؛ فیلترهای QA نتیجهٔ متفاوت می‌دهند |
| ۴ | نگاشت form_editor → form | ۴ view با نوع connector یعنی form_editor به نوع رسمی `form` نگاشت شده‌اند؛ هم‌ارزی توسط API اثبات نشده (تصریح سند ۱۹) | تجربهٔ فرم Quick Capture ممکن است متفاوت باشد |
| ۵ | ۱۵ property با نوع نمایشی auto_increment_id | توزیع بین منابع، prefix هر کدام و نوع رسمی unique_id نامشخص است | شمارهٔ رکورد Notion با ساختار قبلی هم‌خوان نمی‌شود |
| ۶ | نقطهٔ پایان و بدنهٔ Views API | مسیر `POST data_sources/{id}/views` و بدنهٔ آن در برابر API واقعی آزمایش نشده | ممکن است نگاشت دوباره لازم شود |
| ۷ | متن فرمول‌ها و rollupها | هیچ فرمول/rollup جدیدی تعریف نشده؛ فقط دو فرمول هستهٔ app-core-v1 موجود است | محاسبات QA در منابع غیرهسته غایب‌اند |
| ۸ | نام property مقابل (synced) روابط جدید | برای روابط غیر از ۶ رابطهٔ fact نامشخص است | تعارض نام هنگام ساخت dual relation |
| ۹ | تطبیق default view | اولین view از نوع table هر منبع با view پیش‌فرضِ هنگام ساخت database تطبیق داده می‌شود نه اینکه دوباره ساخته شود (طبق مرحلهٔ ۴ سند ۱۹) | اگر Notion رفتار دیگری داشته باشد، شمار view نهایی ۵۳+۲۹ می‌شود |

## تصمیم‌های طراحی بازسازی

- Provisioner مسیر جدید `ProvisionFromSchemaAsync` را **فقط** با شیء schema صریح اجرا می‌کند و در هیچ مسیر پیش‌فرض برنامه فراخوانی نمی‌شود (قاعدهٔ ۳ بازسازی).
- ترتیب ساخت طبق سند ۱۹: ابتدا هر ۲۹ data source، سپس روابط fact، سپس فرمول/rollup (غایب)، سپس viewها.
- پس از هر create، checkpoint ذخیره می‌شود؛ پاسخ گم‌شده با readback (search) بازیابی می‌شود و در تطبیق مبهم، بدون duplicate متوقف می‌شود (Blocked).
- هیچ row داده‌ای ساخته یا کپی نمی‌شود.
