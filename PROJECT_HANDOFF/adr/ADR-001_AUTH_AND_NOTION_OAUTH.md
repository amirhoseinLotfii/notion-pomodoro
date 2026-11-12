# ADR-001 — هویت برنامه و Notion OAuth

- وضعیت: **جهت معماری تأییدشده؛ provider و قرارداد اجرایی هنوز باز؛ پیش‌نویس API آمادهٔ بازبینی**
- نیازمندی‌ها: REQ-AUTH-001..004، REQ-ARCH-001
- تصمیم مرجع: D-04، D-05، D-06

## زمینه

Google social login هویت کاربر در اپ است. Notion OAuth مجوز مستقل و قابل‌لغو برای workspace خود کاربر است. قرارداد تأییدشده، backend حداقلی برای اعتبارسنجی Google و exchange امن OAuth code می‌خواهد؛ Notion API از client فراخوانی می‌شود. Cloudflare Workers + D1 گزینهٔ میزبانی پیشنهادی است اما انتخاب نشده؛ پیش‌نویس endpointها در [قرارداد API نسخهٔ ۱](../contracts/OAUTH_BACKEND_API_V1_DRAFT.md) ثبت شده است.

## تصمیم

**تأییدشده:** دو رضایت/هویت جدا؛ secret سرویس در برنامهٔ client قرار نمی‌گیرد؛ backend proxy برای خواندن/نوشتن روزمرهٔ Notion ساخته نمی‌شود.

**پیشنهاد:**
1. client ورود Google را در جریان مناسب برنامهٔ native شروع کند.
2. backend token هویت را با issuer/audience/expiry معتبرسازی کند.
3. client کاربر را با browser سیستم به Notion OAuth هدایت کند و state تصادفی ضد-CSRF نگه دارد.
4. authorization code فقط به backend ارسال شود؛ secret سمت سرویس فقط آنجا باشد.
5. backend نتیجهٔ OAuth لازم برای فراخوانی Notion را امن به همان client session برگرداند.
6. token/refresh token پایدار در storage محافظت‌شدهٔ دستگاه بماند؛ قرارداد پیشنهادی refresh/revoke broker در پیش‌نویس API آمده، اما failure/rotation و رفتار قطع اتصال پیش از پیاده‌سازی باید تأیید شوند.

منبع رسمی Notion می‌گوید OAuth code با client credentials مبادله می‌شود و refresh token نیز به client secret نیاز دارد؛ secret را نمی‌توان در برنامهٔ desktop توزیع کرد. نگاه به [authorization overview](https://developers.notion.com/guides/authorization/overview). جزئیات قابل‌اجرا، scopeها و redirect هنوز در این ADR نهایی نیستند.

## پیشنهاد میزبانی رایگان — بررسی ۱۲ نوامبر ۲۰۲۶

برای نمونهٔ اولیه پیشنهاد می‌شود backend کوچک روی **Cloudflare Workers با TypeScript و D1** اجرا شود. Worker endpointهای HTTPS برای اعتبارسنجی Google و callback نوشن میزبانی می‌کند؛ `NOTION_CLIENT_SECRET` فقط به‌عنوان Worker Secret ثبت می‌شود. D1 فقط stateهای کوتاه‌عمر و نتیجهٔ یک‌بارمصرف OAuth handoff را با expiry نگه می‌دارد؛ tokenهای پایدار پس از تحویل به desktop در DPAPI کاربر ذخیره می‌شوند. هر token موقتی که حتماً در D1 لازم باشد باید پیش از نوشتن با کلید جداگانهٔ Cloudflare Secret رمز شود، TTL داشته باشد و پس از claim پاک شود.

در مستندات رسمی فعلی، Workers Free شامل ۱۰۰٬۰۰۰ درخواست در روز و حداکثر ۱۰ ms زمان CPU برای هر invocation است؛ D1 Free شامل ۵ میلیون ردیف‌خوانی و ۱۰۰٬۰۰۰ ردیف‌نوشتن در روز و ۵ GB فضای کل حساب است. با عبور از سقف روزانهٔ D1، queryها تا reset روزانه fail می‌شوند؛ پس این طرح برای نمونه و مصرف کم مناسب است، نه وعدهٔ دسترس‌پذیری تولیدی. Worker runtime عمدتاً بر JavaScript استاندارد وب متکی است، پس این گزینه یک backend TypeScript کوچک کنار client فعلی C#/.NET می‌سازد. شناسهٔ عمومی Google/Notion client در تنظیمات غیرمحرمانه قرار می‌گیرد؛ secretها فقط Worker Secret هستند.

جریان پیشنهادی در سطح معماری و جزئیات endpoint/TTL در [پیش‌نویس قرارداد API](../contracts/OAUTH_BACKEND_API_V1_DRAFT.md) آمده است. این پیش‌نویس binding نیست. Google Desktop OAuth از browser سیستم و PKCE استفاده می‌کند؛ ID token سمت Worker با signature و `iss`/`aud`/`exp` بررسی می‌شود. برای Notion، برنامه state ضد-CSRF و verifier جداگانهٔ handoff می‌سازد؛ فقط hash آن‌ها در D1 می‌ماند و verifier، PKCE نوشن نیست.

**جایگزین:** Render می‌تواند backend دات‌نت را با Docker اجرا کند، اما Free web service پس از ۱۵ دقیقه بیکاری spin down می‌شود، گرم‌شدن مجدد معمولاً حدود یک دقیقه طول می‌کشد و filesystem آن موقت است؛ برای callbackهای تعاملی انتخاب ضعیف‌تری است. دیتابیس رایگان Render نیز ۳۰ روزه است. Cloudflare پیشنهاد بهتر برای این flow کم‌حجم و بی‌سرور است، مشروط به پذیرش TypeScript و محدودیت Free.

این فقط **پیشنهاد** است: هیچ حساب یا resourceای ایجاد، deploy یا تنظیم نشده و Notion/Google credential درخواست یا ثبت نشده است. قبل از شروع backend باید کاربر provider را انتخاب کند و Google OAuth client، Notion OAuth integration، HTTPS redirect/callback و secretها را در حساب‌های خودش پیکربندی کند. مستندات بررسی‌شده: [Cloudflare Workers pricing](https://developers.cloudflare.com/workers/platform/pricing/)، [D1 pricing](https://developers.cloudflare.com/d1/platform/pricing/)، [Worker Secrets](https://developers.cloudflare.com/workers/configuration/secrets/)، [Google Desktop OAuth](https://developers.google.com/identity/protocols/oauth2/native-app)، [Google ID token validation](https://developers.google.com/identity/openid-connect/openid-connect)، [Notion OAuth](https://developers.notion.com/guides/authorization/overview)، [Render Free services](https://render.com/docs/free)، [Render language support](https://render.com/docs/language-support).

## پیامدها

- کاربر برای Google و Notion دو مرحلهٔ مجزا می‌بیند.
- backend لازم است، اما نباید session/task data را proxy یا sync کند.
- backend availability می‌تواند login/initial OAuth/refresh را مسدود کند؛ پس از setup Notion API client-side و timer local هستند.
- token lifecycle، refresh، disconnect/revoke، timeout و audit logging در پیش‌نویس قرارداد آمده‌اند؛ هنوز تصویب یا پیاده‌سازی نشده‌اند.
- Google token, OAuth code, Notion token و secret در logs/telemetry ممنوع‌اند.

## باز مانده

- انتخاب provider، domain/callback/TLS و ثبت Google audience و Notion integration هنوز لازم است.
- Google PKCE در مستند رسمی native app تأیید شده؛ مستند OAuth نوشن PKCE را تعریف نمی‌کند، پس نباید فرض شود.
- جزئیات refresh rotation، recovery پس از timeout مبهم و اثر revoke روی refresh token باید با رفتار رسمی Notion اعتبارسنجی شوند.
- پیش‌نویس API، TTLها، HS256 session، rate limit و retention باید قبل از پیاده‌سازی تصویب شوند.

