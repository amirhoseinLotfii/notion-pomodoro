# Notion Pomodoro OAuth Worker

این Worker فقط session کوتاه Google و جریان OAuth/refresh/revoke نوشن را مدیریت می‌کند. درخواست‌های روزمرهٔ Notion، Taskها، sessionهای Pomodoro و محتوای Workspace از D1 عبور نمی‌کنند.

## وضعیت

- پروژه برای اجرای محلی و ساخت D1 محلی آماده شده است؛ migration هنوز اجرا نشده است.
- Cloudflare account، D1 راه‌دور، Rate Limiting، Google OAuth client، Notion integration، host/callback و secret واقعی تنظیم نشده‌اند.
- Worker deploy نشده است. `wrangler.jsonc` هنوز شناسهٔ placeholder برای D1 و مقادیر placeholder برای client ID/redirect دارد.
- تست خودکار در این بخش اضافه یا اجرا نشده است. فرمان `npm run typecheck` آماده است، اما اجرا نشده است.

## نیازمندی محلی

- Node.js 22.12 یا جدیدتر
- npm

```powershell
npm ci
Copy-Item .dev.vars.example .dev.vars
```

در `.dev.vars` چهار مقدار محرمانهٔ جداگانه بساز: `AUTH_SESSION_SIGNING_KEY`، `CONNECTION_HANDLE_SIGNING_KEY` و `HANDOFF_ENCRYPTION_KEY` هرکدام باید ۳۲ بایت تصادفی و Base64URL باشند؛ `NOTION_CLIENT_SECRET` را فقط از Notion Developer Portal بگیر. فایل `.dev.vars` در Git ignore است.

برای ساخت کلید ۳۲‌بایتی تصادفی در ترمینال محلی Node، هر بار یک بار این فرمان را اجرا کن و خروجی را مستقیم در همان فایل محلی وارد کن:

```powershell
node -e "console.log(require('node:crypto').randomBytes(32).toString('base64url'))"
```

توکن Google یا Notion را در فایل example، repository، issue یا log وارد نکن.

## اجرای محلی

فرمان زیر migration را فقط روی D1 محلی Wrangler اجرا می‌کند:

```powershell
npm run db:migrate:local
npm run dev
```

برای تولید type binding و بررسی TypeScript:

```powershell
npm run typecheck
```

این مخزن هنوز OAuth client واقعی ندارد؛ endpointهای auth تا تنظیم client ID و کلید محلی قابل استفادهٔ کامل نیستند. درخواست‌های callback از Notion واقعی نیز بدون integration و callback ثبت‌شده کار نمی‌کنند.

## Endpointها

| Method | مسیر | کاربرد |
|---|---|---|
| `POST` | `/v1/auth/session` | اعتبارسنجی Google ID token و ساخت app session ۱۵ دقیقه‌ای |
| `POST` | `/v1/notion/oauth/attempts` | ساخت attempt با hashهای state و verifier |
| `GET` | `/v1/notion/oauth/callback` | exchange کد Notion و ذخیرهٔ موقت bundle رمز‌شده |
| `POST` | `/v1/notion/oauth/attempts/{id}/claim` | claim امن bundle و صدور `connectionHandle` |
| `POST` | `/v1/notion/oauth/attempts/{id}/ack` | حذف ciphertext پس از ذخیرهٔ موفق محلی |
| `POST` | `/v1/notion/tokens/refresh` | refresh با idempotency و نتیجهٔ رمز‌شدهٔ کوتاه‌عمر |
| `POST` | `/v1/notion/tokens/refresh/{requestId}/ack` | حذف نتیجه پس از ذخیرهٔ محلی |
| `POST` | `/v1/notion/tokens/revoke` | revoke از راه دور؛ فقط موفقیت تأییدشده پاسخ موفق می‌دهد |
| `GET` | `/health` | بررسی زنده‌بودن Worker |

بعد از timeout مبهم در code exchange یا refresh، retry همان عملیات code/token را دوباره exchange نمی‌کند. این حالت به اتصال دوباره نیاز دارد.

## Secrets و دادهٔ موقت

در production همین نام‌های secret باید با `wrangler secret put` پس از provision و با حساب کاربر ثبت شوند؛ هیچ دستور ثبت secret یا deploy در این بخش اجرا نشده است. D1 تنها metadata کوتاه‌عمر و bundle رمز‌شده با AES-256-GCM را نگه می‌دارد. Refresh result پنج دقیقه رمز‌شده و tombstone idempotency حداکثر ۲۴ ساعت نگه داشته می‌شود. Cleanup هر پنج دقیقه اجرا می‌شود؛ TTLها در هر read هم جداگانه بررسی می‌شوند.

Cloudflare rate limiter یک لایهٔ کمکی با کلید per-location است؛ مقدارهای آن کنترل سراسری قطعی یا جایگزین پایش quota نیستند. تنظیم `observability.redact_query_string` برای جلوگیری از ثبت code/state در URLهای callback فعال است. در کد هیچ body، token، authorization header یا پاسخ خام Notion log نمی‌شود.

## دستورات استقرار

`npm run deploy` فقط برای مرحله‌ای است که کاربر Cloudflare account، D1/database ID، OAuth clientها، callback و secrets را فراهم و deployment را جداگانه مجاز کند. این بخش هیچ منبع ابری نمی‌سازد و deploy انجام نمی‌دهد.
