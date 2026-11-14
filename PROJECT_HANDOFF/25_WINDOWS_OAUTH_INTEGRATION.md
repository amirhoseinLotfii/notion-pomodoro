# اتصال OAuth برنامهٔ Windows

## وضعیت

جریان OAuth در کد محلی برنامه پیاده‌سازی شده است. Google Desktop OAuth client ساخته شده و Client ID عمومی در Worker و تنظیمات محلی برنامه قرار دارد. Worker در ۱۴ نوامبر ۲۰۲۶ deploy شد؛ `GET /health` پاسخ `200` و `status: ok` داد و بررسی راه‌دور D1 هیچ migration معوقی نشان نداد. صفحهٔ رضایت Google در حالت External/Testing و فقط حساب مالک test user است؛ ورود زنده و جریان Google/Notion end-to-end هنوز انجام نشده‌اند.

## وضعیت میزبانی OAuth

- نام D1: `notion-pomodoro-oauth`
- migration اجراشده: `0001_create_oauth_state.sql`؛ جدول‌ها و ledger migration با readback بررسی شده‌اند.
- آدرس فعال Worker: `https://notion-pomodoro-oauth-api.math-scratchpad-redux.workers.dev`
- نسخهٔ deployشده: `4994e54d-4ce9-42ed-ab3d-97425ad187f7`
- callback مورد انتظار: `https://notion-pomodoro-oauth-api.math-scratchpad-redux.workers.dev/v1/notion/oauth/callback`
- callback با همین مقدار در Notion Developer Portal ثبت شده است و اکنون به Worker فعال می‌رسد.
- secretهای لازم Worker تنظیم شده‌اند؛ `.dev.vars` محلی در Git نادیده گرفته می‌شود و نباید commit شود.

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

در این بخش dry-run و deploy واقعی Worker موفق شدند؛ `/health` پاسخ `200` داد و Wrangler تأیید کرد migration معوقی در D1 نیست. انتشار `Release/win-x64` با SDK محلی `10.0.404` موفق شد و فایل self-contained برای حساب کاربر نصب شد. برنامه اجرا نشده و typecheck/تست‌های پروژه انجام نشده‌اند. ورود زندهٔ Google/Notion، Notion write و مجوزدهی به workspace نیز انجام نشده‌اند؛ بنابراین health به معنی تأیید اتصال OAuth نیست. Google Desktop client در هر دو محل پیکربندی قرار دارد و consent زنده باید از برنامهٔ Windows انجام شود.
