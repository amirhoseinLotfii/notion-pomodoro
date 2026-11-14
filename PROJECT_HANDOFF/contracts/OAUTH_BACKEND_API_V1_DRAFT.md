# قرارداد API برای Google و Notion OAuth — نسخهٔ ۱

- وضعیت: **قرارداد اجرایی نسخهٔ ۱ تثبیت شده و Worker deploy شده است؛ ورود و اتصال زنده هنوز تأیید نشده‌اند**
- تاریخ بازبینی منابع رسمی: ۱۲ نوامبر ۲۰۲۶
- میزبان انتخاب‌شده: Cloudflare Workers + D1.
- دامنه: اعتبارسنجی هویت Google، مبادله و refresh/revoke توکن Notion، handoff کوتاه‌عمر به برنامهٔ Windows.
- خارج از دامنه: proxy درخواست‌های عادی Notion، ذخیرهٔ تسک/صفحه/session کاربر در backend، ایجاد schema، استقرار یا ثبت credential.

کاربر میزبانی Cloudflare Workers + D1 و این قرارداد را برای پیاده‌سازی تأیید کرده است. Worker در ۱۴ نوامبر ۲۰۲۶ روی host انتخاب‌شده deploy شد؛ health پاسخ `200` و وضعیت `ok` داد و D1 migration معوق ندارد. Google Desktop OAuth client ساخته شده، Client ID عمومی در Worker تنظیم است و حساب مالک تنها test user حالت External/Testing است؛ ورود Google، رضایت زندهٔ Notion و exchange/refresh واقعی هنوز انجام نشده‌اند.

## مرزها و تصمیم‌های پایه

1. ورود Google و رضایت Notion دو جریان جدا هستند. برنامهٔ Windows با مرورگر سیستم و OAuth نصب‌شدهٔ Google کار می‌کند؛ `openid` scope درخواست می‌شود، state و nonce محلی بررسی می‌شوند، و جریان با PKCE S256 و loopback redirect انجام می‌شود. Google ID token برای اعتبارسنجی HTTPS به Worker می‌رود؛ Google authorization code و refresh token هرگز به Worker ارسال نمی‌شوند. Google refresh token فقط روی دستگاه و با DPAPI نگه‌داری می‌شود تا خود برنامه بتواند ID token تازه بگیرد.
2. Worker امضا، `iss`, `aud`, `exp` و `sub` در ID token را بررسی می‌کند و یک app session کوتاه‌عمر صادر می‌کند. فقط Google `sub` شناسهٔ حساب است؛ email، نام و عکس لازم نیستند و ذخیره نمی‌شوند.
3. Notion `client_id` و redirect URI در Worker config قرار می‌گیرند؛ `NOTION_CLIENT_SECRET` فقط Worker Secret است. Notion API مستقیماً از برنامه فراخوانی می‌شود.
4. Notion OAuth مستندشده `state` را برای CSRF پشتیبانی می‌کند، اما در پارامترهای رسمی آن PKCE/code challenge تعریف نشده است. verifier این قرارداد صرفاً اثبات مالکیت handoff است و به Notion فرستاده نمی‌شود.
5. Access/refresh tokenهای پایدار و `connectionHandle` در برنامه با DPAPI نگه‌داری می‌شوند. D1 فقط metadata موقت و بستهٔ token رمز‌شدهٔ در انتظار تحویل را نگه می‌دارد؛ هیچ Notion row یا محتوای Workspace در D1 ذخیره نمی‌شود.
6. `connectionHandle` یک JWT امضاشده با کلید جداگانهٔ Worker است که `googleSub`، workspace metadata و hash توکن‌های فعلی را به هم پیوند می‌دهد. خود handle در تنظیمات محلی محافظت‌شده با DPAPI ذخیره می‌شود. Refresh و revoke باید handle و توکن‌های متناظر را بفرستند؛ تعویض کلید handleها را نامعتبر می‌کند و اتصال دوباره لازم خواهد شد.

## قرارداد HTTP مشترک

- Base URL: `https://notion-pomodoro-oauth-api.math-scratchpad-redux.workers.dev/v1`.
- JSON با UTF-8؛ نام فیلدهای قرارداد `camelCase` هستند. مسیر callback نوشن، به‌دلیل redirect رسمی OAuth، `GET` است.
- مسیرهای دیگر با `Authorization: Bearer <appSession>` محافظت می‌شوند؛ session در حافظهٔ برنامه می‌ماند و در DPAPI ذخیره نمی‌شود.
- تمام زمان‌ها UTC و ISO-8601 هستند. شناسه‌ها UUID تصادفی‌اند؛ state و verifier از حداقل ۳۲ بایت تصادفی رمزنگارانه ساخته می‌شوند.
- پاسخ‌های حاوی token و session باید `Cache-Control: no-store` داشته باشند. TLS اجباری است.
- خطاها قالب مشترک دارند:

```json
{
  "code": "ATTEMPT_EXPIRED",
  "message": "The authorization attempt expired.",
  "requestId": "<uuid>",
  "retryable": false
}
```

`message` برای نمایش مستقیم به کاربر طراحی نمی‌شود؛ UI بر اساس `code` پیام فارسی محلی نشان می‌دهد. متن پاسخ upstream و مقادیر token هرگز در خطا بازتاب داده نمی‌شوند.

## Google sign-in و app session

### خارج از API برنامه

برنامهٔ Windows مرورگر سیستم را باز می‌کند، با Google Desktop OAuth و PKCE S256 از loopback با پورت تصادفی استفاده می‌کند، authorization code را خودش با verifier مبادله می‌کند و `id_token` و `refresh_token` را از پاسخ می‌گیرد. فقط `id_token` به endpoint بعدی فرستاده می‌شود. Refresh token گوگل با DPAPI ذخیره می‌شود؛ دسترسی/refresh گوگل به سرویس Notion یا D1 سپرده نمی‌شود.

### `POST /auth/session`

**درخواست**

```json
{ "googleIdToken": "<Google ID token>" }
```

Worker امضای JWT را با کلید عمومی رسمی Google اعتبارسنجی می‌کند و `iss`, `aud`, `exp` و `sub` را بررسی می‌کند. `aud` باید در allowlist client IDهای ثبت‌شده باشد. دادهٔ profile در DB نوشته نمی‌شود.

**پاسخ `200`**

```json
{
  "sessionToken": "<short-lived app JWT>",
  "tokenType": "Bearer",
  "expiresAt": "<UTC timestamp>"
}
```

JWT با `HS256` امضا می‌شود؛ claimهای لازم `iss`, `aud`, `sub`, `iat`, `exp` هستند. عمر پیشنهادی ۱۵ دقیقه است. کلید امضا `AUTH_SESSION_SIGNING_KEY` در Worker Secret نگه‌داری می‌شود. logout محلی session را از حافظه پاک می‌کند؛ چون session stateless است، در سمت سرور تا `exp` قابل revoke نیست.

خروج عادی فقط app session در حافظه را پاک می‌کند. «فراموش‌کردن حساب» پاک‌سازی محلی Google/Notion را جدا از revoke راه‌دور انجام می‌دهد؛ برنامه فقط پس از پاسخ موفق Notion، لغو راه‌دور را تأییدشده نشان می‌دهد. این دو نتیجه جدا می‌مانند تا کاربر بتواند حتی هنگام در دسترس نبودن Notion، دادهٔ محلی را پاک کند.

**خطاها:** `400 INVALID_REQUEST`، `401 INVALID_GOOGLE_TOKEN`، `429 RATE_LIMITED`، `503 AUTH_PROVIDER_UNAVAILABLE`.

## اتصال Notion

### ۱. ساخت تلاش OAuth — `POST /notion/oauth/attempts`

الزام‌ها: app session معتبر. برنامه `state`, `verifier` و کلید idempotency UUID تصادفی می‌سازد و فقط hashهای `base64url(SHA-256(value))` را می‌فرستد. مقدار خام state و verifier فقط در حافظهٔ برنامه می‌ماند. در صورت بسته‌شدن برنامه وسط جریان، کاربر یک attempt تازه شروع می‌کند.

**درخواست**

```json
{
  "requestId": "<client-generated UUID>",
  "stateHash": "<base64url SHA-256 digest>",
  "verifierHash": "<base64url SHA-256 digest>"
}
```

Worker یک `attemptId` تصادفی می‌سازد. D1 فقط hash مربوط به state و verifier، `googleSub`، `requestId`، وضعیت و زمان انقضا را نگه می‌دارد؛ state خام ذخیره نمی‌شود. روی `(googleSub, requestId)` و `stateHash` قید unique لازم است. Worker مقدارهای عمومی `client_id` و `redirect_uri` را همراه پاسخ می‌دهد؛ برنامه authorization URL را با `URLSearchParams`، state خام خودش، `response_type=code` و `owner=user` می‌سازد. این کار باعث می‌شود retry همان `requestId` بدون ذخیرهٔ state خام هم idempotent بماند.

**پاسخ `201`**

```json
{
  "attemptId": "<uuid>",
  "authorization": {
    "endpoint": "https://api.notion.com/v1/oauth/authorize",
    "clientId": "<public Notion client ID>",
    "redirectUri": "<registered HTTPS callback URI>"
  },
  "expiresAt": "<UTC timestamp>"
}
```

تکرار همان `requestId` برای همان `googleSub` و همان دو hash، همان `attemptId` و وضعیت فعلی را برمی‌گرداند و attempt تازه نمی‌سازد. استفادهٔ دوباره از همان کلید با hash متفاوت `409 IDEMPOTENCY_CONFLICT` است. قید unique در D1 دو retry هم‌زمان را به یک attempt محدود می‌کند. برنامه URL را در مرورگر سیستم باز می‌کند.

### ۲. Callback ثابت Notion — `GET /notion/oauth/callback`

Notion به redirect URI ثبت‌شده برمی‌گردد و `code` و `state` یا `error` و `state` می‌فرستد. این endpoint بدون app session است؛ Worker state را hash می‌کند، attempt یکتا را پیدا می‌کند و digestهای هم‌اندازه را با مقایسهٔ زمان‌ثابت تطبیق می‌دهد. سپس با update شرطی و یک lease محدود، تلاش را از `PENDING` به `EXCHANGING` می‌برد تا callback تکراری code را دوباره مبادله نکند. callback تکراری در حالت `EXCHANGING` فقط صفحهٔ ثابت «در حال پردازش» می‌گیرد و exchange تازه شروع نمی‌کند.

در حالت موفق، Worker کد را به `https://api.notion.com/v1/oauth/token` می‌فرستد؛ احراز Basic برابر Base64 از `NOTION_CLIENT_ID:NOTION_CLIENT_SECRET` است و body شامل `grant_type=authorization_code`، `code` و همان `redirect_uri` ثبت‌شده است. نتیجهٔ حداقلی شامل access/refresh token و workspace metadata است؛ Worker فقط فیلدهای لازم را نگه می‌دارد و هرگز آن را در صفحهٔ callback نشان نمی‌دهد. در صورت `access_denied` تلاش به `FAILED` می‌رود.

اگر timeout، خطای ذخیره‌سازی یا انقضای lease نتیجهٔ exchange را مبهم کند، callback با همان code دوباره exchange نمی‌شود. attempt به `EXCHANGE_OUTCOME_UNKNOWN` می‌رود و claim پاسخ `409 EXCHANGE_OUTCOME_UNKNOWN` می‌دهد تا برنامه اتصال تازه بخواهد. ذخیرهٔ نتیجه فقط با compare-and-set روی lease معتبر انجام می‌شود؛ تکمیل پس از انقضای lease رد می‌شود.

برای handoff، token bundle پیش از ذخیره در D1 با AES-256-GCM و `HANDOFF_ENCRYPTION_KEY` رمز می‌شود. nonce تصادفی و `attemptId`, `googleSub`, `expiresAt` به‌عنوان AAD استفاده می‌شوند. callback یک صفحهٔ ثابت و بدون JavaScript/منبع ثالث نشان می‌دهد: «اتصال دریافت شد؛ به برنامه برگردید.» پاسخ `no-store` و `no-referrer` است.

### ۳. تحویل امن — `POST /notion/oauth/attempts/{attemptId}/claim`

**درخواست**

```json
{ "verifier": "<raw verifier kept by the desktop app>" }
```

Worker هویت `sub` در app session و hash verifier را با تلاش تطبیق می‌دهد؛ digestهای ثابت ۳۲ بایتی با مقایسهٔ زمان‌ثابت تطبیق داده می‌شوند. برای verifier/subject نامعتبر پاسخ عمومی `404 ATTEMPT_NOT_AVAILABLE` داده می‌شود تا endpoint وجود تلاش را افشا نکند.

- هنوز در جریان: `202` با `{ "status": "PENDING", "retryAfterSeconds": 2 }`.
- آماده: `200` با `{ "status": "READY", "credentials": { "accessToken": "…", "refreshToken": "…", "workspaceId": "…", "workspaceName": "…", "botId": "…", "connectionHandle": "…" } }`.
- رد دسترسی: `409 AUTHORIZATION_DENIED`؛ انقضا: `410 ATTEMPT_EXPIRED`.
- نتیجهٔ مبهم code exchange: `409 EXCHANGE_OUTCOME_UNKNOWN`؛ کاربر باید رضایت تازه بدهد.

claim تا زمانی که برنامه `ack` ندهد idempotent است: retry با همان session/verifier همان bundle را تا زمان انقضای کوتاه برمی‌گرداند تا قطع شبکه پس از دریافت پاسخ موجب گم‌شدن refresh token نشود. برنامه ابتدا جفت token و workspace metadata را با DPAPI و نوشتن اتمیک ذخیره می‌کند؛ فقط بعد از موفقیت محلی، `ack` می‌فرستد.

### ۴. تأیید ذخیرهٔ محلی — `POST /notion/oauth/attempts/{attemptId}/ack`

درخواست همان verifier را در body دارد. Worker پس از تطبیق subject و verifier، ciphertext را حذف و وضعیت را `ACKED` می‌کند؛ retry پاسخ `204` می‌گیرد. اگر ذخیرهٔ محلی شکست بخورد، برنامه `ack` نمی‌فرستد و می‌تواند claim را تکرار کند.

## Refresh و disconnect

### Refresh — `POST /notion/tokens/refresh`

Notion refresh در سرور انجام می‌شود چون Basic credential آن شامل client secret است. endpoint به app session معتبر نیاز دارد. برنامه token قبلی را در body می‌فرستد؛ `requestId` یکتا باید بین retryهای همان عملیات ثابت بماند. Worker درخواست را با `(googleSub, requestId)` و hash refresh token رزرو می‌کند؛ فقط یک exchange برای آن رزرو اجرا می‌شود.

```json
{
  "requestId": "<UUID>",
  "accessToken": "<current Notion access token>",
  "refreshToken": "<current Notion refresh token>",
  "connectionHandle": "<Worker-signed connection handle>"
}
```

Worker درخواست upstream را به `https://api.notion.com/v1/oauth/token` با Basic client credentials و body `{"grant_type":"refresh_token","refresh_token":"…"}` می‌فرستد. پاسخ تازهٔ Notion را کوتاه‌مدت، رمز‌شده و مرتبط با `(googleSub, requestId, hash(refreshToken))` در D1 نگه می‌دارد:

```json
{
  "requestId": "<UUID>",
  "credentials": {
    "accessToken": "…",
    "refreshToken": "…",
    "workspaceId": "…",
    "workspaceName": "…",
    "botId": "…",
    "connectionHandle": "<new handle bound to the rotated tokens>"
  }
}
```

پاسخ `200` نتیجهٔ آماده را می‌دهد؛ درخواست هم‌زمان با همان کلید تا آماده‌شدن نتیجه `202` و `Retry-After: 2` می‌گیرد، با body `{ "status": "PENDING", "retryAfterSeconds": 2 }`. تکرار همان request ID و همان refresh token همان نتیجه را می‌دهد؛ request ID با refresh token متفاوت `409 IDEMPOTENCY_CONFLICT` است. بعد از ذخیرهٔ اتمیک جفت جدید در DPAPI، برنامه `POST /notion/tokens/refresh/{requestId}/ack` را با همان session می‌زند؛ body ندارد، subject باید با رکورد یکی باشد و پاسخ موفق/تکراری `204` است. عمر پیشنهادی این cache پنج دقیقه است.

اگر مبادلهٔ Notion موفق شود ولی Worker نتواند نتیجه را با اطمینان در D1 ثبت کند، پاسخ باید `503 REFRESH_RESULT_UNCERTAIN` باشد؛ برنامه نباید refresh token قدیمی را پشت‌سرهم retry کند و باید مسیر reconnect/re-authorize را نشان دهد. معنای دقیق recovery این حالت باید پیش از release با رفتار token rotation نوشن اعتبارسنجی شود.

### لغو اتصال — `POST /notion/tokens/revoke`

درخواست به app session معتبر و access token فعلی در body نیاز دارد:

```json
{
  "accessToken": "<current Notion access token>",
  "connectionHandle": "<Worker-signed handle matching the access token>"
}
```

Worker درخواست `POST https://api.notion.com/v1/oauth/revoke` را با `Authorization: Basic <base64(clientId:clientSecret)>`، `Content-Type: application/json`، `Notion-Version` پشتیبانی‌شده و body `{ "token": "<access token>" }` می‌فرستد. پس از پاسخ موفق Notion، برنامه می‌تواند credentialهای محلی را پاک کند. اگر شبکه نامطمئن باشد، وضعیت باید «لغو از راه دور تأیید نشد» بماند؛ حذف محلی و revoke از راه دور دو وضعیت مستقل‌اند و فقط با انتخاب کاربر از هم جدا می‌شوند.

مستند رسمی endpoint را «revoke access token» توصیف می‌کند؛ اثر دقیق آن روی refresh token، و رفتار retry پس از timeout، پیش از تضمین unlink کامل باید مستقلاً اثبات شود. قرارداد فعلی این اثر را فرض نمی‌گیرد.

## وضعیت‌ها، TTL و هم‌زمانی

| مورد | مقدار پیشنهادی | قاعده |
|---|---:|---|
| App session JWT | ۱۵ دقیقه | کوتاه‌عمر؛ refresh با ID token تازهٔ Google |
| OAuth attempt | ۱۵ دقیقه از ایجاد | پس از انقضا callback/claim رد شود |
| Notion handoff bundle | ۱۰ دقیقه پس از exchange موفق | تا `ack` قابل claim مجدد، سپس حذف |
| OAuth attempt idempotency tombstone | ۲۴ ساعت | فقط subject، request ID و hashهای state/verifier نگه داشته می‌شوند تا retry attempt تکراری نسازد |
| Refresh result cache | ۵ دقیقه | تا `ack` قابل retry، سپس حذف |
| Refresh idempotency tombstone | ۲۴ ساعت | پس از حذف ciphertext، فقط hash توکن/شناسهٔ عملیات نگه داشته می‌شود تا retry دیرهنگام باعث exchange مجدد نشود |

وضعیت تلاش: `PENDING → EXCHANGING → READY → ACKED`; رد/خطای مشخص کاربر `FAILED`، پایان TTL برابر `EXPIRED` و timeout مبهم exchange برابر `EXCHANGE_OUTCOME_UNKNOWN` است. وضعیت `EXCHANGING` lease محدود دارد؛ انقضای lease هرگز مجوز exchange دوباره با همان code نیست. برای refresh نیز `(googleSub, requestId)` unique است و وضعیت `PROCESSING → READY → ACKED` یا `FAILED`/`EXPIRED`/`REFRESH_OUTCOME_UNKNOWN` دارد تا درخواست تکراری refresh موازی نسازد.

transitionهای حساس D1 با update شرطی و قیدهای unique انجام می‌شوند؛ cleanup دوره‌ای با `batch()`، ciphertextهای منقضی و tombstoneهای تاریخ‌گذشته را حذف می‌کند. پس از پاسخ مبهم code exchange یا refresh، retry با همان credential قدیمی exchange تازه‌ای راه نمی‌اندازد و اتصال دوباره لازم است.

## حریم خصوصی و ثبت رخداد

- هرگز `console.log` یا telemetry از ID token، Google refresh token، Notion code، state، verifier، access/refresh token، client secret یا request body حاوی این داده‌ها نداشته باش.
- callback ناگزیر code/state را در query دریافت می‌کند؛ access log باید query string را حذف/ماسک کند. لاگ‌ها فقط request ID، endpoint، status، latency و error code عمومی را ثبت کنند.
- Cloudflare Logs/Traces می‌توانند `url.full` و `url.query` را ثبت کنند؛ در Wrangler مقدار `observability.redact_query_string: true` فعال شده است. هیچ log سفارشی از body، authorization header، token یا پاسخ upstream نوشته نمی‌شود.
- state، verifier و شناسه‌های امنیتی فقط با `crypto.getRandomValues()`/`crypto.randomUUID()` ساخته شوند؛ از `Math.random()` استفاده نشود. مقایسهٔ hashهای verifier با حلقهٔ زمان‌ثابت انجام شود.
- `googleSub`, hashها و ciphertextهای D1 فقط تا TTL نگه‌داری شوند؛ email و profile در D1 ثبت نشوند.
- rate limit برای session issuance، ایجاد attempt، claim و token operations در Wrangler تعریف شده است؛ این محدودیت‌ها per-location و کمکی هستند.
- D1 فقط ciphertext token را نگه می‌دارد؛ کلید رمزگذاری، امضای session، امضای connection handle و Notion secret در چهار Worker Secret جدا هستند: `HANDOFF_ENCRYPTION_KEY`, `AUTH_SESSION_SIGNING_KEY`, `CONNECTION_HANDLE_SIGNING_KEY`, `NOTION_CLIENT_SECRET`.
- callback پاسخ ثابت، `Cache-Control: no-store`, `Referrer-Policy: no-referrer` و CSP بدون منبع ثالث دارد.
- تنظیم نمونهٔ Wrangler با sampling ده‌درصدی و query redaction تنظیم شده است؛ هیچ رخداد ساختاریافتهٔ حاوی دادهٔ کاربر تولید نمی‌شود.

## خطاهای قراردادی پیشنهادی

| HTTP | `code` | رفتار برنامه |
|---:|---|---|
| 400 | `INVALID_REQUEST` | درخواست اصلاح شود؛ بدون تکرار خودکار |
| 401 | `SESSION_EXPIRED` / `INVALID_GOOGLE_TOKEN` | session تازه از Google گرفته شود |
| 404 | `ATTEMPT_NOT_AVAILABLE` | شروع دوبارهٔ اتصال |
| 409 | `IDEMPOTENCY_CONFLICT` / `AUTHORIZATION_DENIED` / `EXCHANGE_OUTCOME_UNKNOWN` / `REFRESH_RESULT_EXPIRED` | تعارض/رد دسترسی؛ برای نتیجهٔ مبهم یا cache منقضی اتصال تازه بخواهد |
| 410 | `ATTEMPT_EXPIRED` | ایجاد تلاش تازه |
| 429 | `RATE_LIMITED` | رعایت `Retry-After` |
| 502 | `NOTION_UPSTREAM_ERROR` / `REVOKE_NOT_CONFIRMED` | نتیجهٔ مبهم خودکار retry نشود؛ کاربر وضعیت اتصال را دوباره بررسی کند |
| 503 | `STORAGE_UNAVAILABLE` / `REFRESH_RESULT_UNCERTAIN` | حفظ credential فعلی؛ توقف retry کور |

## وابستگی‌ها و گام‌های لازم پیش از استفادهٔ زنده

1. **انجام‌شده:** Worker روی نشانی بالا deploy شده، callback ثابت در Notion ثبت است، `/health` پاسخ `200` داده و Wrangler هیچ migration معوقی گزارش نکرده است.
2. **انجام‌شده:** Google Desktop OAuth client ساخته شده و `GOOGLE_OAUTH_CLIENT_ID` در تنظیمات Worker ثبت است؛ اپ در حالت Testing و با یک test user باقی می‌ماند تا ورود زنده راستی‌آزمایی شود. اتصال Notion و callback نیز تنظیم شده‌اند.
3. کد Windows به DTOهای همین قرارداد و UX جداگانهٔ Sign out، Forget local و Revoke + forget وصل شده است؛ انتشار self-contained ویندوز موفق شده، اما typecheck و آزمون‌های برنامه اجرا نشده‌اند.
4. پیش از release، رفتار واقعی Notion در refresh token rotation، timeout مبهم و revoke باید تأیید شود؛ به‌ویژه اثر revoke access token روی refresh token. قرارداد مقرر می‌کند در نتیجهٔ نامطمئن refresh، token قدیمی کورکورانه دوباره فرستاده نشود و اتصال دوباره پیشنهاد شود.
5. جابه‌جایی Google account و جایگزینی Internal token باید سناریووار تأیید شود. `googleSub` همراه metadata اتصال در DPAPI ذخیره می‌شود و credential قبلی تا ذخیرهٔ اتمیک اتصال تازه حفظ می‌شود.
6. **انجام‌شده:** D1، namespaceهای Rate Limiting و secretهای Worker پیکربندی شده‌اند و همراه deploy منتشر شده‌اند؛ OAuth واقعی و Notion write در workspace اجرا نشده‌اند.

## وضعیت پیاده‌سازی محلی

- Worker در `backend/notion-pomodoro-oauth-worker` مسیرهای session، ساخت attempt، callback، claim/ack، refresh/ack، revoke و cleanup زمان‌بندی‌شده را دارد.
- D1 migration محلی فایل `0001_create_oauth_state.sql` است و وضعیت remote آن جاری است. dry-run و deploy Wrangler و انتشار self-contained برنامه موفق شده‌اند؛ typecheck و تست‌های برنامه اجرا نشده‌اند.
- `GOOGLE_OAUTH_CLIENT_ID` در Worker تنظیم شده است؛ Google sign-in و اتصال end-to-end Notion تا تکمیل ورود و رضایت کاربر در برنامهٔ Windows تأیید نمی‌شوند.
- پاسخ claim و refresh شامل `connectionHandle` امضاشده است. درخواست‌های refresh/revoke به Google subject و hashهای توکن متصل‌اند تا credentialهای یک حساب با حساب دیگر مخلوط نشوند.
- callback/refresh با lease و tombstone idempotency محافظت می‌شوند. نتیجهٔ مبهم عمداً به exchange مجدد منجر نمی‌شود.
- Cloudflare rate limiter محلی یک لایهٔ کمکی است؛ مقدارهای simple آن per location هستند و جای کنترل سوءاستفادهٔ سراسری را نمی‌گیرند.

## منابع رسمی بررسی‌شده

- [Google OAuth برای برنامه‌های desktop](https://developers.google.com/identity/protocols/oauth2/native-app) — مرورگر سیستم، PKCE، loopback و token refresh.
- [اعتبارسنجی Google ID token](https://developers.google.com/identity/gsi/web/guides/verify-google-id-token) — امضا، issuer، audience، expiry و شناسهٔ پایدار `sub`.
- [Notion OAuth authorization](https://developers.notion.com/guides/authorization/overview) — پارامترهای authorization، callback، code exchange و refresh.
- [Notion revoke token](https://developers.notion.com/reference/revoke-token) — endpoint رسمی revoke و مرز مستندشدهٔ access token.
- [Cloudflare D1 batch](https://developers.cloudflare.com/d1/worker-api/d1-database/) — تراکنش ترتیبی برای transitionهای D1.
- [Cloudflare Web Crypto](https://developers.cloudflare.com/workers/runtime-apis/web-crypto/) و [Worker Secrets](https://developers.cloudflare.com/workers/configuration/secrets/) — hashing/encryption و نگه‌داری secretها.
- [Cloudflare Wrangler configuration](https://developers.cloudflare.com/workers/wrangler/configuration/)، [Cloudflare Worker settings API](https://developers.cloudflare.com/api/typescript/resources/workers/subresources/scripts/subresources/script_and_version_settings/) و [Cloudflare trace attributes](https://developers.cloudflare.com/workers/observability/traces/spans-and-attributes/) — پیکربندی `redact_query_string` و attributeهای URL در trace.
