# تصمیم طراحی: حذف رابط کاربری توکن داخلی نوشن

تاریخ: ۲۰۲۵ (شاخهٔ vibe/full-completion)

## تصمیم

رابط کاربری ورود دستی توکن داخلی نوشن (ntn_…) به‌کلی از پنجرهٔ تنظیمات حذف شد:

- کادر متنی «Internal Connection token» (TokenBox)
- دکمهٔ «Import from clipboard» (PasteTokenButton)
- متن راهنمای توکن (TokenHint) و کلیدهای بومی‌سازی مرتبط:
  settings.tokenlabel، settings.tokenname، settings.paste،
  settings.tokenhint و زیرکلیدهایش، settings.noclipboard،
  settings.tokenimported، settings.tokenerror، settings.tokenready

کاربر نهایی هرگز توکن داخلی را نمی‌بیند و تایپ نمی‌کند. احراز هویت فقط از
طریق جریان اتصال OAuth («Connect Google + Notion») انجام می‌شود.

## چرا مسیر ذخیرهٔ توکن محافظت‌شده حذف نشد

فیلد `ProtectedToken` در تنظیمات (ذخیره‌شده با DPAPI) همچنان لازم است، چون:

- جریان OAuth توکن دسترسی نوشن را پس از موفقیت در همان فیلد ذخیره می‌کند.
- `HasOAuthConnection` و `HasLocalConnection` و سرویس‌های Notion برای
  تشخیص وضعیت اتصال و فراخوانی API به همان فیلد تکیه می‌کنند.
- دکمه‌های «Revoke Notion + forget locally» و «Forget local connection»
  با همان مسیر پاک‌سازی (`ClearLocalConnection`) کار می‌کنند.

یعنی فقط مسیرِ ورودی از رابط کاربری (خواندن/نوشتن توکن از کادر متنی و
کلیپ‌بورد) حذف شد؛ مسیر ذخیره‌سازی غیر-UI دست‌نخورده ماند.

## محافظت

چهار آزمون از بازگشت این رابط جلوگیری می‌کنند:

- `NotionPomodoro.Tests.Design.NoInternalTokenUiTests` (۳ آزمون): اسکن
  منبع XAML، code-behind و کلیدهای بومی‌سازی.
- `NotionPomodoro.UiTests.NoInternalTokenUiTests` (۱ آزمون FlaUI): در
  پنجرهٔ واقعی تنظیمات هیچ عنصری با شناسهٔ TokenBox یا settings.paste و
  هیچ ورودی رمزی وجود ندارد.
