# User Flows

## UF-01 — ورود و Provisioning اولیهٔ Notion

1. کاربر برنامه را اجرا می‌کند.
2. با Google sign-in وارد هویت اپ می‌شود.
3. اتصال Notion OAuth جداگانه آغاز می‌شود و کاربر دسترسی را تأیید می‌کند.
4. اپ workspace کاربر را مشخص می‌کند؛ در MVP یک workspace به یک Google account.
5. اپ بررسی می‌کند آیا manifest/IDs ساختار app-owned قبلی ذخیره شده‌اند.
6. اگر ساختار موجود است، IDs و schema/viewها verify می‌شوند؛ صرف شباهت اسم کافی نیست.
7. اگر ساختار معتبر موجود نیست، 29 data sources و 82 views خالی، در Private بخش workspace ساخته می‌شوند.
8. صفحهٔ setup progress و stage counter نشان می‌دهد.
9. Dependencies به ترتیب ساخته می‌شوند، IDs در checkpoint ذخیره می‌شوند و هر مرحله read-back/validate می‌شود.
10. پس از transient failure، امکان ادامه از checkpoint فراهم است؛ retry نباید duplicate بسازد.
11. ساختار کامل که تأیید شد، برنامه به Today می‌رود.
12. تا پیش از تکمیل setup، استفاده از برنامه قفل است.

طراحی خطای دائمی باید پیام قابل‌فهم و مسیر retry نشان دهد؛ چون کاربر setup خودکار خواسته، راهنمایی برای ساخت دستی هر دیتابیس هدف نیست.

## UF-02 — Today و انتخاب تسک

1. Today از آخرین دادهٔ همگام‌شده، incomplete + due today و incomplete + no due date را نمایش می‌دهد.
2. فهرست تسک‌ها طبق schema واقعی map می‌شود؛ مدل فعلی از Task Assignments و Task relation استفاده می‌کند.
3. Focus معمولی می‌تواند با یا بدون تسک شروع شود.
4. در حالت بازیابی پس از رد resume، task picker باز می‌شود و Focus جدید پس از انتخاب task آغاز می‌شود.
5. هیچ task property مثل Status/Done به‌صورت خودکار تغییر نمی‌کند.

## UF-03 — Focus/Break

1. Focus با مدت پیش‌فرض 25m شروع می‌شود؛ مدت‌ها قابل‌تنظیم هستند.
2. پایان Focus: اعلان + صدا.
3. اپ می‌پرسد Break شروع شود یا نه؛ بدون موافقت Break خودکار شروع نشود.
4. Focus record در Notion ثبت می‌شود؛ relation می‌تواند خالی یا به تسک مربوط باشد.
5. Break پس از شروع، record جداگانه دارد و task relation Focus قبلی را به ارث می‌برد.
6. پایان Break: اعلان + صدا و پرسش برای Focus بعدی.
7. پس از هر چهار Focus، Long Break طبق تنظیمات.
8. جلسهٔ interrupted ثبت می‌شود اما complete cycle نیست.

## UF-04 — Fullscreen

1. کاربر fullscreen را فعال می‌کند.
2. در آن فقط countdown number دیده می‌شود.
3. خروج با Escape یا click.
4. اگر timer تمام شد: 00:00 + notification/sound.
5. prompt مرحلهٔ بعد بعد از خروج از fullscreen ظاهر می‌شود.

## UF-05 — خروج، Sleep و بازیابی

1. با خروج کامل هنگام timer فعال، confirmation هشدار می‌دهد.
2. لغو confirmation: برنامه و timer ادامه دارند.
3. تأیید: آخرین remaining time ذخیره می‌شود؛ process پایان می‌یابد؛ زمان در بسته‌بودن نمی‌گذرد؛ صدای پایان در حالت بسته پخش نمی‌شود.
4. Windows Sleep مانند توقف رفتار می‌کند و elapsed sleep به timer اضافه نمی‌شود.
5. پس از reopen/wake، prompt تسک/فاز متوقف‌شده و سؤال ادامه نمایش داده می‌شود.
6. قبول: از remaining ذخیره‌شده ادامه.
7. رد: session قبلی با actual elapsed/status interrupted ذخیره، complete شمرده نمی‌شود؛ task picker باز؛ Focus جدید بعد از انتخاب شروع می‌شود.

## UF-06 — Minimize

Minimize به معنی exit نیست. Timer ادامه دارد، process فعال می‌ماند و app در tray/background حاضر است. Close/exit واقعی رفتار UF-05 دارد.

## UF-07 — Offline و Sync

1. تا اتصال/Provisioning نخست، اپ استفاده‌پذیر نیست.
2. پس از setup، اپ آخرین task list را encrypted نگه می‌دارد.
3. Offline timer کار می‌کند؛ sessionها در local queue می‌مانند.
4. پس از reconnect، queue به Notion sync می‌شود؛ retry/idempotency مانع duplicate row باشد.
5. هر device timer/settings خودش را دارد؛ تاریخچهٔ Notion مشترک است.

## UF-08 — Update

1. برنامه وجود نسخهٔ جدید را نشان می‌دهد.
2. کاربر می‌تواند رد یا نصب را تأیید کند.
3. update بدون تأیید silent نصب نمی‌شود.


