# نمایه دانش برای ایجنت‌ها (KNOWLEDGE_INDEX_FA)

این سند می‌گوید برای هر نوع کاری، اول کدام سند محصول را بخوانید. همهٔ مسیرها با دستور `ls` در همین نشست تأیید شده‌اند. قواعد کلی در [AGENTS.md](../../AGENTS.md) است.

## جدول «نوع کار ← سند اول»

| نوع کار | سندهای اول برای خواندن | نکته |
|---|---|---|
| تایمر و نشست‌ها (Session) | `PROJECT_HANDOFF/adr/ADR-004_TIMER_LIFECYCLE.md`، `PROJECT_HANDOFF/17_WINDOWS_MVP_PRD.md` | ساعت مونوتونیک؛ وقفهٔ دیواری زمان فوکوس نیست |
| تأمین (Provisioning) و اسکیمای نوشن | `PROJECT_HANDOFF/adr/ADR-003_NOTION_PROVISIONING.md`، `PROJECT_HANDOFF/19_NOTION_PROVISIONING_AND_SYNC.md`، `PROJECT_HANDOFF/22_SCHEMA_VIEW_CHECKLIST.md`، `schema/notion-schema.v1.json` | تغییر فقط افزایشی (additive) با برچسب منبع |
| کش آفلاین و صف | `PROJECT_HANDOFF/adr/ADR-005_OFFLINE_QUEUE_AND_IDEMPOTENCY.md`، `PROJECT_HANDOFF/adr/ADR-002_SECURE_LOCAL_STORAGE.md` | بازسازی نشست به‌صورت آفلاین ممنوع |
| OAuth و Worker | `PROJECT_HANDOFF/adr/ADR-001_AUTH_AND_NOTION_OAUTH.md`، `PROJECT_HANDOFF/25_WINDOWS_OAUTH_INTEGRATION.md`، `PROJECT_HANDOFF/contracts/OAUTH_BACKEND_API_V1_DRAFT.md` | قرارداد Worker همین درفت است؛ مسیر بازگشت `/v1/notion/oauth/callback` |
| رابط کاربری و سیستم طراحی | `PROJECT_HANDOFF/06_UI_UX_DESIGN_SYSTEM.md`، `docs/design/DESIGN_SYSTEM_FA.md`، `docs/design/BRAND.md`، `.agents/rules/design-system.md` | توکن‌ها در `src/Design/Tokens/`؛ رنگ هاردکد ممنوع |
| تست و تأیید | `PROJECT_HANDOFF/20_USER_FLOWS_AND_QA.md`، `docs/agent/VALIDATION_FA.md`، `.agents/rules/tests.md` | شمارش تست فقط از فایل‌های trx |
| انتشار و نصب‌کننده | `scripts/build-release.ps1`، `scripts/installer-smoke.ps1`، `installer/NotionPomodoro.iss`، `.agents/rules/release.md` | هرگز release یا tag ساخته نمی‌شود |
| معماری و جهت وابستگی | `PROJECT_HANDOFF/18_TARGET_ARCHITECTURE.md`، `PROJECT_HANDOFF/adr/ADR-006_CURRENT_TO_TARGET_CONTRACT.md`، `PROJECT_HANDOFF/07_TECHNICAL_ARCHITECTURE.md` | جهت: Presentation ← Application ← Domain |
| الزامات و جریان کاربر | `PROJECT_HANDOFF/02_COMPLETE_REQUIREMENTS.md`، `PROJECT_HANDOFF/05_USER_FLOWS.md`، `PROJECT_HANDOFF/20_USER_FLOWS_AND_QA.md` | مرجع حکم برای رفتار محصول |
| وضعیت اجرا و ریسک‌ها | `PROJECT_HANDOFF/10_IMPLEMENTATION_STATUS.md`، `PROJECT_HANDOFF/14_OPEN_QUESTIONS_AND_RISKS.md`، `PROJECT_HANDOFF/21_OPEN_RISKS_AND_QUESTIONS.md` | ممکن است قدیمی باشند؛ با کد زنده تطبیق دهید |
| تصمیم‌های محصول | `PROJECT_HANDOFF/04_DECISION_LOG.md`، `PROJECT_HANDOFF/13_USER_PREFERENCES_AND_RULES.md` | تصمیم جدید فقط با تصمیم مالک |
| شروع یک نشست جدید | `PROJECT_HANDOFF/00_MASTER_HANDOFF.md`، `PROJECT_HANDOFF/16_NEW_CHAT_STARTER_PROMPT.md` | `00_MASTER_HANDOFF` به وضعیت قدیمی main اشاره می‌کند؛ وضعیت فعلی را با git تأیید کنید |

## برخورد با سند گم‌شده یا منسوخ (STALE_REF)

- اگر مسیری که سند دیگری به آن ارجاع می‌دهد وجود ندارد یا سند جایگزین شده، در گزارش بنویسید: `STALE_REF: <مسیر>`.
- به‌جای حدس زدن نیازمندی گم‌شده، به کد زنده و جدیدترین ADR پذیرفته‌شده تکیه کنید.
- موارد شناخته‌شدهٔ فعلی (تأییدشده در همین نشست):
  - `STALE_REF: schema/source/notion-export-current.md` — پوشهٔ `schema/source/` اصلاً وجود ندارد؛ همین موضوع چهار تست `ProvisionerTargetSchemaTests` را قرمز نگه می‌دارد.
  - `STALE_REF: docs/product-discovery/` — در `PROJECT_HANDOFF/16_NEW_CHAT_STARTER_PROMPT.md` ارجاع شده ولی وجود ندارد.
  - `PROJECT_HANDOFF/00_MASTER_HANDOFF.md` به وضعیت قدیمی شاخهٔ main ارجاع می‌دهد؛ از وضعیت شاخهٔ فعلی با git استفاده کنید.

## موارد فقط-مالک (Owner-only)

این کارها با اتوماسیون ایجنت انجام نمی‌شود:

1. ورود واقعی Google و OAuth واقعی نوشن با حساب‌های واقعی.
2. بررسی DPI واقعی ویندوز در ۱۲۵ و ۱۵۰ درصد (تست‌های موجود فقط شبیه‌سازی‌شده هستند و «Simulated» گزارش می‌شوند).
3. تست‌های Live — فقط با `RUN_LIVE_TESTS=1` و `NOTION_TEST_TOKEN` و `NOTION_TEST_PARENT_PAGE` در محیط؛ توکن هرگز در چت درخواست یا نوشته نمی‌شود.
4. چرخش (rotate) هر client secret که در چت یا فایلی پaste شده است؛ شامل secret نوشن، secret گوگل و توکن داخلی نوشن.
5. آپلود `schema/source/notion-export-current.md` برای باز کردن چهار تست هدف.
6. تصمیم دربارهٔ رنگ‌های برند، لوگو و ارقام فارسی (فعلاً ASSUMPTION).
