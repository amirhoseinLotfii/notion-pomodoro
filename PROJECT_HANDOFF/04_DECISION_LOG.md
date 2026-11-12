# Decision Log

## وضعیت‌ها

Confirmed = انتخاب صریح کاربر. Proposed = توصیهٔ Codex بدون تأیید. Rejected = صریحاً رد شده. Superseded = تصمیم قدیمی با تصمیم جدیدتر جایگزین شده. Unknown = از تاریخچهٔ در دسترس قابل‌تعیین نیست.

## تصمیم‌های تأییدشده

### D-01 — حفظ پلتفرم Windows
انتخاب: ادامه با WPF/XAML، C#، .NET 10؛ بازنویسی یا migration نه.
گزینهٔ ردشده: تغییر Stack.
وضعیت: Confirmed.

### D-02 — اپ جامع‌تر از تایمر
انتخاب: تایمر یک ماژول از برنامهٔ desktop بزرگ‌تر باشد.
MVP modules: Today، Tasks، Timer، History، Notion Setup/Connection، Settings.
Goals/Reports بعداً در UI.
وضعیت: Confirmed.

### D-03 — Design System
انتخاب: آرام و متمرکز، کنترل‌های native per platform، English default و Persian RTL، تم روشن/تاریک، collapsible sidebar.
تم پیش‌فرض: follow OS، دستی قابل تغییر.
Motion: subtle/purposeful و احترام به reduced motion.
وضعیت: Confirmed.

### D-04 — ورود کاربر
انتخاب: Google login برای هویت اپ و Notion OAuth مستقل برای workspace permission.
وضعیت: Confirmed.

### D-05 — معماری OAuth/backend
انتخاب: backend حداقلی برای Google validation و OAuth code exchange؛ Notion API calls مستقیم از client؛ token امن روی device.
وضعیت: Confirmed در سطح جهت معماری؛ hosting/endpoints باز هستند.

### D-06 — اتصال Notion هر کاربر
انتخاب: هر Google account یک workspace Notion در MVP؛ قابل disconnect/replace.
وضعیت: Confirmed.

### D-07 — منبع schema
انتخاب: ساختار فعلی Notion یک‌بار فقط‌خواندنی بررسی شود؛ فقط schema و relationها، بدون row/data copy.
وضعیت: Confirmed.
نتیجهٔ audit: 29 source, 82 views. ردیف‌ها query/copy نشدند.

### D-08 — حجم schema provisioning
انتخاب نهایی: هر 29 منبع داده و هر 82 نما برای کاربر ساخته شوند، بدون داده.
گزینه‌های محدودتر/فقط Pomodoro core بررسی و پس از اطلاع از 29/82 رد شدند.
وضعیت: Confirmed.

### D-09 — Location
تصمیم قدیمی: کاربر صفحهٔ مجاز والد را انتخاب کند.
تصمیم جدیدتر و معتبر: پس از Notion OAuth، ساخت خودکار در بخش Private؛ انتخاب parent page داخل برنامه لازم نیست.
وضعیت تصمیم قدیمی: Superseded. تصمیم جدید: Confirmed.

### D-10 — تأیید ساخت
تصمیم قدیمی: در صورت نبود DB، از کاربر بپرسد آیا بسازد.
تصمیم جدیدتر: بعد از OAuth ساخت کامل خودکار باشد و برای هر دیتابیس/فیلد تأیید نخواهد.
وضعیت تصمیم قدیمی: Superseded. تصمیم جدید: Confirmed.

### D-11 — Reuse existing structure
انتخاب: فقط ساختار قبلاً ایجادشده توسط خود اپ با stored IDs و validation معتبر reuse شود؛ دیتابیس غیرمتعلق به اپ با اسم مشابه پذیرفته نشود.
وضعیت: Confirmed.

### D-12 — Migration
انتخاب: auto-additive, non-destructive. چیزی حذف/rename نشود و سفارشی‌سازی/دادهٔ کاربر حفظ شود.
وضعیت: Confirmed.

### D-13 — Test/Live conflict
تصمیم قدیمی: در اپ فقط دادهٔ واقعی، بدون Test mode.
تصمیم جدیدتر بعد از بررسی schema کامل: در Notion، Test/QA properties و views عیناً حفظ شوند؛ اپ UI تست نداشته باشد و فقط Live بنویسد.
وضعیت: Confirmed. تعارض فقط در ظاهر دادهٔ schema باقی است و با Live-only app behavior حل شده است.

### D-14 — Progress
انتخاب: setup screen مرحله و شمارنده نشان دهد، هر بخش را بررسی کند و پس از خطای موقت از همان مرحله ادامه دهد.
وضعیت: Confirmed.

### D-15 — Windows product distribution
تصمیم قدیمی/گزینهٔ portable-only رد شد؛ Windows باید installer واقعی داشته باشد.
Update: برنامه اطلاع بدهد و پیش از نصب اجازه بگیرد.
وضعیت: Confirmed.

### D-16 — Android distribution/framework
اولین توزیع بعدی APK مستقیم است؛ Framework بعد از Windows انتخاب شود.
وضعیت: Confirmed/Deferred.

### D-17 — Today/tasks
Today = incomplete tasks due today + incomplete undated. Focus می‌تواند بدون task باشد.
وضعیت: Confirmed.

### D-18 — Session model
هر Focus و Break جداگانه در Notion ثبت شود. Break task relation قبلی را به ارث ببرد. بدون task، relation خالی.
وضعیت: Confirmed.

### D-19 — Interrupted session
ناتمام با مدت واقعی و status جدا ثبت شود، complete cycle شمرده نشود. بعد از رد resume، task picker باز شود و timer تازه پس از انتخاب task شروع شود.
وضعیت: Confirmed.

### D-20 — Timer durations/sounds
Focus 25m، Break 5m، long break after 4؛ configurable. 6–7 short sounds, mute/system volume, different default sounds.
وضعیت: Confirmed.

### D-21 — Close/recovery
خروج کامل در صورت active timer هشدار دارد. با تأیید، آخرین remaining ذخیره شود، فرایند بسته شود و timer هنگام بسته‌بودن جلو نرود. Reopen پرسش resume.
وضعیت: Confirmed.

### D-22 — Minimize/Sleep
Minimize: timer ادامه یابد و app در tray/background فعال بماند. Sleep: مانند pause/close، حفظ remaining و پرسش پس از wake.
وضعیت: Confirmed.

### D-23 — Offline/device sync
Offline پس از setup: encrypted task cache، timer محلی، queue سوابق و sync پس از reconnect. قبل از setup: برنامه قفل. Timer/settings بین دستگاه‌ها sync نشوند؛ تاریخچه از Notion مشترک باشد.
وضعیت: Confirmed.

### D-24 — تأیید پایان هر فاز
انتخاب: با پایان Focus، برای شروع Break از کاربر تأیید گرفته شود؛ با پایان Break نیز شروع Focus بعدی خودکار نباشد و تأیید بخواهد.
گزینهٔ خودکار/بدون وقفه در چرخه انتخاب نشد.
وضعیت: Confirmed.

### D-25 — تمام‌صفحهٔ شمارش معکوس
انتخاب: کاربر بتواند حالت تمام‌صفحه را فعال کند؛ در آن حالت فقط عدد countdown دیده شود. خروج با Escape یا کلیک ممکن باشد. اگر زمان در این حالت تمام شد، ۰۰:۰۰ و صدا/اعلان نمایش داده شود و prompt انتقال فاز پس از خروج از fullscreen بیاید.
وضعیت: Confirmed.

## گزینه‌های ردشده یا superseded

- اتصال برنامه به دیتابیس شخصی توسعه‌دهنده یا انتقال دادهٔ موجود کاربر: رد.
- اتصال خودکار به DB نامرتبط فقط به خاطر اسم مشابه: رد.
- انتقال ردیف‌های دادهٔ schema مرجع: رد.
- حذف Test/QA schema با وجود انتخاب full exact template: رد؛ schema می‌ماند اما app Live-only است.
- Test mode در UI برنامه: رد.
- درخواست تأیید دستی برای هر بخش از ساخت schema: رد؛ ساخت بعد از OAuth خودکار است.
- انتخاب parent page در اپ: تصمیم قدیمی و superseded.
- timer wall-clock در زمان بسته‌بودن برنامه/Sleep: رد؛ remaining ذخیره و pause.
- sync active timer/settings بین deviceها: رد برای نسخه/معماری جاری.
- portable EXE تنها: رد؛ installer لازم است.
- انتخاب Android framework در این مرحله: deferred، نه رد دائمی.
- interactive cards: کاربر نتوانست ببیند؛ پرسش‌های بعدی باید به‌شکل plain, visible Persian options باشند.


