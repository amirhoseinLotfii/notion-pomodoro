# قرارداد پیشنهادی API برای Google و Notion OAuth — پیش‌نویس v1

- وضعیت: **پیش‌نویس فنی؛ هنوز قرارداد اجرایی/تأییدشده نیست**
- تاریخ بازبینی منابع رسمی: ۱۲ نوامبر ۲۰۲۶
- میزبان پیشنهادی: Cloudflare Workers + D1؛ کاربر هنوز provider را انتخاب نکرده است.
- دامنه: اعتبارسنجی هویت Google، مبادله و refresh/revoke توکن Notion، handoff کوتاه‌عمر به برنامهٔ Windows.
- خارج از دامنه: proxy درخواست‌های عادی Notion، ذخیرهٔ تسک/صفحه/session کاربر در backend، ایجاد schema، استقرار یا ثبت credential.

این سند جهت معماری تأییدشده را به یک قرارداد قابل‌بررسی تبدیل می‌کند. endpoint، TTL و خطاها پیشنهادند و تا انتخاب میزبان، ثبت OAuth clientها و تأیید failure policy نباید پیاده‌سازی‌شده یا binding فرض شوند.

## مرزها و تصمیم‌های پایه

1. ورود Google و رضایت Notion دو جریان جدا هستند. برنامهٔ Windows با مرورگر سیستم و OAuth نصب‌شدهٔ Google کار می‌کند؛ `openid` scope درخواست می‌شود، state و nonce محلی بررسی می‌شوند، و جریان با PKCE S256 و loopback redirect انجام می‌شود. Google ID token برای اعتبارسنجی HTTPS به Worker می‌رود؛ Google authorization code و refresh token هرگز به Worker ارسال نمی‌شوند. Google refresh token فقط روی دستگاه و با DPAPI نگه‌داری می‌شود تا خود برنامه بتواند ID token تازه بگیرد.
2. Worker امضا، `iss`, `aud`, `exp` و `sub` در ID token را بررسی می‌کند و یک app session کوتاه‌عمر صادر می‌کند. فقط Google `sub` شناسهٔ حساب است؛ email، نام و عکس لازم نیستند و ذخیره نمی‌شوند.
3. Notion `client_id` و redirect URI در Worker config قرار می‌گیرند؛ `NOTION_CLIENT_SECRET` فقط Worker Secret است. Notion API مستقیماً از برنامه فراخوانی می‌شود.
4. Notion OAuth مستندشده `state` را برای CSRF پشتیبانی می‌کند، اما در پارامترهای رسمی آن PKCE/code challenge تعریف نشده است. verifier این قرارداد صرفاً اثبات مالکیت handoff است و به Notion فرستاده نمی‌شود.
5. Access/refresh tokenهای پایدار در برنامه با DPAPI نگه‌داری می‌شوند. D1 فقط metadata موقت و بستهٔ token رمز‌شدهٔ در انتظار تحویل را نگه می‌دارد؛ هیچ Notion row یا محتوای Workspace در D1 ذخیره نمی‌شود.

## قرارداد HTTP مشترک

- Base URL: `https://<host>/v1`؛ host و دامنهٔ callback بعد از انتخاب provider ثبت می‌شوند.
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

این logout فقط app session را پایان می‌دهد؛ Google refresh token و Notion credentials رمز‌شدهٔ محلی باقی می‌مانند. معنای «خروج» در برابر «فراموش‌کردن حساب» باید پیش از پیاده‌سازی مشخص شود: گزینهٔ فراموش‌کردن باید پاک‌سازی محلی Google/Notion را از revoke راه‌دور Notion جدا کند و موفقیت revoke را فقط پس از تأیید upstream اعلام کند.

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

تکرار همان `requestId` برای همان `googleSub` و همان دو hash، همان تلاش و تنظیمات عمومی را برمی‌گرداند. استفادهٔ دوباره از همان کلید با hash متفاوت `409 IDEMPOTENCY_CONFLICT` است. رزرو idempotency و درج attempt باید اتمیک باشند تا دو retry هم‌زمان دو attempt نسازند. برنامه URL را در مرورگر سیستم باز می‌کند.

### ۲. Callback ثابت Notion — `GET /notion/oauth/callback`

Notion به redirect URI ثبت‌شده برمی‌گردد و `code` و `state` یا `error` و `state` می‌فرستد. این endpoint بدون app session است؛ Worker state را hash می‌کند، attempt یکتا را پیدا می‌کند و digestهای هم‌اندازه را با مقایسهٔ زمان‌ثابت تطبیق می‌دهد. سپس با update شرطی و یک lease محدود، تلاش را از `PENDING` به `EXCHANGING` می‌برد تا callback تکراری code را دوباره مبادله نکند. callback تکراری در حالت `EXCHANGING` فقط صفحهٔ ثابت «در حال پردازش» می‌گیرد و exchange تازه شروع نمی‌کند.

در حالت موفق، Worker کد را به `https://api.notion.com/v1/oauth/token` می‌فرستد؛ احراز Basic برابر Base64 از `NOTION_CLIENT_ID:NOTION_CLIENT_SECRET` است و body شامل `grant_type=authorization_code`، `code` و همان `redirect_uri` ثبت‌شده است. نتیجهٔ حداقلی شامل access/refresh token و workspace metadata است؛ Worker فقط فیلدهای لازم را نگه می‌دارد و هرگز آن را در صفحهٔ callback نشان نمی‌دهد. در صورت `access_denied` تلاش به `FAILED` می‌رود.

اگر timeout، خطای ذخیره‌سازی یا انقضای lease نتیجهٔ exchange را مبهم کند، callback با همان code دوباره exchange نمی‌شود. attempt به `EXCHANGE_OUTCOME_UNKNOWN` می‌رود و claim پاسخ `409 EXCHANGE_OUTCOME_UNKNOWN` می‌دهد تا برنامه اتصال تازه بخواهد. تکمیل دیررس فقط با compare-and-set روی همان lease مجاز است؛ اگر نتواند bundle را به‌صورت اتمیک ذخیره کند، نتیجه همچنان نامعلوم می‌ماند.

برای handoff، token bundle پیش از ذخیره در D1 با AES-256-GCM و `HANDOFF_ENCRYPTION_KEY` رمز می‌شود. nonce تصادفی و `attemptId`, `googleSub`, `expiresAt` به‌عنوان AAD استفاده می‌شوند. callback یک صفحهٔ ثابت و بدون JavaScript/منبع ثالث نشان می‌دهد: «اتصال دریافت شد؛ به برنامه برگردید.» پاسخ `no-store` و `no-referrer` است.

### ۳. تحویل امن — `POST /notion/oauth/attempts/{attemptId}/claim`

**درخواست**

```json
{ "verifier": "<raw verifier kept by the desktop app>" }
```

Worker هویت `sub` در app session و hash verifier را با تلاش تطبیق می‌دهد؛ digestهای ثابت ۳۲ بایتی باید با `crypto.subtle.timingSafeEqual()` مقایسه شوند. برای verifier/subject نامعتبر پاسخ عمومی `404 ATTEMPT_NOT_AVAILABLE` داده می‌شود تا endpoint وجود تلاش را افشا نکند.

- هنوز در جریان: `202` با `{ "status": "PENDING", "retryAfterSeconds": 2 }`.
- آماده: `200` با `{ "status": "READY", "credentials": { "accessToken": "…", "refreshToken": "…", "workspaceId": "…", "workspaceName": "…", "botId": "…" } }`.
- رد دسترسی: `409 AUTHORIZATION_DENIED`؛ انقضا: `410 ATTEMPT_EXPIRED`.
- نتیجهٔ مبهم code exchange: `409 EXCHANGE_OUTCOME_UNKNOWN`؛ کاربر باید رضایت تازه بدهد.

claim تا زمانی که برنامه `ack` ندهد idempotent است: retry با همان session/verifier همان bundle را تا زمان انقضای کوتاه برمی‌گرداند تا قطع شبکه پس از دریافت پاسخ موجب گم‌شدن refresh token نشود. برنامه ابتدا جفت token و workspace metadata را با DPAPI و نوشتن اتمیک ذخیره می‌کند؛ فقط بعد از موفقیت محلی، `ack` می‌فرستد.

### ۴. تأیید ذخیرهٔ محلی — `POST /notion/oauth/attempts/{attemptId}/ack`

درخواست همان verifier را در body دارد. Worker پس از تطبیق subject و verifier، ciphertext را حذف و وضعیت را `ACKED` می‌کند؛ retry پاسخ `204` می‌گیرد. اگر ذخیرهٔ محلی شکست بخورد، برنامه `ack` نمی‌فرستد و می‌تواند claim را تکرار کند.

## Refresh و disconnect

### Refresh — `POST /notion/tokens/refresh`

Notion refresh در سرور انجام می‌شود چون Basic credential آن شامل client secret است. endpoint به app session معتبر نیاز دارد. برنامه token قبلی را در body می‌فرستد؛ `requestId` یکتا باید بین retryهای همان عملیات ثابت بماند. Worker درخواست را با `(googleSub, requestId)` و hash refresh token رزرو می‌کند؛ فقط یک exchange برای آن رزرو اجرا می‌شود.

```json
{ "requestId": "<UUID>", "refreshToken": "<Notion refresh token>" }
```

Worker درخواست upstream را به `https://api.notion.com/v1/oauth/token` با Basic client credentials و body `{"grant_type":"refresh_token","refresh_token":"…"}` می‌فرستد. پاسخ تازهٔ Notion را کوتاه‌مدت، رمز‌شده و مرتبط با `(googleSub, requestId, hash(refreshToken))` در D1 نگه می‌دارد:

```json
{
  "requestId": "<UUID>",
  "credentials": { "accessToken": "…", "refreshToken": "…" }
}
```

پاسخ `200` نتیجهٔ آماده را می‌دهد؛ درخواست هم‌زمان با همان کلید تا آماده‌شدن نتیجه `202` و `Retry-After: 2` می‌گیرد، با body `{ "status": "PENDING", "retryAfterSeconds": 2 }`. تکرار همان request ID و همان refresh token همان نتیجه را می‌دهد؛ request ID با refresh token متفاوت `409 IDEMPOTENCY_CONFLICT` است. بعد از ذخیرهٔ اتمیک جفت جدید در DPAPI، برنامه `POST /notion/tokens/refresh/{requestId}/ack` را با همان session می‌زند؛ body ندارد، subject باید با رکورد یکی باشد و پاسخ موفق/تکراری `204` است. عمر پیشنهادی این cache پنج دقیقه است.

اگر مبادلهٔ Notion موفق شود ولی Worker نتواند نتیجه را با اطمینان در D1 ثبت کند، پاسخ باید `503 REFRESH_RESULT_UNCERTAIN` باشد؛ برنامه نباید refresh token قدیمی را پشت‌سرهم retry کند و باید مسیر reconnect/re-authorize را نشان دهد. معنای دقیق recovery این حالت باید پیش از release با رفتار token rotation نوشن اعتبارسنجی شود.

### لغو اتصال — `POST /notion/tokens/revoke`

درخواست به app session معتبر و access token فعلی در body نیاز دارد:

```json
{ "accessToken": "<current Notion access token>" }
```

Worker درخواست `POST https://api.notion.com/v1/oauth/revoke` را با `Authorization: Basic <base64(clientId:clientSecret)>`، `Content-Type: application/json`، `Notion-Version` پشتیبانی‌شده و body `{ "token": "<access token>" }` می‌فرستد. پس از پاسخ موفق Notion، برنامه می‌تواند credentialهای محلی را پاک کند. اگر شبکه نامطمئن باشد، وضعیت باید «لغو از راه دور تأیید نشد» بماند؛ حذف محلی و revoke از راه دور دو وضعیت مستقل‌اند و فقط با انتخاب کاربر از هم جدا می‌شوند.

مستند رسمی endpoint را «revoke access token» توصیف می‌کند؛ اثر دقیق آن روی refresh token، و رفتار retry پس از timeout، پیش از تضمین unlink کامل باید مستقلاً اثبات شود. قرارداد فعلی این اثر را فرض نمی‌گیرد.

## وضعیت‌ها، TTL و هم‌زمانی

| مورد | مقدار پیشنهادی | قاعده |
|---|---:|---|
| App session JWT | ۱۵ دقیقه | کوتاه‌عمر؛ refresh با ID token تازهٔ Google |
| OAuth attempt | ۱۵ دقیقه از ایجاد | پس از انقضا callback/claim رد شود |
| Notion handoff bundle | ۱۰ دقیقه پس از exchange موفق | تا `ack` قابل claim مجدد، سپس حذف |
| Refresh result cache | ۵ دقیقه | تا `ack` قابل retry، سپس حذف |

وضعیت تلاش: `PENDING → EXCHANGING → READY → ACKED`; رد/خطای مشخص کاربر `FAILED`، پایان TTL برابر `EXPIRED` و timeout مبهم exchange برابر `EXCHANGE_OUTCOME_UNKNOWN` است. وضعیت `EXCHANGING` lease محدود دارد؛ انقضای lease هرگز مجوز exchange دوباره با همان code نیست. برای refresh نیز `(googleSub, requestId)` باید unique باشد و وضعیت `PENDING → READY → ACKED` یا `REFRESH_OUTCOME_UNKNOWN` داشته باشد تا درخواست تکراری، refresh موازی نسازد.

همهٔ transitionهای D1 باید با update شرطی و `batch()` تراکنشی انجام شوند. expiry در هر read الزاماً بررسی می‌شود؛ cleanup زمان‌بندی‌شده نیز ciphertextهای منقضی را حذف می‌کند. retry و رقابت هم‌زمان دو claim باید قبل از release با آزمون قرارداد پوشش داده شوند.

## حریم خصوصی و ثبت رخداد

- هرگز `console.log` یا telemetry از ID token، Google refresh token، Notion code، state، verifier، access/refresh token، client secret یا request body حاوی این داده‌ها نداشته باش.
- callback ناگزیر code/state را در query دریافت می‌کند؛ access log باید query string را حذف/ماسک کند. لاگ‌ها فقط request ID، endpoint، status، latency و error code عمومی را ثبت کنند.
- Cloudflare Logs/Traces می‌توانند `url.full` و `url.query` را ثبت کنند؛ در تنظیمات Worker مقدار `observability.redactQueryString: true` باید صریحاً فعال شود (پیش‌فرض مستندشده false است). این تنظیم جای پاک‌سازی logهای سفارشی یا حذف body/authorization را نمی‌گیرد.
- state، verifier و شناسه‌های امنیتی فقط با `crypto.getRandomValues()`/`crypto.randomUUID()` ساخته شوند؛ از `Math.random()` استفاده نشود. digestهای هم‌اندازه با `crypto.subtle.timingSafeEqual()` مقایسه شوند.
- `googleSub`, hashها و ciphertextهای D1 فقط تا TTL نگه‌داری شوند؛ email و profile در D1 ثبت نشوند.
- rate limit برای session issuance، ایجاد attempt و claim اعمال شود؛ مقادیر نهایی پس از انتخاب میزبان ثبت شوند.
- D1 فقط ciphertext token را نگه می‌دارد؛ کلید رمزگذاری، امضای session و Notion secret در سه Worker Secret جدا باشند: `HANDOFF_ENCRYPTION_KEY`, `AUTH_SESSION_SIGNING_KEY`, `NOTION_CLIENT_SECRET`.
- callback پاسخ ثابت، `Cache-Control: no-store`, `Referrer-Policy: no-referrer` و CSP بدون منبع ثالث دارد.
- Workers Logs و Traces برای عیب‌یابی عملیاتی فعال شوند فقط وقتی query، authorization header و body به‌صورت کامل redact/allowlist شده باشند؛ eventهای ساختاریافته صرفاً فیلدهای مجاز بالا را ثبت کنند.

## خطاهای قراردادی پیشنهادی

| HTTP | `code` | رفتار برنامه |
|---:|---|---|
| 400 | `INVALID_REQUEST` | درخواست اصلاح شود؛ بدون تکرار خودکار |
| 401 | `SESSION_EXPIRED` / `INVALID_GOOGLE_TOKEN` | session تازه از Google گرفته شود |
| 404 | `ATTEMPT_NOT_AVAILABLE` | شروع دوبارهٔ اتصال |
| 409 | `IDEMPOTENCY_CONFLICT` / `AUTHORIZATION_DENIED` / `EXCHANGE_OUTCOME_UNKNOWN` | تعارض/رد دسترسی؛ برای نتیجهٔ مبهم اتصال تازه بخواهد |
| 410 | `ATTEMPT_EXPIRED` | ایجاد تلاش تازه |
| 429 | `RATE_LIMITED` | رعایت `Retry-After` |
| 502 | `NOTION_UPSTREAM_ERROR` | retry محدود فقط وقتی نتیجه مبهم نیست |
| 503 | `STORAGE_UNAVAILABLE` / `REFRESH_RESULT_UNCERTAIN` | حفظ credential فعلی؛ توقف retry کور |

## وابستگی‌ها و تصمیم‌های لازم پیش از اجرا

1. انتخاب صریح provider و domain/callback ثابت؛ این پیش‌نویس به‌تنهایی انتخاب Cloudflare محسوب نمی‌شود.
2. ثبت Google Desktop OAuth client، audience allowlist، Notion public integration، scope/capabilities و redirect URI.
3. تأیید TTLها، HS256 session، تمایز logout از «فراموش‌کردن حساب» و این‌که app session محلی تا پایان عمر کوتاه‌عمر در سمت سرور revoke نمی‌شود.
4. آزمون رفتار رسمی Notion در refresh token rotation، timeout مبهم و revoke؛ به‌خصوص اثر revoke access token بر refresh token.
5. سیاست جابه‌جایی Google account و جایگزینی Internal token فعلی؛ `googleSub` باید همراه connection metadata در DPAPI ذخیره شود تا credential حساب دیگر با ورود حساب تازه مخلوط نشود. توکن فعلی نباید قبل از ذخیره/اعتبارسنجی موفق OAuth جدید حذف شود.
6. تأیید D1 cleanup، log redaction، rate limits و مدیریت quota/دسترس‌پذیری برای محیط انتخابی.

## منابع رسمی بررسی‌شده

- [Google OAuth برای برنامه‌های desktop](https://developers.google.com/identity/protocols/oauth2/native-app) — مرورگر سیستم، PKCE، loopback و token refresh.
- [اعتبارسنجی Google ID token](https://developers.google.com/identity/gsi/web/guides/verify-google-id-token) — امضا، issuer، audience، expiry و شناسهٔ پایدار `sub`.
- [Notion OAuth authorization](https://developers.notion.com/guides/authorization/overview) — پارامترهای authorization، callback، code exchange و refresh.
- [Notion revoke token](https://developers.notion.com/reference/revoke-token) — endpoint رسمی revoke و مرز مستندشدهٔ access token.
- [Cloudflare D1 batch](https://developers.cloudflare.com/d1/worker-api/d1-database/) — تراکنش ترتیبی برای transitionهای D1.
- [Cloudflare Web Crypto](https://developers.cloudflare.com/workers/runtime-apis/web-crypto/) و [Worker Secrets](https://developers.cloudflare.com/workers/configuration/secrets/) — hashing/encryption و نگه‌داری secretها.
- [Cloudflare Wrangler configuration](https://developers.cloudflare.com/workers/wrangler/configuration/) و [Cloudflare trace attributes](https://developers.cloudflare.com/workers/observability/traces/spans-and-attributes/) — پیکربندی redaction و attributeهای URL در trace.
