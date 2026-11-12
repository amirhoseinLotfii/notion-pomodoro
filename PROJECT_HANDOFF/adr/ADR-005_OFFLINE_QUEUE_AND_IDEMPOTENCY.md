# ADR-005 — Offline queue و جلوگیری از duplicate

- وضعیت: **نیازمندی offline/idempotent تأییدشده؛ کلید idempotency باز و پیاده‌سازی مسدود**
- نیازمندی‌ها: REQ-OFF-001..002، REQ-SESSION-001..002، REQ-DATA-001
- تصمیم مرجع: D-18، D-19، D-23

## زمینه

پس از setup، timer باید offline کار کند و Session history بعداً به Notion sync شود. هر Focus و Break هم Session و هم Allocation دارد. کاربر صریحاً retry بدون duplicate می‌خواهد. Notion create ممکن است موفق شود ولی پاسخ به client نرسد؛ صرفاً retry کردن POST تضمین idempotency نمی‌دهد.

## تصمیم تأییدشده

- cache Task و queue محلی رمزگذاری می‌شوند.
- queue و timer settings بین دستگاه‌ها sync نمی‌شوند؛ history پس از sync در Notion مشترک است.
- Task data read-only است؛ writes برای Session/Allocation است.
- sync باید idempotent باشد.

## پیشنهاد اجرایی

هر queue item شامل operation UUID پایدار، نوع entity، parent/child relation، workspace/source ID، payload version، payload checksum، زمان رخداد، attempt count، آخرین status/error class و server page ID پس از دریافت است. State transitions:

queued → sending → confirmed
sending → retry-after (خطای قابل‌تکرار قطعی)
sending → reconciliation-required (timeout/قطع قبل از پاسخ)
sending → failed-terminal (permission/schema/content defect)

- ابتدا intent در local store به‌صورت atomic ذخیره می‌شود؛ سپس request می‌رود.
- Session سپس Allocation با relation به session ساخته می‌شود.
- اگر پاسخ create گم شود، client اول برای operation UUID پایدار در Notion reconcile می‌کند.
- اگر Session ساخته شد ولی Allocation ناموفق بود، فقط Allocation pending می‌ماند؛ duplicate Session ساخته نمی‌شود.
- updateهای بعدی فقط با page ID readbackشده انجام می‌شوند.
- 429/529 سقف retry، jitter و Retry-After را رعایت می‌کنند؛ 401/403 ابتدا token/permission resolve می‌شوند.
- success فقط بعد از readback نشان داده می‌شود.

## Open decision: server-side marker

مرجع API بررسی‌شده در این handoff، idempotency key برای create page را اثبات نمی‌کند. **پیشنهاد:** افزودن property افزایشی app-owned مانند Operation ID برای Session و Allocation تا client بتواند create مبهم را query کند. این تغییر باید با exact schema، optionهای property، views/formulas و خواست حفظ customization بررسی شود. راه دیگر هر idempotency رسمی API است اگر در مستندات version جاری اثبات شود.

تا تصمیم:
- retry خودکار create مبهم خاموش است.
- item در reconciliation-required می‌ماند.
- UI می‌گوید write ممکن است انجام شده باشد و duplicate را risk نمی‌کند.
- پذیرش REQ-OFF-002 برای duplicate-free sync **Blocked for implementation** است.

## دادهٔ آفلاین و retention

- Task snapshot شامل حداقل فیلدهای لازم برای Today/Task picker است؛ زمان snapshot و workspace ثبت می‌شود.
- هر cache stale label دارد؛ در صورت تغییر workspace cache قبلی به فضای جدید نمایش داده نمی‌شود.
- logout/workspace switch رفتار queue pending را روشن و تأیید می‌کند؛ داده به workspace دیگری فرستاده نمی‌شود.
- صف/فایل خراب به user-visible recovery می‌رود؛ silent deletion یا false success ممنوع.
- retention و purge خودکار هنوز تصمیم نشده است.

## پیامدها

- آفلاین کامل به schema marker و storage encryption وابسته است.
- Notion API rate limit اشتراکی است؛ sync باید محدود و قابل‌وقف باشد.
- Session+Allocation یک transaction اتمی واحد نیستند؛ partial write مسیر مستقل می‌خواهد.
- queue durable بودن را تضمین می‌کند، اما idempotency واقعی بدون key سمت سرور یا idempotency رسمی ثابت نشده است.

