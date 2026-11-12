# ADR-003 — Provisioning و تشخیص مالکیت ساختار

- وضعیت: **محصول تأییدشده؛ پیاده‌سازی و جزئیات شناسهٔ مالکیت باز**
- نیازمندی‌ها: REQ-SETUP-001..003، REQ-DB-001..004
- تصمیم مرجع: D-07..D-14

## زمینه

کاربر ساخت خودکار همهٔ ۲۹ source و ۸۲ view را در Private workspace خودش می‌خواهد. نیاز به parent picker یا تأیید دستی برای هر database/property ندارد. استفادهٔ مجدد به ID ذخیره‌شده و اعتبارسنجی مالکیت/ساختار نیاز دارد؛ name-only ممنوع است. ساخت باید checkpoint داشته باشد و retry آن duplicate نسازد.

## تصمیم تأییدشده

- ساخت بدون parent در OAuth-connected workspace، اگر قابلیت رسمی برای connection انتخاب‌شده فراهم باشد، در Private کاربر ایجاد می‌شود؛ [Preparing for users](https://developers.notion.com/guides/connections-and-tokens/oauth-integrations/preparing-for-users).
- همهٔ ۲۹ منبع و ۸۲ نما هدفند؛ هیچ row شخصی کپی نمی‌شود.
- reuse با ID و structural validation است.
- migration افزایشی/غیرمخرب است.
- Test/QA structure باقی است ولی app UI فقط Live است.

## طرح پیشنهادی

1. ساخت manifest ابتدا در storage امن محلی: integration version، workspace identity، source IDs، view IDs، schema fingerprint، checkpoint و validation result.
2. همهٔ ۲۹ data source ایجاد شوند تا رابطه‌های چرخه‌ای بتوانند target ID پیدا کنند.
3. base properties ساخته شوند؛ سپس relations، formula/rollups و views با dependency ordering افزوده شوند.
4. database default table view با یکی از viewهای مرجع تطبیق داده شود؛ duplicate table ساخته نشود.
5. هر write با readback و checkpoint تأیید شود.
6. mismatch بدون delete/rename به حالت blocked/manual repair برود.

## مسئلهٔ ID/ownership بین دستگاه‌ها

Manifest محلی از crash و setup resume همان دستگاه حفاظت می‌کند، اما نصب تازه روی دستگاه دوم هیچ source ID را نمی‌شناسد. سه گزینه:
- local-only manifest: کوچک‌ترین معماری؛ reuse فقط همان دستگاه، در device replacement setup جدید ممکن است خطر duplicate داشته باشد.
- app-owned marker در صفحه/metadataی Notion: durable و کنار workspace، اما یک anchor اضافی لازم دارد و باید بدون آسیب به ساختار ۲۹/۸۲ و با OAuth capability اثبات شود.
- backend نگهداری metadata حداقلی workspace→IDs: cross-device ممکن است ولی ذخیره‌سازی metadata خارج از Notion را وارد می‌کند و باید با جهت «بدون سرویس data sync» روشن سازگار شود.

**پیشنهاد:** پیش از پیاده‌سازی مسیر multi-device setup، یک marker پایدارِ app-owned در فضای کاربر یا backend metadata کمینه را انتخاب و مصوب کن. این پیشنهاد تصمیم گرفته‌شده نیست. تا آن زمان setup فقط به manifest معتبر همان دستگاه تکیه کند و در workspace نامعلوم name-match نکند.

## پیامدها و blocked items

- امضای schema/hash و معیار structural compatibility هنوز تعریف نشده است.
- زنجیره/چرخهٔ ۹۹ رابطه باید با API واقعی validate شود.
- filter/sortها و form_editor configها برای migration حاضر نیستند.
- retries برای create با response گمشده بدون operation marker امن نیست.
- provisioning فقط در workspace آزمایشیِ خالی پس از اجازهٔ جداگانه باید آزمایش شود؛ این نوبت هیچ Notion write انجام نداده است.

