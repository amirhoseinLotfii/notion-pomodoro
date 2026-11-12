# ADR-006 — مرز کد فعلی و قرارداد MVP

- وضعیت: **قرارداد هدف از نظر محصول تأییدشده؛ پیاده‌سازی هنوز آغاز/تأیید نشده**
- نیازمندی‌ها: REQ-DATA-001، REQ-TASK-001..002، REQ-SESSION-001..002، REQ-DB-003
- تصمیم مرجع: D-13، D-17..D-19، D-23

## زمینه

Baseline WPF یک integration عملی با Internal token، پنج source ID ثابت و Test/Live toggle دارد. Product Discovery یک اپ کاربرمحورتر تعریف می‌کند: Google + Notion OAuth، workspace-owned schema، Live-only UI، Task read-only، Focus بی‌Task، Break inheritance، offline و interrupted sessions.

## تصمیم

قرارداد PRD و نیازمندی‌های کاربر مرجع رفتار آینده‌اند. رفتار فعلی در تست‌ها یا README به‌عنوان تصمیم محصول تلقی نمی‌شود. در پیاده‌سازی بعدی:
- Test/Live selection از shell خارج شود؛ برنامه فقط Live operationهای خودش را بسازد.
- task loading از manifest همان workspace و schema IDهای آن بخواند.
- status/propertyهای Task و Assignment update نشوند.
- Focus بدون Task valid باشد.
- Break Allocation رابطهٔ Task آخرین Focus را به ارث ببرد.
- Session/Allocationهای کامل/ناتمام با active duration و وضعیت صحیح ثبت شوند.
- schema Test/QA بماند و data rows قدیمی منتقل نشوند.
- response mismatch یا unknown schema error به success تبدیل نشود.

## اختلاف‌های مشاهده‌شده

| قرارداد | کد فعلی | مقصد |
|---|---|---|
| اتصال | توکن Internal در Settings | Google sign-in + Notion OAuth جدا و backend حداقلی |
| Source selection | پنج ID ثابت داخل NotionClient | IDهای ساختار هر کاربر از manifest معتبر |
| Mode | Test و Live در Settings؛ Test پیش‌فرض | بدون Test toggle؛ writes مربوط به اپ Live |
| Task selection | Focus بدون assignment رد می‌شود | Focus با یا بدون Task |
| Assignment status | Live می‌تواند Not Started را به In Progress تغییر دهد | Task/Assignment فقط read |
| Break relation | Break Allocation بدون Task/Project ساخته می‌شود | ارث‌بری Task از Focus قبلی |
| Interrupted | finish به Completed و skip به Voided می‌رود | session ناقص Interrupted، با مدت واقعی |
| Local storage | token با DPAPI؛ settings/timer-state با envelope نسخه‌دار DPAPI؛ cache/queue هنوز پیاده نشده | cache و queue نیز encrypted |
| Exit | Closing بی‌هشدار pause می‌کند | هشدار قبل از exit و تصمیم recovery بعد از reopen |
| Startup | token موجود به load assignments منجر می‌شود | setup کامل شرط دسترسی shell |
| Distribution | single-file portable | Windows installer و update approval |

## ملاحظات قرارداد/API

- API version فعلی NotionClient برابر 2026-03-11 است؛ هر property/config باید با API version اجراشده validate شود.
- Existing ContractTests از HTTP handler ساختگی استفاده می‌کند؛ ساخت/تغییر قرارداد باید تست‌ها را از هدف جدید استخراج کند، نه صرفاً pass کردن تست‌های baseline.
- هیچ property یا name دایمی در schema تغییر نمی‌کند مگر migration افزایشی تصویب و compatibility readback شود.
- این ADR برنامه‌ریزی است؛ هیچ code/Notion change این نوبت انجام نشده است.

## پیامدها

- پیاده‌سازی آینده تغییر رفتارهای موجود خواهد بود؛ این سند مجوز اجرای آن تغییر نیست.
- پیش از کدنویسی باید source schema کامل، OAuth contract و storage/idempotency ADRها نهایی شوند.
- تست‌های قراردادی جدید باید به‌صورت isolated و بدون write به workspace واقعی اجرا شوند.

