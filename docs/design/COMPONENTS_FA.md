# اجزای کتابخانهٔ طراحی (فارسی)

وضعیت: پایه‌گذاری‌شده — سبک‌های توکن‌محور در `src/Design/Components`
در ادامهٔ کار (وظیفهٔ ۴) تکمیل می‌شوند. این سند با پیشرفت کار به‌روز
می‌شود.

## قواعد همهٔ اجزا

- هر جزء فقط از کلیدهای معنایی (`Brush.*`، `Space*`، `Radius*`،
  `Typography.*`) استفاده می‌کند؛ هیچ هگز مستقیمی مجاز نیست.
- حالت‌ها برای هر جزءِ تعاملی: default، hover، pressed، focus، disabled
  و در صورت لزوم error.
- حلقهٔ فوکوس ۲ پیکسل با `Brush.Focus.Ring` است و هیچ سبکی آن را حذف
  نمی‌کند.
- هر جزء تعاملی `AutomationProperties.Name` بومی‌شده دارد؛ دکمه‌های
  فقط-آیکون الزاماً.
- حداقل ارتفاع هدف تعاملی ۳۶ پیکسل (`Space.Target.MinHeight`).

## فورک قالب‌ها

بستهٔ WPF-UI اضافه نشد: نسخهٔ ۴٫۳٫۰ (آخرین نسخه) فقط برای
net8.0-windows و net9.0-windows بسته‌بندی شده و نسخه‌ای با هدف
net10.0-windows وجود ندارد. طبق قاعدهٔ مخزن، بسته‌ای که هدف آن net10
نیست اضافه نمی‌شود. هیچ قالب شخص ثالثی فورک نشده؛ اجزا با سبک‌های
ResourceDictionary روی WPF خالص ساخته می‌شوند.

## اجزای ساخته‌شده (src/Design/Components)

- Buttons.xaml — Style.Button.Primary/Secondary/Subtle/Danger،
  Style.IconButton؛ همه با حالت‌های hover/pressed/focus/disabled و
  حداقل ارتفاع ۳۶ پیکسل.
- Inputs.xaml — Style.TextInput، Style.Toggle.
- Cards.xaml — Style.Card، Style.SectionHeader.
- Badges.xaml — Style.Badge.Interrupted/Completed/Running/Verified/Warning
  (Interrupted با رنگ‌های Warning).
- Alerts.xaml — Style.Alert.Info/Success/Warning/Error.

آزمون‌ها: ComponentLibraryTests (وجود کلیدها، حفظ حلقهٔ فوکوس، حداقل
ارتفاع) و NoHexLiteralsTests (نبود هگز). آزمون‌های رفتاری FlaUI برای
این اجزا همراه کار صفحه‌ها (وظیفهٔ ۵) افزوده می‌شود و هنوز نوشته
نشده است.

## اجزای باقی‌مانده

Dialog، ProgressRing، SessionRow، TaskRow، FilterChip، EmptyState،
NavItem، SearchBox، ConnectionStatus — هنوز ساخته نشده‌اند.
