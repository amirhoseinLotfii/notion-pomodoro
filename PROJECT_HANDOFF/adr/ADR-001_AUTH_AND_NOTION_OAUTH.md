# ADR-001 — هویت برنامه و Notion OAuth

- وضعیت: **جهت اصلی تأییدشده؛ جزئیات backend پیشنهادی/باز**
- نیازمندی‌ها: REQ-AUTH-001..004، REQ-ARCH-001
- تصمیم مرجع: D-04، D-05، D-06

## زمینه

Google social login هویت کاربر در اپ است. Notion OAuth مجوز مستقل و قابل‌لغو برای workspace خود کاربر است. قرارداد تأییدشده، backend حداقلی برای اعتبارسنجی Google و exchange امن OAuth code می‌خواهد؛ Notion API از client فراخوانی می‌شود. محل میزبانی و endpointها هنوز مشخص نیست.

## تصمیم

**تأییدشده:** دو رضایت/هویت جدا؛ secret سرویس در برنامهٔ client قرار نمی‌گیرد؛ backend proxy برای خواندن/نوشتن روزمرهٔ Notion ساخته نمی‌شود.

**پیشنهاد:**
1. client ورود Google را در جریان مناسب برنامهٔ native شروع کند.
2. backend token هویت را با issuer/audience/expiry معتبرسازی کند.
3. client کاربر را با browser سیستم به Notion OAuth هدایت کند و state تصادفی ضد-CSRF نگه دارد.
4. authorization code فقط به backend ارسال شود؛ secret سمت سرویس فقط آنجا باشد.
5. backend نتیجهٔ OAuth لازم برای فراخوانی Notion را امن به همان client session برگرداند.
6. token/refresh token در storage محافظت‌شدهٔ دستگاه بماند؛ refresh از backend broker انجام شود چون credential محرمانه نباید client-side باشد. این broker جزئیات پیشنهادی است و باید با قابلیت رسمی OAuth و UX قطع اتصال تأیید شود.

منبع رسمی Notion می‌گوید OAuth code با client credentials مبادله می‌شود و refresh token نیز به client secret نیاز دارد؛ secret را نمی‌توان در برنامهٔ desktop توزیع کرد. نگاه به [authorization overview](https://developers.notion.com/guides/authorization/overview). جزئیات قابل‌اجرا، scopeها و redirect هنوز در این ADR نهایی نیستند.

## پیشنهاد میزبانی رایگان — بررسی ۱۲ نوامبر ۲۰۲۶

برای نمونهٔ اولیه پیشنهاد می‌شود backend کوچک روی **Cloudflare Workers با TypeScript و D1** اجرا شود. Worker endpointهای HTTPS برای اعتبارسنجی Google و callback نوشن میزبانی می‌کند؛ `NOTION_CLIENT_SECRET` فقط به‌عنوان Worker Secret ثبت می‌شود. D1 فقط stateهای کوتاه‌عمر و نتیجهٔ یک‌بارمصرف OAuth handoff را با expiry نگه می‌دارد؛ tokenهای پایدار پس از تحویل به desktop در DPAPI کاربر ذخیره می‌شوند. هر token موقتی که حتماً در D1 لازم باشد باید پیش از نوشتن با کلید جداگانهٔ Cloudflare Secret رمز شود، TTL داشته باشد و پس از claim پاک شود.

در مستندات رسمی فعلی، Workers Free شامل ۱۰۰٬۰۰۰ درخواست در روز و حداکثر ۱۰ ms زمان CPU برای هر invocation است؛ D1 Free شامل ۵ میلیون ردیف‌خوانی و ۱۰۰٬۰۰۰ ردیف‌نوشتن در روز و ۵ GB فضای کل حساب است. با عبور از سقف روزانهٔ D1، queryها تا reset روزانه fail می‌شوند؛ پس این طرح برای نمونه و مصرف کم مناسب است، نه وعدهٔ دسترس‌پذیری تولیدی. Worker runtime عمدتاً بر JavaScript استاندارد وب متکی است، پس این گزینه یک backend TypeScript کوچک کنار client فعلی C#/.NET می‌سازد. شناسهٔ عمومی Google/Notion client در تنظیمات غیرمحرمانه قرار می‌گیرد؛ secretها فقط Worker Secret هستند.

جریان پیشنهادی در سطح معماری: desktop یک `state` تصادفی و یک verifier محلی فقط برای احراز handoff تولید می‌کند (این verifier، PKCE نوشن نیست)؛ فقط hash مربوط به state و verifier در D1 ذخیره می‌شود و verifier خام روی desktop می‌ماند. backend ابتدا ID token گوگل را با امضا/issuer/audience/expiry اعتبارسنجی و attempt کوتاه‌عمر را ثبت می‌کند؛ سپس Notion به callback HTTPS ثابت Worker می‌فرستد؛ Worker state را یک‌بارمصرف اعتبارسنجی، code را با secret سمت سرور مبادله و نتیجه را به handoff موقت متصل به verifier می‌گذارد؛ desktop نتیجه را از HTTPS claim می‌کند و tokenها را با DPAPI ذخیره می‌کند. code، state، ID/access/refresh token و secret نباید وارد log/telemetry شوند. شکل دقیق endpoint، TTL، محافظت verifier، قرارداد Google sign-in و شکست/پاک‌سازی هنوز باید در قرارداد اجرایی نهایی شود. Google Desktop OAuth باید از browser سیستم و PKCE استفاده کند؛ ID token باید سمت سرور با signature و `iss`/`aud`/`exp` بررسی شود.

**جایگزین:** Render می‌تواند backend دات‌نت را با Docker اجرا کند، اما Free web service پس از ۱۵ دقیقه بیکاری spin down می‌شود، گرم‌شدن مجدد معمولاً حدود یک دقیقه طول می‌کشد و filesystem آن موقت است؛ برای callbackهای تعاملی انتخاب ضعیف‌تری است. دیتابیس رایگان Render نیز ۳۰ روزه است. Cloudflare پیشنهاد بهتر برای این flow کم‌حجم و بی‌سرور است، مشروط به پذیرش TypeScript و محدودیت Free.

این فقط **پیشنهاد** است: هیچ حساب یا resourceای ایجاد، deploy یا تنظیم نشده و Notion/Google credential درخواست یا ثبت نشده است. قبل از شروع backend باید کاربر provider را انتخاب کند و Google OAuth client، Notion OAuth integration، HTTPS redirect/callback و secretها را در حساب‌های خودش پیکربندی کند. مستندات بررسی‌شده: [Cloudflare Workers pricing](https://developers.cloudflare.com/workers/platform/pricing/)، [D1 pricing](https://developers.cloudflare.com/d1/platform/pricing/)، [Worker Secrets](https://developers.cloudflare.com/workers/configuration/secrets/)، [Google Desktop OAuth](https://developers.google.com/identity/protocols/oauth2/native-app)، [Google ID token validation](https://developers.google.com/identity/openid-connect/openid-connect)، [Notion OAuth](https://developers.notion.com/guides/authorization/overview)، [Render Free services](https://render.com/docs/free)، [Render language support](https://render.com/docs/language-support).

## پیامدها

- کاربر برای Google و Notion دو مرحلهٔ مجزا می‌بیند.
- backend لازم است، اما نباید session/task data را proxy یا sync کند.
- backend availability می‌تواند login/initial OAuth/refresh را مسدود کند؛ پس از setup Notion API client-side و timer local هستند.
- token lifecycle، refresh، disconnect/revoke، timeout و audit logging باید contract شوند.
- Google token, OAuth code, Notion token و secret در logs/telemetry ممنوع‌اند.

## باز مانده

- Hosting، endpoint schema، TLS/domain، redirect URI، Google audience/client registration، Notion client registration و scope دقیق.
- پشتیبانی PKCE در flow انتخاب‌شده؛ تا منبع رسمی تأیید نشود، نباید جزو قرارداد قطعی باشد.
- آیا backend refresh broker است یا token rotation دیگری پیاده می‌شود.
- رفتار قطع اتصال و revoke در خطای شبکه.

