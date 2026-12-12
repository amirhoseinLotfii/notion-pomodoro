# ساختار مخزن (STRUCTURE_FA)

وضعیت فعلی، تولیدشده از `git ls-files` در همین نشست (۱۵۶ فایل پیش از افزودن لایهٔ ایجنت). این سند ساختار را توصیف می‌کند؛ بازسازی یا جابه‌جایی فایل‌ها در محدودهٔ کار ایجنت نیست.

## نقشهٔ پوشه‌ها

| پوشه/مسیر | نقش |
|---|---|
| ریشهٔ مخزن | کد اپ WPF: `MainWindow.xaml(.cs)`، `SettingsWindow.xaml(.cs)`، `App.xaml(.cs)`، `NotionClient.cs`، `Models.cs`، `Localization.cs`، `TimerMath.cs`، `AppDataLocations.cs`، `NotionPomodoro.csproj`، `README.fa.md` |
| `Application/` | Use-caseها و انتزاع‌ها (`Abstractions/`، `UseCases/Sync/`، `UseCases/Workspace/`) |
| `Domain/` | منطق خالص دامنه (`Domain/Timer/MonotonicCountdown.cs`)؛ به هیچ بخش دیگر مخزن وابسته نیست |
| `Infrastructure/` | پیاده‌سازی انتزاع‌ها: `Storage/` (DPAPI، تنظیمات، صف آفلاین)، `Notion/` (Provisioner و schema definition)، `OAuth/` (`OAuthDesktopClient.cs`) |
| `Presentation/` | ViewModel و ناوبری (`ViewModels/WorkspacePageViewModel.cs`، `Navigation/`) |
| `src/Design/` | سیستم طراحی: `Tokens/` (شش فایل توکن)، `Themes/` (Theme.Light، Theme.Dark)، `Components/` (الان ۵ فایل: Alerts، Badges، Buttons، Cards، Inputs)، `ThemeService.cs`، `MotionService.cs` |
| `tests/NotionPomodoro.Tests/` | تست‌های xUnit (Design، Provisioning، Timer، Infrastructure، UseCases، Storage، Offline، OAuth، Notion، Localization) |
| `tests/NotionPomodoro.ContractTests/` | بررسی‌های قراردادی به‌صورت کنسول |
| `tests/NotionPomodoro.UiTests/` | تست‌های FlaUI روی EXE منتشرشده با `NOTIONPOMODORO_DATA_DIR` |
| `backend/notion-pomodoro-oauth-worker/` | Worker کلادفلر (TypeScript، D1، jose): `src/`، `tests/`، `migrations/` |
| `schema/` | `notion-schema.v1.json` (پیش‌نویس). پوشهٔ `schema/source/` وجود ندارد — خروجی صادرهٔ مالک هنوز آپلود نشده |
| `docs/design/` | اسناد سیستم طراحی (`DESIGN_SYSTEM_FA.md`، `BRAND.md`، `COMPONENTS_FA.md`، `ACCESSIBILITY_FA.md`، `DECISIONS_UI_FA.md`، `tokens.json`) |
| `docs/schema/` | `ASSUMPTIONS.md`، `DECISIONS.md` |
| `docs/agent/` | اسناد کاری ایجنت (این پوشه) |
| `PROJECT_HANDOFF/` | مرجع حقیقت محصول: ۲۸ سند + `adr/` (ADR-001 تا ADR-006) + `contracts/OAUTH_BACKEND_API_V1_DRAFT.md` |
| `installer/` | `NotionPomodoro.iss` (این‌نو Inno Setup 6) |
| `scripts/` | `build-release.ps1`، `installer-smoke.ps1`، `verify.ps1`، `setup-hooks.ps1`، `hooks/guard.ps1` |
| `.agents/` | `rules.json` + قوانین محدوده‌ای + قالب‌های spec/evidence/review |
| `.githooks/`, `.claude/`, `.github/workflows/` | هوک pre-commit، تنظیمات هوک ابزاری، CI |
| `specs/` | `active/` و `archive/` برای specها |
| `Assets/` | فایل‌های تصویری اپ |

فایل‌های اسکریپت کاربر در ریشه: `TaskTimer.ps1` و `Start-TaskTimer.cmd` (ابزار شخصی مالک، جزو کد اپ نیست).

## جهت وابستگی و قواعد لایه‌ها

`Presentation ← Application ← Domain` و `Infrastructure` انتزاع‌های `Application` را پیاده می‌کند. `Domain` به هیچ چیز در این مخزن وابسته نیست. منطق کسب‌وکار و تایمر در `Domain/` و `Application/` زندگی می‌کند؛ UI فقط نتیجه را رندر می‌کند. تست معماری `tests/NotionPomodoro.Tests/Architecture/DependencyDirectionTests.cs` این جهت را با اسکن متنی usingها چک می‌کند.

## قراردادهای نام‌گذاری جاری (از AGENTS.md)

- C#: PascalCase برای انواع و اعضا، `_camelCase` برای فیلدهای خصوصی، یک نوع عمومی در هر فایل، فایل‌های سورس زیر ۳۰۰ خط (تست‌ها مستثنا).
- XAML: `x:Name` و AutomationId در PascalCase؛ کلیدهای منبع نقطه‌دار مثل `Brush.Action.Primary`.
- هر کلید بومی‌سازی در هر دو زبان fa و en وجود دارد.
- نام تست: `Method_Condition_Expected` یا جملهٔ ساده؛ فایل تست: `<Subject>Tests.cs`.
- اسناد فارسی در `PROJECT_HANDOFF/` و `docs/`؛ کد، شناسه‌ها، دستورها و پیام کامیت انگلیسی.
- فرم کامیت: `type: summary`.
- فایل‌های سورس LF؛ اسکریپت‌های PowerShell با CRLF (`.gitattributes`).

## قراردادهای هدف که هنوز اعمال نشده‌اند (گزارش می‌شود؛ در این کار اصلاح نمی‌شوند)

خروجی یافتن فایل‌های سورس بالای ۳۰۰ خط (دستور: `git ls-files '*.cs' | grep -v -E '^(tests|backend)/' | xargs wc -l | sort -rn`):

| فایل | خطوط |
|---|---|
| `MainWindow.xaml.cs` | ۱۴۳۶ |
| `Infrastructure/Notion/NotionWorkspaceProvisioner.cs` | ۷۴۳ |
| `Infrastructure/OAuth/OAuthDesktopClient.cs` | ۶۶۹ |
| `NotionClient.cs` | ۵۵۷ |
| `SettingsWindow.xaml.cs` | ۳۴۳ |

موارد انحراف دیگر:

1. پنج فایل بالا از سقف ۳۰۰ خط عبور می‌کنند؛ شکستن آن‌ها کار بازسازی است و به تصمیم مالک نیاز دارد.
2. مقدار زیادی منطق در code-behind (`MainWindow.xaml.cs` با ۱۴۳۶ خط) است؛ قاعدهٔ هدف می‌گوید منطق در `Domain/` و `Application/` باشد.
3. `schema/source/` وجود ندارد؛ در نقشهٔ کار AGENTS.md آمده ولی خروجی مالک هنوز آپلود نشده (`STALE_REF: schema/source/notion-export-current.md`).
4. کامپوننت‌های باقی‌ماندهٔ سیستم طراحی (Dialog، ProgressRing، SessionRow، TaskRow، FilterChip، EmptyState، NavItem، SearchBox، ConnectionStatus) هنوز در `src/Design/Components/` ساخته نشده‌اند و صفحه‌های غیر از Settings بازطراحی نشده‌اند.
5. رنگ‌های هاردکد خارج از توکن: تست اسکن Tier 3/واحد موجود وضعیت فعلی را کنترل می‌کند؛ هر موردی که تست‌ها گزارش دهند در گزارش کار بعدی می‌آید.
