# اتصال OAuth برنامهٔ Windows

## وضعیت

جریان OAuth در کد محلی برنامه پیاده‌سازی شده است؛ استفادهٔ زنده هنوز آماده نیست. D1 راه‌دور ساخته و migration آغازین آن اجرا شده است. اتصال OAuth نوشن ساخته و به workspace فعلی محدود شده؛ callback در Developer Portal ثبت است. Worker deploy نشده و Google Desktop client ID و secretهای production هنوز آماده نیستند.

## وضعیت میزبانی OAuth

- نام D1: `notion-pomodoro-oauth`
- migration اجراشده: `0001_create_oauth_state.sql`؛ جدول‌ها و ledger migration با readback بررسی شده‌اند.
- آدرس مورد انتظار Worker: `https://notion-pomodoro-oauth-api.math-scratchpad-redux.workers.dev`
- callback مورد انتظار: `https://notion-pomodoro-oauth-api.math-scratchpad-redux.workers.dev/v1/notion/oauth/callback`
- callback با همین مقدار در Notion Developer Portal ثبت شده است؛ host تا deploy Worker فعال نخواهد بود.

## تنظیم عمومی برنامه

با بازکردن Settings، برنامه در این مسیر فایل `oauth-settings.json` را می‌سازد:

`%LOCALAPPDATA%\NotionPomodoro\oauth-settings.json`

دو مقدار عمومی را در فایل قرار بده:

```json
{
  "workerBaseUrl": "https://<worker-host>",
  "googleDesktopClientId": "<google-desktop-client-id>"
}
```

`workerBaseUrl` فقط origin ریشهٔ Worker است، بدون `/v1`. مقدار Google باید همان Desktop OAuth client ID باشد که در allowlist Worker ثبت شده است. شناسه‌ها عمومی‌اند؛ هیچ client secret در برنامهٔ Windows قرار نمی‌گیرد. Secretهای Notion و کلیدهای رمزنگاری فقط در Worker می‌مانند.

در تنظیمات Notion، callback باید دقیقاً روی این مسیر از host Worker ثبت شود:

`https://<worker-host>/v1/notion/oauth/callback`

این مقدار باید با `NOTION_REDIRECT_URI` در Worker برابر باشد.

## رفتار اتصال

1. Google با مرورگر سیستم، loopback روی پورت تصادفی، state و PKCE S256 احراز می‌شود. فقط Google ID token به Worker فرستاده می‌شود؛ Google refresh token با DPAPI روی دستگاه ذخیره می‌شود.
2. Worker یک app session کوتاه‌عمر صادر می‌کند؛ session فقط در حافظه می‌ماند.
3. Notion OAuth جداگانه در مرورگر سیستم اجرا می‌شود. برنامه attempt را claim می‌کند و پس از DPAPI-protect کردن credentials، کاربر با Save settings آن‌ها را در envelope اتمیک تنظیمات ذخیره می‌کند. فقط پس از ذخیره، `ack` برای Worker فرستاده می‌شود.
4. اتصال Internal Connection دستی همچنان موجود است. جایگزینی آن با OAuth تا تأیید Save settings، credential قبلی را حفظ می‌کند.

## خروج و پاک‌سازی

- **Sign out:** فقط app session حافظه‌ای را پاک می‌کند؛ اتصال ذخیره‌شده باقی می‌ماند.
- **Forget local connection:** Google و Notion credentialهای محلی را حذف می‌کند؛ دسترسی remote را لغو نمی‌کند.
- **Revoke Notion + forget locally:** ابتدا لغو remote را درخواست می‌کند. فقط پاسخ موفق Worker باعث پاک‌سازی محلی می‌شود؛ اگر revoke تأیید نشود، اطلاعات محلی حفظ می‌شوند.

## Refresh نوشن

پیش از refresh نوشن، request ID به‌صورت اتمیک در تنظیمات ذخیره می‌شود. retryها همان شناسه را به Worker می‌فرستند. credentialهای چرخیده ابتدا با DPAPI محافظت و اتمیک ذخیره می‌شوند و بعد `ack` انجام می‌شود. نتیجهٔ مبهم یا cache منقضی‌شده باعث refresh کور با refresh token قدیمی نمی‌شود و اتصال دوباره لازم است.

## مرز اعتبارسنجی

در این بخش build، typecheck، تست، Notion write، ورود زندهٔ Google/Notion و Worker deploy اجرا نشده‌اند. D1 و migration آن ایجاد/اجرا و سپس با readback بررسی شده‌اند. مراحل OAuth برنامه وضعیت سورس محلی را توصیف می‌کنند، نه اتصال زندهٔ تأییدشده.
