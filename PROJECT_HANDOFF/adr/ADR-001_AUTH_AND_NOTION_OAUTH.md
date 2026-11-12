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

