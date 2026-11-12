# ADR-002 — حفاظت دادهٔ محلی

- وضعیت: **مکانیزم Windows برای Settings و Timer تأیید و پیاده‌سازی شد؛ build/test اجرا نشده**
- نیازمندی‌ها: REQ-AUTH-004، REQ-OFF-001، REQ-OFF-002، REQ-DEVICE-001
- تصمیم مرجع: D-05، D-23

## زمینه

برنامه باید توکن، آخرین فهرست Task، queue sync و timer recovery را محلی نگه دارد. Timer و Settings device-local هستند. cache/queue باید رمزگذاری شوند. در baseline فقط توکن با Windows DPAPI محافظت می‌شد و settings/timer-state JSON ساده بودند.

## تصمیم

**تأییدشده:** secretها و داده‌های offline باید روی دستگاه محافظت شوند؛ timer/settings بین دستگاه‌ها sync نمی‌شوند.

**تصمیم تأییدشده در ۱۲ نوامبر ۲۰۲۶ برای settings و timer-state:** هر دو فایل جداگانه با `System.Text.Json` سریال می‌شوند و محتوای JSON با Windows DPAPI در scope حساب فعلی محافظت می‌شود. فایل بیرونی یک envelope نسخه‌دار با قالب `NotionPomodoro.ProtectedJson`، نسخهٔ `1`، purpose (`settings` یا `timer-state`) و payload محافظت‌شده دارد. purpose و نسخه به‌عنوان entropy اختیاری DPAPI هم استفاده می‌شوند تا payload بین فایل‌ها جابه‌جا نشود. قالب قبلی DPAPI توکن بدون تغییر باقی می‌ماند.

فایل plaintext قدیمی فقط پس از parse موفق مهاجرت می‌شود: ابتدا envelope رمزگذاری‌شده در فایل موقت هم‌پوشه نوشته و روی دیسک flush می‌شود، سپس با `File.Replace` جایگزین اتمیک می‌شود؛ برای فایل تازه از rename هم‌پوشه استفاده می‌شود. اگر خواندن، رمزگشایی، parse یا جایگزینی امن شکست بخورد، فایل اصلی دست‌نخورده می‌ماند، `ProtectedStorageException` بالا می‌آید و برنامه هنگام شروع خطا نشان می‌دهد و بسته می‌شود. هیچ ciphertext یا cleartext token در log/diagnostics نوشته نمی‌شود.

پاک‌کردن timer state با نوشتن اتمیک یک envelope محافظت‌شده با payload برابر JSON `null` انجام می‌شود؛ این tombstone کمک می‌کند شکست حذف فایل به بازیابی یک تایمر کهنه منجر نشود. خطای ذخیرهٔ runtime در UI گزارش می‌شود؛ تغییر Settings اعمال نمی‌شود و مکث/ادامه در حافظه rollback می‌شود. هنگام پایان Session، اگر remote موفق شود ولی پاک‌سازی checkpoint محلی شکست بخورد، checkpoint محافظت‌شده ممکن است باقی بماند؛ startup آن را خودکار resume نمی‌کند و دوباره از کاربر تصمیم می‌گیرد.

این تصمیم هنوز به cache، Task snapshot و queue sync تعمیم داده نشده است؛ آن ذخیره‌سازی‌ها هنوز پیاده‌سازی نشده‌اند و باید هنگام اجرای فازهای cache/sync پوشش داده شوند.

الگوی storage باید:
- فایل‌نویسی atomic و قابل‌بازیابی پس از crash داشته باشد.
- کلید/داده با حساب Windows محدود شود؛ export/backup به‌صورت آشکار انجام نشود.
- schema version و migration دادهٔ محلی داشته باشد.
- قطع اتصال/Sign out را تعریف کند: token و workspace routing پاک شود؛ queue یا sync/cancel با تأیید روشن مدیریت شود.
- timer state را از task cache/queue جدا کند تا timer محلی بماند و session history بعداً sync شود.

## شاهد baseline و اجرای فعلی

پیش از این تغییر، `Infrastructure/Storage/SettingsStore.cs` فایل‌های `settings.json` و `timer-state.json` را JSON ساده می‌نوشت. اکنون `SettingsStore` envelope را می‌خواند/می‌نویسد و `WindowsDpapiDataProtector` برای توکن همان قالب قبلی و برای فایل‌ها entropy وابسته به purpose دارد. README.fa.md همچنان DPAPI توکن را مستند می‌کند.

## پیامدها

- Offline requirement از یک فایل cache plaintext فراتر می‌رود.
- Queue و Task snapshot باید هنگام logout یا workspace replacement پاک، جابه‌جا یا جدا شوند.
- DPAPI در سیستم جدید Windows-centric می‌ماند؛ Android storage به تصمیم جداگانه پس از Windows نیاز دارد.
- serializer، envelope، atomic replace و migration فایل‌های محلی در این بخش مشخص شده‌اند. key rotation/backup و بازیابی، رفتار logout برای queue، و حفاظت cache/queue همچنان باز هستند.

