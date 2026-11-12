# معماری هدف — Windows MVP

وضعیت: جهت محصول و stack Windows تأیید شده؛ اجزای داخلی و قرارداد endpointها در این سند **پیشنهادی** هستند و هنوز اجرا یا آزمایش نشده‌اند.

## اصول معماری

1. کد فعلی C#/WPF/.NET 10 حفظ می‌شود؛ بازنویسی یا مهاجرت stack در این محدوده نیست.
2. برنامهٔ Windows یک client محلی است؛ Notion API را مستقیماً صدا می‌زند.
3. backend کوچک فقط هویت Google را بررسی و تبادل امن authorization code مربوط به Notion را انجام می‌دهد؛ backend محل ذخیرهٔ Taskها/Sessionها یا موتور sync نیست.
4. هر workspace از داده‌های همان کاربر و ساختار خالی خودش استفاده می‌کند.
5. دادهٔ حساس محلی رمزگذاری می‌شود؛ timer و settings با سرویس ابری همگام نمی‌شوند.
6. provisioning و sync به‌صورت observable و قابل‌ادامه طراحی می‌شوند؛ خطای مبهم را success فرض نمی‌کنند.

## مرز اجزا

| جزء | مالکیت / مسئولیت | وضعیت |
|---|---|---|
| WPF Shell | ناوبری Today، Tasks، Timer، History، Setup و Settings؛ زبان/theme/RTL | صفحاتِ هدف هنوز پیاده نشده‌اند |
| Application layer | use caseهای sign-in، اتصال، provisioning، load Today، شروع/پایان Session، queue و recovery | پیشنهاد برای modular monolith در client |
| Domain layer | مدل Timer phase، session status، allocation، lifecycle و invariants | قراردادهای پیشنهادی در PRD/ADR |
| Notion adapter | OAuth token مصرف می‌کند؛ خواندن Task، ساخت/اصلاح Session و Allocation، schema readback، view/data source mapping | کد فعلی NotionClient به‌صورت ثابت به IDها وابسته است |
| Local store | تنظیمات/توکن، cache رمزگذاری‌شده، queue، checkpoint و timer state | token و settings/timer-state اکنون با DPAPI محافظت می‌شوند؛ cache/queue هدف هنوز وجود ندارد |
| Minimal auth service | اعتبارسنجی Google token؛ تبادل authorization code و در صورت نیاز refresh token Notion با secret سمت سرور | میزبان و endpointها نامعلوم |
| Installer/update component | نصب/حذف/upgrade، امضای artifact و اعلام update همراه approval | برای آینده؛ پیاده‌سازی موجود مشاهده نشد |

**پیشنهاد:** مرز داخلی را در خود برنامه به ماژول‌های لایه‌ای تقسیم کن، نه microserviceهای جدا. این انتخاب پیچیدگی شبکه و عملیات را برای یک client Windows کم نگه می‌دارد و راهی برای افزودن UIهای بعدی باقی می‌گذارد.

## نمودار بستر

    کاربر
      ├── Browser سیستم: Google sign-in
      ├── Browser سیستم: Notion OAuth
      └── Windows WPF App
             ├── Minimal Auth Backend: اعتبارسنجی Google + تبادل امن code
             ├── Windows protected storage: token/settings/cache/queue/timer
             └── Notion Public API: setup/schema، خواندن Task، نوشتن Session/Allocation

این نمودار جهت معماری را نشان می‌دهد؛ endpointها، شناسهٔ client، redirect URI، token refresh و محل استقرار backend هنوز تصمیم نهایی ندارند.

## مسیر هویت و اتصال

1. کاربر از shell سیستم وارد Google می‌شود؛ client نتیجهٔ قابل‌اعتبارسنجی برای backend می‌گیرد.
2. backend اعتبار Google را بررسی می‌کند و نتیجهٔ ورود اپ را برمی‌گرداند.
3. کاربر Notion OAuth جداگانه را در browser سیستم تأیید می‌کند.
4. authorization code به backend امن فرستاده می‌شود؛ secret سرویس فقط سمت backend می‌ماند.
5. backend پاسخ token را از مسیر امن به client می‌رساند. جزئیات نگهداری/refresh باید با ADR-001 نهایی شود.
6. client Notion API را مستقیماً فراخوانی می‌کند و پس از setup موفق، shell را باز می‌کند.

**پیشنهاد امنیتی:** از state ضد-CSRF، redirect محدود به برنامه و اعتبارسنجی audience/issuer/expiry توکن Google استفاده شود. استفاده از PKCE برای Notion تا زمانی که پشتیبانی رسمی و سازگار آن تأیید نشده، تصمیم قطعی نیست.

## ماژول‌های client

- **Navigation:** مسیرهای Today، Tasks، Timer، History، Connection/Setup و Settings.
- **Task query:** اتصال Workspace منتخب، فیلتر کارهای ناتمام، محلی‌سازی تاریخ و cache.
- **Session lifecycle:** شروع Focus/Break، شمارش، pause محدود به close/sleep/recovery، پایان و interrupted.
- **Schema provisioning:** manifest، checkpoint، ایجاد منابع، relation/property/view، validation و retry.
- **Sync queue:** رویدادهای Session/Allocation با stateهای queued/sending/confirmed/reconciliation-required.
- **Local protection:** محافظت از token، cache، queue و timer recovery با scope دستگاه/کاربر.
- **Presentation:** theme، RTL، accessibility، reduced motion، sound و notification.

ماژول‌بندی فوق پیشنهاد است؛ وابستگی/پروژهٔ جدید به‌عنوان بخشی از این سند اضافه نشده است.

## مدل داده و مالکیت

| داده | منبع معتبر | ذخیرهٔ client | همگام‌سازی دستگاه |
|---|---|---|---|
| هویت اپ | Google + نتیجهٔ backend | نشانگر ورود/اطلاعات حداقلی لازم | ورود مجدد هر دستگاه |
| اتصال Notion | OAuth همان کاربر | token حفاظت‌شده و workspace/source IDهای مالکیت‌یافته | هنوز تعریف نشده |
| Taskها | Task Assignment و Tasks همان workspace | snapshot رمزگذاری‌شده برای آفلاین | cache جدا برای هر دستگاه |
| Session/Allocation | Notion پس از تأیید | queue رمزگذاری‌شده تا readback | از طریق همان Notion مشترک |
| timer state/settings | دستگاه | ذخیرهٔ محلی محافظت‌شده | خیر |
| schema manifest/checkpoint | شناسه‌ها و نتایج provisioning | محلی موقت/پایدار؛ محل اشتراکی نامعلوم | هنوز تصمیم نشده |

دادهٔ ردیف‌های شخصی workspace مرجع در این معماری وارد نمی‌شود. فایل inventory فقط نام و ساختار را گزارش می‌دهد و شامل ردیف‌های شخصی نیست.

## خطا و پایداری

- تمام درخواست‌های Notion باید version header داشته باشند؛ کد بررسی‌شده از 2026-03-11 استفاده می‌کند.
- پاسخ 429/529 و header Retry-After با retry محدود، backoff نمایی و jitter مدیریت شود؛ ترتیب عملیات رابطه‌دار حفظ شود.
- 401/403 به وضعیت اتصال/مجوز هدایت می‌شوند؛ token اشتباه یا دسترسی ناکافی به‌عنوان schema defect پنهان نمی‌شود.
- timeout پس از create یک وضعیت مبهم است: اول reconciliation با operation identity یا marker پایدار؛ create مجدد کورکورانه ممنوع.
- write به Session/Allocation پس از آن‌که کاربر stop/finish کرده، مستقل از UI ثبت می‌شود؛ readback موفق شرط نمایش «تأییدشده» است.
- حذف یا تغییر property/user view با migration خودکار انجام نمی‌شود.

محدودیت رسمی rate و نسخهٔ API در [Notion request limits](https://developers.notion.com/reference/request-limits) و [Notion API versioning](https://developers.notion.com/reference/versioning) مستند است؛ باید هنگام طراحی شبکه رعایت شود.

## امنیت

- OAuth client secret و هر secret سمت سرویس فقط backend.
- Tokenهای Notion و cache/queue محلی با محافظت وابسته به حساب Windows؛ دسترسی به logها باید پاک‌سازی شود.
- لاگ‌ها token، authorization code، محتوای Task، workspace ID شخصی یا ردیف‌های Notion را ثبت نمی‌کنند.
- قطع اتصال token محلی را پاک و دسترسی را لغو/بازنشانی می‌کند؛ رفتار revoke از API باید جداگانه تعیین شود.
- update فقط از کانال معتبر و امضاشده نصب می‌شود؛ جزئیات امضا و rollback باز است.

## تطبیق با وضعیت فعلی

- NotionClient فعلی endpointها و پنج data source را با IDهای ثابت مشخص می‌کند؛ نسخهٔ هدف باید IDها را پس از setup از manifest همان کاربر بخواند.
- `SettingsStore` توکن را با قالب DPAPI قبلی نگه می‌دارد و settings/timer-state را در envelope نسخه‌دار DPAPI ذخیره می‌کند؛ cache و queue هنوز پیاده نشده‌اند.
- برنامهٔ فعلی Internal token می‌گیرد و Google sign-in/OAuth user flow/backend ندارد.
- UI فعلی یک پنجرهٔ تایمر و dialog تنظیمات است؛ shell هدف و installer/update وجود ندارند.
- این سند معماری هدف را توصیف می‌کند؛ وضعیت اجرای مرحله‌ای در `23_EXECUTION_ROADMAP.md` ثبت می‌شود.

## منابع رسمی مرتبط

- [Notion authorization overview](https://developers.notion.com/guides/authorization/overview)
- [Prepare workspace content after OAuth](https://developers.notion.com/guides/connections-and-tokens/oauth-integrations/preparing-for-users)
- [Request limits](https://developers.notion.com/reference/request-limits)
- [API versioning](https://developers.notion.com/reference/versioning)

