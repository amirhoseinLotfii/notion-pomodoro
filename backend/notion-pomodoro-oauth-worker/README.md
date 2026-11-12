# Notion Pomodoro OAuth Worker

این Worker فقط session کوتاه Google و جریان OAuth/refresh/revoke نوشن را مدیریت می‌کند. درخواست‌های روزمرهٔ Notion، Taskها، sessionهای Pomodoro و محتوای Workspace از D1 عبور نمی‌کنند.

## وضعیت

- D1 راه‌دور `notion-pomodoro-oauth` ساخته شده و migration `0001_create_oauth_state.sql` روی آن اجرا و readback شده است.
- شناسهٔ D1 و callback مورد انتظار در `wrangler.jsonc` ثبت شده‌اند. آدرس Worker تا زمان deploy فعال نیست.
- اتصال OAuth نوشن ساخته شده، به workspace فعلی محدود است و callback آن در Developer Portal ثبت شده؛ `NOTION_CLIENT_ID` در تنظیمات Wrangler قرار دارد.
- Worker، Google Desktop OAuth client، namespaceهای Rate Limiting و secretهای production هنوز آماده نیستند؛ Worker deploy و OAuth زنده اجرا نشده‌اند.
- `GOOGLE_OAUTH_CLIENT_ID` هنوز placeholder است و تا تنظیم آن، ورود Google به Worker کار نمی‌کند.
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

تا تنظیم Google Desktop client ID و secretهای Worker و deploy سرویس، جریان OAuth قابل استفاده نیست. اتصال نوشن و callback در Developer Portal ثبت شده‌اند، اما endpoint callback تا deploy فعال نخواهد بود.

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

چهار نام secret در `wrangler.jsonc` به‌عنوان مقدارهای الزامی ثبت شده‌اند تا deploy بدون آن‌ها رد شود. `wrangler secret put` بلافاصله Worker را deploy می‌کند؛ بنابراین secretها نباید جداگانه و پیش از آماده‌شدن تنظیمات OAuth ثبت شوند. پس از آماده‌شدن client IDها و ثبت callback، مقدارهای واقعی را در فایل secrets محلیِ نادیده‌گرفته‌شدهٔ Git نگه‌دار و با یک deploy واحد بارگذاری کن. هیچ secret یا deployی در این مرحله اجرا نشده است. D1 تنها metadata کوتاه‌عمر و bundle رمز‌شده با AES-256-GCM را نگه می‌دارد. Refresh result پنج دقیقه رمز‌شده و tombstone idempotency حداکثر ۲۴ ساعت نگه داشته می‌شود. Cleanup هر پنج دقیقه اجرا می‌شود؛ TTLها در هر read هم جداگانه بررسی می‌شوند.

Cloudflare rate limiter یک لایهٔ کمکی با کلید per-location است؛ مقدارهای آن کنترل سراسری قطعی یا جایگزین پایش quota نیستند. تنظیم `observability.redact_query_string` برای جلوگیری از ثبت code/state در URLهای callback فعال است. در کد هیچ body، token، authorization header یا پاسخ خام Notion log نمی‌شود.

## دستورات استقرار

پس از تنظیم Google Desktop client ID و تکمیل فایل محلی secrets، deploy واحد را با `npm run deploy -- --secrets-file .dev.vars` اجرا کن. اتصال نوشن و callback از قبل در Developer Portal ثبت شده‌اند. تنظیم `secrets.required` از deploy ناقص جلوگیری می‌کند. این دستور هنوز اجرا نشده است؛ D1 و migration راه‌دور آماده‌اند، اما Worker هنوز deploy نشده و OAuth زنده در دسترس نیست.
