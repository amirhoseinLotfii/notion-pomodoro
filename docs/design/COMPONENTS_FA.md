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

تا این لحظه هیچ قالب شخص ثالثی فورک نشده است؛ اجزا با سبک‌های
ResourceDictionary روی WPF خالص ساخته می‌شوند. بستهٔ WPF-UI هنوز اضافه
نشده (به docs/design/BRAND.md مراجعه کنید).

## اجزای برنامه‌ریزی‌شده

Button (Primary، Secondary، Subtle، Danger)، IconButton، TextInput،
SearchBox، Toggle، Card، NavItem، Badge (Interrupted، Completed، Running،
Verified، Warning)، Alert (Info، Success، Warning، Error)، Dialog،
ProgressRing، SessionRow، TaskRow، FilterChip، EmptyState، SectionHeader،
ConnectionStatus.
