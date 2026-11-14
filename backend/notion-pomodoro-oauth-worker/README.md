# Notion Pomodoro OAuth Worker

این Worker فقط session کوتاه Google و جریان OAuth/refresh/revoke نوشن را مدیریت می‌کند. درخواست‌های روزمرهٔ Notion، Taskها، sessionهای Pomodoro و محتوای Workspace از D1 عبور نمی‌کنند.

## وضعیت

- D1 راه‌دور `notion-pomodoro-oauth` ساخته شده و migration `0001_create_oauth_state.sql` روی آن اجرا و readback شده است.
- Worker با نام `notion-pomodoro-oauth-api` روی Cloudflare deploy شده است: `https://notion-pomodoro-oauth-api.math-scratchpad-redux.workers.dev`؛ نسخهٔ جاری `4994e54d-4ce9-42ed-ab3d-97425ad187f7` است. `GET /health` پاسخ `200` و `status: ok` داده است.
- شناسهٔ D1 و callback در `wrangler.jsonc` ثبت شده‌اند؛ بررسی راه‌دور Wrangler می‌گوید migration معوقی وجود ندارد.
- اتصال OAuth نوشن ساخته شده، به workspace فعلی محدود است و callback آن در Developer Portal ثبت شده؛ `NOTION_CLIENT_ID` در تنظیمات Wrangler قرار دارد.
- namespaceهای Rate Limiting و چهار secret قبلی در Worker production تنظیم‌اند؛ secret جدید Google هنوز وجود ندارد و deploy کد فعلی به همین دلیل متوقف است. فایل محلی `.dev.vars` در Git نادیده گرفته می‌شود.
- Google Desktop OAuth client ساخته شده و Client ID عمومی در Worker و تنظیمات محلی برنامه ثبت است. صفحهٔ رضایت در حالت External/Testing است و فقط حساب مالک به‌عنوان test user ثبت شده؛ اپ منتشر نشده است.
- کد شاخهٔ فعلی Google code exchange و refresh را در Worker انجام می‌دهد تا `client_secret` فقط سمت Worker بماند؛ برنامه همچنان از PKCE و loopback استفاده می‌کند. این دو endpoint هنوز در نسخهٔ production نیستند.
- نسخهٔ production فعلی `GET /health` را با ۲۰۰ پاسخ می‌دهد؛ درخواست آزمایشی به `/v1/auth/google/exchange` هنوز ۴۰۴ می‌دهد. Worker typecheck و ۳ تست، ۳۰ تست قرارداد دسکتاپ، build و publish محلی موفق‌اند؛ ورود زندهٔ Google/Notion و رضایت workspace هنوز انجام نشده‌اند.

## نیازمندی محلی

- Node.js 22.12 یا جدیدتر
- npm

```powershell
npm ci
Copy-Item .dev.vars.example .dev.vars
```

در `.dev.vars` پنج مقدار محرمانهٔ جداگانه قرار بده: `AUTH_SESSION_SIGNING_KEY`، `CONNECTION_HANDLE_SIGNING_KEY` و `HANDOFF_ENCRYPTION_KEY` هرکدام باید ۳۲ بایت تصادفی و Base64URL باشند؛ `NOTION_CLIENT_SECRET` را فقط از Notion Developer Portal و `GOOGLE_OAUTH_CLIENT_SECRET` را از Google Cloud بگیر. فایل `.dev.vars` در Git ignore است. مقدار Google secret فقط برای اجرای محلی یا انتقال به secretهای Worker است و نباید وارد تنظیمات برنامهٔ دسکتاپ شود.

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
npm test
```

Google Desktop client ID در Worker و تنظیمات محلی برنامه پیکربندی شده است. Worker و callback نوشن فعال‌اند؛ health بررسی شده، اما endpointهای تازهٔ Google هنوز deploy نشده‌اند و ورود زنده/رضایت workspace انجام نشده است.

## Endpointها

| Method | مسیر | کاربرد |
|---|---|---|
| `POST` | `/v1/auth/session` | اعتبارسنجی Google ID token و ساخت app session ۱۵ دقیقه‌ای |
| `POST` | `/v1/auth/google/exchange` | تبادل کد Google با PKCE و ساخت app session |
| `POST` | `/v1/auth/google/refresh` | refresh توکن Google و صدور app session جدید |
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

پنج نام secret در `wrangler.jsonc` به‌عنوان مقدارهای الزامی ثبت شده‌اند؛ هر پنج مورد باید در Worker production موجود باشند تا `wrangler deploy` موفق شود. اکنون چهار secret قبلی در Cloudflare هستند و `GOOGLE_OAUTH_CLIENT_SECRET` هنوز موجود نیست. Secretهای production در Cloudflare نگه‌داری می‌شوند؛ deploy کد فایل `.dev.vars` را نمی‌خواند. این فایل فقط برای توسعهٔ محلی است، در Git نادیده گرفته می‌شود و نباید commit شود. تغییر یک secret با `wrangler secret put` بلافاصله نسخه‌ای را deploy می‌کند. D1 تنها metadata کوتاه‌عمر و bundle رمز‌شده با AES-256-GCM را نگه می‌دارد. Refresh result پنج دقیقه رمز‌شده و tombstone idempotency حداکثر ۲۴ ساعت نگه داشته می‌شود. Cleanup هر پنج دقیقه اجرا می‌شود؛ TTLها در هر read هم جداگانه بررسی می‌شوند.

Cloudflare rate limiter یک لایهٔ کمکی با کلید per-location است؛ مقدارهای آن کنترل سراسری قطعی یا جایگزین پایش quota نیستند. تنظیم `observability.redact_query_string` برای جلوگیری از ثبت code/state در URLهای callback فعال است. در کد هیچ body، token، authorization header یا پاسخ خام Notion log نمی‌شود.

## دستورات استقرار

برای deploy از PowerShell و پوشهٔ Worker، از نسخهٔ محلی Wrangler استفاده کن:

```powershell
.\node_modules\.bin\wrangler.cmd deploy --strict
```

این دستور پس از ثبت secretهای production در Cloudflare، کد Worker را deploy می‌کند و secretها را فایل محلی نمی‌خواند. آدرس فعال و callback ثبت‌شده در Notion در ابتدای سند آمده‌اند؛ Google Desktop client نیز پیکربندی شده است.
