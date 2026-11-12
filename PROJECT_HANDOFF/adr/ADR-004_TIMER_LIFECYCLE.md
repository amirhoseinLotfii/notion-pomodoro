# ADR-004 — چرخهٔ عمر تایمر

- وضعیت: **close/recovery prompt پیاده‌سازی شد؛ interrupted sync و Sleep هنوز باز هستند**
- نیازمندی‌ها: REQ-SESSION-001..002، REQ-TIMER-001..003، REQ-LIFE-001..003
- تصمیم مرجع: D-18..D-25

## زمینه

تایمر باید بین Focus/Break prompt داشته باشد؛ close کامل زمان را متوقف و حفظ می‌کند؛ reopen تصمیم کاربر را می‌پرسد؛ Minimize timer را ادامه می‌دهد؛ Windows Sleep timer را متوقف می‌کند. Session ناتمام با مدت فعال واقعی interrupted است.

## ماشین حالت پیشنهادی

- idle
- focus-running / break-running
- awaiting-phase-confirmation
- paused-for-close
- paused-for-sleep
- awaiting-recovery-decision
- interrupted-pending-sync
- completed-pending-sync
- sync-confirmed
- sync-reconciliation-required

Transitionهای اصلی:
- idle + Start Focus → Focus Running (Task اختیاری).
- focus complete → session complete → prompt آغاز Break/Long Break.
- Break complete → prompt آغاز Focus بعدی.
- stop/skip/close decline → interrupted با active duration.
- close confirm → save remaining + pause + exit؛ reopen prompt تصمیم resume.
- Sleep → pause/checkpoint؛ wake → recovery prompt.
- minimize → timer بی‌تغییر ادامه دارد.

این مدل دقیقاً stateهای domain/API را تعریف نمی‌کند تا schema Status و queue contract روشن شود.

## زمان‌سنجی

**پیشنهاد:** شمارش معکوس در اجرای زنده از monotonic clock مثل Stopwatch محاسبه شود تا جهش ساعت سیستم duration فعال را عوض نکند. Timestampهای Started/Ended با UTC یا timezone روشن ذخیره شوند. با Sleep/exit زمان باقی‌مانده serialize و timer متوقف شود؛ پس از wake/reopen، مدت خاموشی به زمان فعال اضافه نشود.

### close و crash
- close فعال ابتدا هشدار می‌دهد؛ Cancel چیزی را تغییر نمی‌دهد.
- Confirm remaining + session identity + phase را atomic checkpoint می‌کند، سپس process را می‌بندد.
- reopen همیشه prompt می‌دهد؛ resume همان Session/Allocation را ادامه می‌دهد.
- decline: duration فعال واقعی بسته و interrupted می‌شود; Task picker؛ Focus تازه پس از انتخاب Task.
- process crash ناگهانی: state قبلی reconcile می‌شود؛ کاربر از وضعیت recovery مطلع می‌شود. Resume خودکار بدون prompt ممنوع است.

### minimize و Sleep
- tray minimize برابر exit نیست؛ timer ادامه دارد.
- Sleep/Wake event مسیر pause/recovery را اجرا می‌کند.
- Hibernate و shutdown/restart باید مانند recovery ایمن رفتار کنند؛ رفتار واقعی باید روی نسخه‌های پشتیبانی‌شده Windows آزمایش شود.

## پیامدها

- timer state محلی است و sync نمی‌شود.
- فیلد Started تا پایان wall time به‌تنهایی برای duration معتبر نیست؛ paused duration باید از active duration جدا شود.
- Session Status enum باید Interrupted یا حالت معادلِ رسماً نگاشت‌شده داشته باشد؛ اگر schema مقدار را قبول نکند، migration مسدود است.
- پایان Focus یا Break تضمین نمی‌کند کاربر فاز بعدی را شروع کند؛ prompt خودش یک state پایدار است.
- Fullscreen فقط countdown digits را نمایش می‌دهد؛ focus و خروج keyboard به‌درستی برمی‌گردد.

## شاهد baseline و اجرای فعلی

در baseline، `MainWindow.OnClosing` بدون پرسش تایمر را pause و ذخیره می‌کرد و restore می‌توانست timer را خودکار از سر بگیرد. اکنون بستن با تایمر در حال اجرا تأیید می‌خواهد؛ Cancel اجرای تایمر را نگه می‌دارد، و تأیید پس از checkpoint محافظت‌شده اجازهٔ خروج می‌دهد. اگر ذخیره‌سازی شکست بخورد، بستن لغو و شمارش از زمان باقی‌مانده از سر گرفته می‌شود. اگر عملیات Notion/storage دیگری در جریان باشد، بستن تا پایان آن لغو می‌شود. در اجرای فعلی startup دیگر خودکار resume نمی‌کند و پیش از resume از کاربر تصمیم می‌گیرد. رفتار Sleep/Wake هنوز پیاده و در Windows اعتبارسنجی نشده است.

اکنون در startup تمام timer stateهای فعال ابتدا با استفاده از `EndAt` به remaining seconds تبدیل، pause و امن ذخیره می‌شوند؛ برنامه دیگر timer را خودکار resume نمی‌کند. کاربر برای resume تصمیم می‌گیرد؛ انتخاب No state را محلی paused نگه می‌دارد. چون قرارداد Status فعلی هنوز `Interrupted` را اثبات/تأیید نکرده، انتخاب No فعلاً به‌طور خودکار Session را در Notion interrupted نمی‌کند و باید این اتصال پس از بستن blocker schema انجام شود. timer منقضی‌شده در زمان خاموشی با remaining صفر، paused نشان داده می‌شود.

