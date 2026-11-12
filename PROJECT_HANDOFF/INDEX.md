# فهرست بستهٔ PROJECT_HANDOFF

این پوشه شامل ۱۷ سند handoff دریافت‌شده از Google Drive و اسناد برنامه‌ریزی تازهٔ همین بررسی است. ۱۷ سند منبع بدون بازنویسی در clone محلی اضافه شدند؛ خط زمانی 15_CONVERSATION_TIMELINE.md همان‌طور که منبع تصریح می‌کند بازسازی موضوعی است و transcript زمان‌دار کامل نیست.

## اسناد تکمیلی

- 17_WINDOWS_MVP_PRD.md — PRD قابل‌ردیابی، داستان‌ها و معیارهای پذیرش Windows MVP.
- 18_TARGET_ARCHITECTURE.md — معماری هدف، مرز مسئولیت‌ها، داده و امنیت.
- 19_NOTION_PROVISIONING_AND_SYNC.md — inventory، provisioning، checkpoint، readback، offline queue و idempotency.
- 20_USER_FLOWS_AND_QA.md — جریان‌های دقیق و ماتریس QA؛ همهٔ آزمون‌های این فایل برنامه‌ریزی‌شده‌اند و اجرا نشده‌اند.
- 21_OPEN_RISKS_AND_QUESTIONS.md — ریسک‌ها، محدودیت محیط و پرسش‌های واقعاً باز.
- 22_SCHEMA_VIEW_CHECKLIST.md — نام و نوع هر یک از ۸۲ view گزارش‌شده در inventory.
- 23_EXECUTION_ROADMAP.md — ساختار هدف، ترتیب فازها، وابستگی‌ها و معیار شروع/پایان هر بخش.
- 24_SKILLS_RESEARCH_AND_INSTALLATION.md — مهارت‌های آنلاین بررسی‌شده، نصب‌شده و گزینه‌های کنارگذاشته‌شده.
- contracts/OAUTH_BACKEND_API_V1_DRAFT.md — قرارداد اجرایی محلی endpointها، DTOها، امنیت handoff، TTL و خطاهای Google/Notion OAuth؛ host و credentialهای زنده هنوز تنظیم نشده‌اند.
- `backend/notion-pomodoro-oauth-worker/` — Worker TypeScript و D1 migration محلی برای Google session، Notion handoff/refresh/revoke و cleanup.
- `25_WINDOWS_OAUTH_INTEGRATION.md` — wiring محلی WPF برای Google PKCE و Notion OAuth، تنظیم عمومی لازم، refresh امن و مرزبندی Sign out / Forget / Revoke.
- adr/ — تصمیم‌های معماری و مواردی که نیاز به تصویب/اعتبارسنجی دارند.

## وضعیت مخزن پس از آغاز اجرا

- Repository: amirhoseinLotfii/notion-pomodoro
- Branch: main
- Baseline HEAD before implementation: d96890a88755d56e66aeaf346aa2966d158cb1d4
- First implementation section commit, pushed to `main`: 48be1adde4e5bf0b90cf9991f92d67579057c4d2
- Startup wiring section commit, pushed to `main`: e941b99c88bc62211a50841e9311a86bda2d4d87
- Notion application boundary commit, pushed to `main`: 7b1af27e250c93dac1abe260c64ddb420d05e026
- Protected local storage boundary commit, pushed to `main`: bf7c0813ce11ca11b43a3199514b0dfa6a40fc43
- Timer close/recovery lifecycle commit, pushed to `main`: a61453ea25dc2b938e94dc723a6b6210e5c7d7ff
- Free OAuth hosting proposal commit, pushed to `main`: 6074757411359d9ba075684ddd2c8bd8ab5ba2af
- OAuth provider/contract approval: Cloudflare Workers + D1 و قرارداد API نسخهٔ ۱ برای پیاده‌سازی محلی تأیید شدند.
- پیش از افزودن handoff: وضعیت clone تمیز بود.
- پس از آغاز اجرا: `Domain/Timer/MonotonicCountdown.cs`، `Presentation/Navigation/ShellRoute.cs`، قراردادهای `INotionWorkspaceClient`/`ISettingsStore`/`ITokenProtector` و `IDataProtector` به‌همراه adapterهای زیر `Infrastructure` افزوده شدند. `App.OnStartup` composition root است؛ `SettingsStore` و `WindowsDpapiDataProtector` فایل‌های settings و timer-state را در envelope نسخه‌دار رمزگذاری می‌کنند و JSON قدیمی را پس از parse موفق اتمیک مهاجرت می‌دهند. بستن هنگام تایمر فعال تأیید می‌خواهد و فقط پس از checkpoint موفق انجام می‌شود؛ startup تایمر را خودکار resume نمی‌کند و از کاربر تصمیم می‌گیرد. وضعیت declined به‌عنوان interrupted هنوز به قرارداد Notion وابسته است. Today/Tasks/History/Setup همچنان scaffold هستند و Timer نمای موجود را میزبانی می‌کند؛ Settings اکنون Google PKCE، Notion OAuth و DPAPI را به‌صورت محلی wire می‌کند. host/client ID واقعی، secretهای Worker، provisioning ابری، deploy و اجرای زنده باقی‌اند. فایل‌های test، تنظیمات واقعی Notion و خروجی اجرایی تغییر نکرده‌اند.
- چهار مهارت Codex در پروفایل کاربر نصب شدند؛ هیچ مهارت یا تنظیمی داخل repository نصب/تغییر نکرده است.
- build/test در برش‌های پیاده‌سازی‌شده اجرا نشده است. هیچ live Notion write، OAuth deployment یا release انجام نشده است.

## برچسب وضعیت

تصمیم تأییدشده، الزام محصول، پیشنهاد فنی، وضعیت فعلی کد و نتیجهٔ آزمون از هم جدا هستند. وجود test source به معنی pass نیست. وضعیت‌های Not run، Blocked و Unknown عمداً با موفقیت اشتباه گرفته نمی‌شوند.

منابع رسمی Notion در اسناد مربوط آمده‌اند. منبع هدف محصول README.fa.md، requirements.fa.md، flows.fa.md، latest-chat-update.fa.md، notion-schema-audit.fa.md، notion-schema-inventory.json و open-items.fa.md در پوشهٔ Product Discovery در Drive است.

