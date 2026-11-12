# بررسی و نصب مهارت‌های آنلاین

تاریخ بررسی: 2026-11-12. هدف: آماده‌سازی مهارت‌های کم‌تعداد برای فازهای آیندهٔ C#/WPF، SDK/MSBuild و امنیت OAuth. نصب مهارت به معنی فعال‌شدن یا اجرای خودکار آن نیست.

## منابع بررسی‌شده

1. [openai/skills](https://github.com/openai/skills) — کاتالوگ رسمی Codex؛ فهرست curated هنگام بررسی ۳۹ مهارت داشت.
2. [dotnet/skills](https://github.com/dotnet/skills) — مجموعهٔ رسمی .NET/C# با مهارت‌های C#, SDK و MSBuild.
3. [microsoft/skills](https://github.com/microsoft/skills) — کاتالوگ گستردهٔ SDKها؛ بیشتر گزینه‌های مرتبطِ پیدا شده Azure/WinUI بودند و برای backend/runtime انتخاب‌نشده یا WPF فعلی مناسب نبودند.
4. [j4flmao/agent-skills WPF](https://github.com/j4flmao/agent-skills/tree/main/skills/desktop/wpf) — مهارت جامعه‌محور WPF را بررسی کردم؛ آن را نصب نکردم چون workflow آن به‌صورت پیش‌فرض MVVM/DI/EF یا ابزارهای معماری گسترده را به پروژه‌ای تحمیل می‌کند که هنوز دربارهٔ این انتخاب‌ها تصمیم نگرفته است. حفظ WPF تأیید شده؛ تحمیل یک pattern/package تأیید نشده است.

## مهارت‌های نصب‌شده

| مهارت | منبع | محل نصب | نقش پیشنهادی در این پروژه |
|---|---|---|---|
| csharp-expert | dotnet/skills، plugins/dotnet/skills/csharp-expert | C:/Users/Ziprin/.codex/skills/csharp-expert | مسیردهی کار C#/.NET به متخصص محدودتر؛ fallback برای تحلیل C# |
| setup-local-sdk | dotnet/skills، plugins/dotnet/skills/setup-local-sdk | C:/Users/Ziprin/.codex/skills/setup-local-sdk | راهنمای SDK محلیِ پروژه‌ای، فقط پس از رفع پیش‌نیاز و اجازهٔ محیط |
| msbuild | dotnet/skills، plugins/dotnet/skills/msbuild | C:/Users/Ziprin/.codex/skills/msbuild | بررسی .csproj/MSBuild، build/publish و packaging در فازهای مجاز |
| security-threat-model | openai/skills، skills/.curated/security-threat-model | C:/Users/Ziprin/.codex/skills/security-threat-model | فقط هنگام درخواست صریح threat model برای OAuth، token، cache، queue و trust boundary |

روش نصب: helper رسمی skill-installer با sparse checkout از GitHub؛ مقصد .codex/skills در پروفایل کاربر بود، نه repository. ابتدا helper و مسیر temp/cleanup آن خوانده شد؛ نصب‌کنندهٔ رسمی مهارت موجود را overwrite نمی‌کند و برای هر مهارت SKILL.md را اعتبارسنجی می‌کند. نصب چهار مورد موفق بود و فایل SKILL.md هر چهار مسیر وجود دارد؛ فهرست رسمی نیز برای هر چهار مورد installed=true برگرداند.

## وضعیت نصب با وضعیت فعال‌بودن فرق دارد

- نصب فایل‌ها در پروفایل کاربر تأیید شده است.
- مطابق راهنمای installer، مهارت‌ها برای turn بعد در دسترس قرار می‌گیرند؛ فعال‌شدن در turn فعلی/هر prompt جداگانه اثبات نشده است.
- مهارت security-threat-model فقط با درخواست صریح threat model باید فعال شود؛ در این مرحله از آن برای تولید threat report استفاده نشده است.
- setup-local-sdk فقط راهنمای مهارت را نصب کرد؛ هیچ .NET SDK، global.json، system setting یا packageی نصب/تغییر داده نشد.
- مهارت‌های پروژه که در Skill Routing و Drive بودند دوباره نصب/کپی نشدند. گزارش‌های قبلی دربارهٔ custom skillها اختلاف دارند؛ وضعیت نصب آن ۸ مهارت در محیط فعلی همچنان نامعلوم است.

## گزینه‌های عمداً نصب‌نشده

| گزینه | علت |
|---|---|
| winui-app از openai/skills | پروژه WPF است و تصمیم مهاجرت به WinUI وجود ندارد |
| aspnet-core | backend لازم است اما hosting/runtime هنوز انتخاب نشده؛ نصب skill نباید انتخاب .NET server را القا کند |
| notion-spec-to-implementation و مهارت‌های Notion متکی به MCP | برای plan/code نیاز ضروری نیستند و می‌توانند workflow کار در Notion را وارد کنند؛ هیچ task/page در Notion درخواست نشده است |
| desktop-wpf از j4flmao | جامعه‌محور و حجیم است؛ متن آن MVVM/DI/EF و گزینه‌هایی مانند Prism/MAUI را بیش از اندازه به‌عنوان راه‌حل عمومی جلو می‌آورد |
| template-discovery از dotnet/skills | برای ساخت template جدید است؛ پروژهٔ WPF موجود است و scaffold تازه نمی‌خواهیم |
| security-best-practices | در کنار security-threat-model برای کار فعلی تکراری است؛ اگر بعداً بررسی implementation-specific امنیتی لازم شد، جداگانه ارزیابی می‌شود |

## نحوهٔ استفاده در هر فاز

- قرارداد/معماری: مهارت‌های موجود architecture، architect-review و c4-component؛ در صورت درخواست صریح امنیت، security-threat-model.
- WPF/C#: csharp-expert برای routing؛ pattern و package از source فعلی و قرارداد محصول تعیین شوند.
- SDK: setup-local-sdk فقط بعد از بررسی .NET 10+ host و اجازهٔ نصب محلی؛ محیط فعلی SDK ندارد و این مهارت پیش‌نیاز host جدیدتر دارد.
- .csproj/build/publish: msbuild فقط برای مسئلهٔ واقعی MSBuild؛ برای test assertion یا برنامه‌ریزی عمومی فعال نشود.
- API/Notion: اسناد رسمی Notion و قرارداد محلی اولویت دارند؛ مهارت‌های Notion MCP برای write اجرا نمی‌شوند.
- QA: مهارت‌های موجود api-contract-testing و test-driven-development پس از اجازهٔ صریح تست؛ test اجرا نشده.
- UI/accessibility: مهارت‌های موجود design/accessibility و project routing، بدون WinUI stack.

