# ADR-001 — هویت برنامه و Notion OAuth

- وضعیت: **معماری و Cloudflare Workers + D1 تأیید شده؛ قرارداد API برای پیاده‌سازی محلی پذیرفته شده است**
- نیازمندی‌ها: REQ-AUTH-001..004، REQ-ARCH-001
- تصمیم مرجع: D-04، D-05، D-06

## زمینه

Google social login هویت کاربر در اپ است. Notion OAuth مجوز مستقل و قابل‌لغو برای workspace خود کاربر است. backend حداقلی هویت Google را اعتبارسنجی و OAuth code را با secret سمت سرور مبادله می‌کند؛ Notion API از client فراخوانی می‌شود. Cloudflare Workers + D1 انتخاب شده و قرارداد اجرایی در [API نسخهٔ ۱](../contracts/OAUTH_BACKEND_API_V1_DRAFT.md) ثبت شده است.

## تصمیم

**تأییدشده:** دو رضایت/هویت جدا؛ secret سرویس در برنامهٔ client قرار نمی‌گیرد؛ backend proxy برای خواندن/نوشتن روزمرهٔ Notion ساخته نمی‌شود.

**تصمیم‌های اجرایی تأییدشده:**
1. client ورود Google را در جریان مناسب برنامهٔ native شروع کند.
2. backend token هویت را با issuer/audience/expiry معتبرسازی کند.
3. client کاربر را با browser سیستم به Notion OAuth هدایت کند و state تصادفی ضد-CSRF نگه دارد.
4. authorization code فقط به backend ارسال شود؛ secret سمت سرویس فقط آنجا باشد.
5. backend نتیجهٔ OAuth لازم برای فراخوانی Notion را امن به همان client session برگرداند.
6. توکن‌های پایدار در storage محافظت‌شدهٔ دستگاه بمانند؛ Worker broker عملیات refresh/revoke باشد. نتیجهٔ مبهم باعث exchange مجدد کور نمی‌شود.
7. `connectionHandle` امضاشده با کلید مجزا، Google subject را به hash access/refresh token و workspace متصل کند. Handle در همان storage محافظت‌شدهٔ محلی نگه‌داری می‌شود و با چرخش کلید باطل خواهد شد.
8. خروج عادی فقط app session حافظه را تمام کند. فراموش‌کردن حساب، پاک‌سازی محلی را از revoke راه‌دور جدا کند؛ موفقیت revoke فقط پس از تأیید upstream اعلام شود.

منبع رسمی Notion می‌گوید OAuth code با client credentials مبادله می‌شود و refresh token نیز به client secret نیاز دارد؛ secret را نمی‌توان در برنامهٔ desktop توزیع کرد. نگاه به [authorization overview](https://developers.notion.com/guides/authorization/overview). جزئیات قابل‌اجرا، scopeها و redirect هنوز در این ADR نهایی نیستند.

## انتخاب میزبانی — بررسی ۱۲ نوامبر ۲۰۲۶

کاربر **Cloudflare Workers با TypeScript و D1** را انتخاب کرده است. Worker endpointهای HTTPS برای اعتبارسنجی Google و callback نوشن میزبانی می‌کند؛ `NOTION_CLIENT_SECRET` فقط Worker Secret است. D1 state کوتاه‌عمر و نتیجهٔ handoff رمز‌شده را با TTL نگه می‌دارد؛ tokenهای پایدار بعد از تحویل در DPAPI ذخیره می‌شوند. Refresh result نیز موقتاً با همان کلید AES-GCM رمز می‌شود و پس از ack/TTL ciphertext آن پاک خواهد شد.

در مستندات رسمی فعلی، Workers Free شامل ۱۰۰٬۰۰۰ درخواست در روز و حداکثر ۱۰ ms زمان CPU برای هر invocation است؛ D1 Free شامل ۵ میلیون ردیف‌خوانی و ۱۰۰٬۰۰۰ ردیف‌نوشتن در روز و ۵ GB فضای کل حساب است. با عبور از سقف روزانهٔ D1، queryها تا reset روزانه fail می‌شوند؛ پس این طرح برای نمونه و مصرف کم مناسب است، نه وعدهٔ دسترس‌پذیری تولیدی. Worker runtime عمدتاً بر JavaScript استاندارد وب متکی است، پس این گزینه یک backend TypeScript کوچک کنار client فعلی C#/.NET می‌سازد. شناسهٔ عمومی Google/Notion client در تنظیمات غیرمحرمانه قرار می‌گیرد؛ secretها فقط Worker Secret هستند.

Google Desktop OAuth از browser سیستم و PKCE استفاده می‌کند؛ ID token سمت Worker با signature و `iss`/`aud`/`exp` بررسی می‌شود. برای Notion، برنامه state ضد-CSRF و verifier جداگانهٔ handoff می‌سازد؛ فقط hash آن‌ها در D1 می‌ماند و verifier، PKCE نوشن نیست. برای ادامهٔ اتصال پس از handoff، Worker یک handle امضاشده صادر می‌کند تا درخواست‌های refresh/revoke به همان Google subject و جفت token متصل بمانند.

**جایگزین بررسی‌شده:** Render می‌تواند backend دات‌نت را با Docker اجرا کند، اما Free web service پس از ۱۵ دقیقه بیکاری spin down می‌شود و filesystem آن موقت است؛ برای callbackهای تعاملی انتخاب ضعیف‌تری است. Cloudflare برای این flow کم‌حجم و بی‌سرور انتخاب شده است، با پذیرش TypeScript و محدودیت Free.

انتخاب معماری **به معنی ساخت یا deploy نیست**: هیچ حساب یا resourceای ایجاد، deploy یا تنظیم نشده و credential Google/Notion درخواست یا ثبت نشده است. برای استفادهٔ زنده هنوز Google OAuth client، Notion integration، HTTPS redirect/callback، D1/Rate Limiting و Worker Secrets باید در حساب‌های کاربر پیکربندی شوند. مستندات بررسی‌شده: [Cloudflare Workers limits](https://developers.cloudflare.com/workers/platform/limits/)، [D1 pricing](https://developers.cloudflare.com/d1/platform/pricing/)، [D1 limits](https://developers.cloudflare.com/d1/reference/limits/)، [Worker Secrets](https://developers.cloudflare.com/workers/configuration/secrets/)، [Google Desktop OAuth](https://developers.google.com/identity/protocols/oauth2/native-app)، [Google ID token validation](https://developers.google.com/identity/openid-connect/openid-connect)، [Notion OAuth](https://developers.notion.com/guides/authorization/overview), [Render Free services](https://render.com/docs/free).

## پیامدها

- کاربر برای Google و Notion دو مرحلهٔ مجزا می‌بیند.
- backend لازم است، اما نباید session/task data را proxy یا sync کند.
- backend availability می‌تواند login/initial OAuth/refresh را مسدود کند؛ پس از setup Notion API client-side و timer local هستند.
- Worker محلی endpointهای refresh/revoke و timeout policy دارد؛ رفتار زنده با credentialهای واقعی هنوز آزموده نشده است.
- Google token, OAuth code, Notion token و secret در logs/telemetry ممنوع‌اند.

## باز مانده

- domain/callback/TLS، ثبت Google audience و Notion integration و secretهای واقعی هنوز لازم‌اند.
- Google PKCE در مستند رسمی native app تأیید شده؛ مستند OAuth نوشن PKCE را تعریف نمی‌کند، پس نباید فرض شود.
- جزئیات refresh rotation، recovery پس از timeout مبهم و اثر revoke روی refresh token باید با رفتار رسمی Notion اعتبارسنجی شوند.
- rate limit Cloudflare per-location approximation است، نه سقف سراسری قطعی؛ quota و availability لایهٔ رایگان باید در بهره‌برداری پایش شوند.

