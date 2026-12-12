# سیستم طراحی Notion Pomodoro (فارسی)

تاریخ: ۲۰۲۵ — شاخهٔ vibe/full-completion

## ساختار پوشه‌ها

```
src/Design/
  Tokens/
    Color.Light.xaml   کلیدهای معنایی رنگ، تم روشن
    Color.Dark.xaml    همان کلیدها، تم تیره
    Typography.xaml    فونت، اندازه، وزن، ارتفاع خط
    Spacing.xaml       مقیاس ۴ نقطه‌ای + حداقل ارتفاع هدف ۳۶ پیکسل
    Radius.xaml        شعاع کنترل ۸، کارت ۱۲، نشان‌ها کاملاً گرد
    Motion.xaml        Fast ۱۲۰ms، Normal ۲۰۰ms، Slow ۲۸۰ms
  Themes/
    Theme.Light.xaml   ادغام Color.Light + فایل‌های مشترک
    Theme.Dark.xaml    ادغام Color.Dark + فایل‌های مشترک
  Components/          کتابخانهٔ اجزا (سبک‌های ResourceDictionary)
  ThemeService.cs      تعویض دیکشنری تم در زمان اجرا + رویداد ThemeChanged
  MotionService.cs     با خاموش بودن انیمیشن ویندوز، همهٔ مدت‌ها صفر می‌شوند
```

## قواعد

- نام همهٔ کلیدها نقشی است، نه رنگی (`Brush.Action.Primary`، نه `Brush.Blue`).
- هیچ جزئی مستقیماً به مقدار هگز ارجاع نمی‌دهد؛ فقط به کلیدهای معنایی.
  آزمون `NoHexLiteralsTests` این را برای همهٔ فایل‌های `src/` به‌جز
  `src/Design/Tokens` تضمین می‌کند.
- هر کلید رنگی در هر دو تم وجود دارد (آزمون `TokenParityTests`).
- فایل `docs/design/tokens.json` خروجی ماشینی توکن‌های رنگ است و آزمون
  `TokensJsonTests` تطابق آن با XAML را بررسی می‌کند.

## تم

- تم سیستم پیش‌فرض است؛ کاربر می‌تواند در تنظیمات (System، Light، Dark)
  آن را بازنویسی کند.
- `ThemeService` با متد `Apply()` دیکشنری تم ادغام‌شده را در زمان اجرا عوض
  می‌کند و رویداد `ThemeChanged` را صدا می‌زند؛ نیازی به راه‌اندازی دوباره
  برنامه نیست.
- تشخیص تم سیستم از طریق تنظیمات ویندوز (مقدار AppsUseLightTheme) انجام
  می‌شود و در سرویس تزریق می‌گردد.

## حرکت

- با خاموش بودن گزینهٔ «Show animations in Windows» همهٔ مدت‌ها صفر
  می‌شوند (`MotionService.GetDuration`).
- مدت‌ها توکن هستند و در XAML تعریف می‌شوند؛ سرویس فقط آن‌ها را می‌خواند.

## پوشش آزمون

| آزمون | چه چیزی را تضمین می‌کند |
|---|---|
| `TokenParityTests` | وجود و یکسانی کلیدها در دو تم، فایل‌های مشترک، ادغام تم‌ها |
| `NoHexLiteralsTests` | نبود مقدار هگز بیرون از Tokens |
| `ContrastTests` | نسبت کنتراست WCAG 2.1 با فرمول واقعی (۴٫۵ متن، ۳ رابط) |
| `TokensJsonTests` | تطابق tokens.json با XAML |
| `MotionTests` | مدت‌های حرکت و صفر شدن با reduced motion |
