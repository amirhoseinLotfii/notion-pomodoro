# ADR-002 — حفاظت دادهٔ محلی

- وضعیت: **الزام حفاظت تأییدشده؛ مکانیزم هدف پیشنهادی**
- نیازمندی‌ها: REQ-AUTH-004، REQ-OFF-001، REQ-OFF-002، REQ-DEVICE-001
- تصمیم مرجع: D-05، D-23

## زمینه

برنامه باید توکن، آخرین فهرست Task، queue sync و timer recovery را محلی نگه دارد. Timer و Settings device-local هستند. cache/queue باید رمزگذاری شوند. در baseline فقط توکن با Windows DPAPI محافظت می‌شود و settings/timer-state JSON ساده‌اند.

## تصمیم

**تأییدشده:** secretها و داده‌های offline باید روی دستگاه محافظت شوند؛ timer/settings بین دستگاه‌ها sync نمی‌شوند.

**پیشنهاد:** یک Storage abstraction برای protected credentials، encrypted cache/queue و local timer/settings ایجاد شود. برای Windows، DPAPI با scope حساب فعلی یک گزینهٔ طبیعی است و کد فعلی همین خانوادهٔ API را برای توکن استفاده می‌کند؛ در این ADR استفادهٔ آن برای cache/queue هنوز تصمیم نهایی نیست. هیچ ciphertext/cleartext token در log یا diagnostics نوشته نشود.

پیشنهاد storage باید:
- فایل‌نویسی atomic و قابل‌بازیابی پس از crash داشته باشد.
- کلید/داده با حساب Windows محدود شود؛ export/backup به‌صورت آشکار انجام نشود.
- schema version و migration دادهٔ محلی داشته باشد.
- قطع اتصال/Sign out را تعریف کند: token و workspace routing پاک شود؛ queue یا sync/cancel با تأیید روشن مدیریت شود.
- timer state را از task cache/queue جدا کند تا timer محلی بماند و session history بعداً sync شود.

## شاهد baseline

SettingsStore.cs:11-13 مسیر settings.json و timer-state.json را زیر LocalApplicationData می‌سازد؛ lines 25 و 36 آن‌ها را JSON ساده می‌نویسد؛ lines 46-49 token را encode/decode می‌کند و Transform در lines 54-85 به CryptProtectData/CryptUnprotectData متکی است. README.fa.md:13 DPAPI را برای token مستند می‌کند.

## پیامدها

- Offline requirement از یک فایل cache plaintext فراتر می‌رود.
- Queue و Task snapshot باید هنگام logout یا workspace replacement پاک، جابه‌جا یا جدا شوند.
- DPAPI در سیستم جدید Windows-centric می‌ماند؛ Android storage به تصمیم جداگانه پس از Windows نیاز دارد.
- نوع دقیق serializer، atomic write، key rotation و migration local schema باز است.

