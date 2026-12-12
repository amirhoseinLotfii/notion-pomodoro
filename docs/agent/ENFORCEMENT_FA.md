# لایه‌های اجرای قواعد (ENFORCEMENT_FA)

چهار لایه از قواعد AGENTS.md را محافظت می‌کنند. هیچ لایهٔ محلی نمی‌تواند دور زدن عمدی را کامل جلوگیری کند؛ CI و بازبینی مالک آخرین سنگرها هستند.

| لایه | چیست | چه کسی اجرا می‌کند | دورزدن | تأییدشده در این مخزن |
|---|---|---|---|---|
| AGENTS.md + قوانین `.agents/rules.json` | خط‌مشی و قوانین محدوده‌ای؛ توسط ایجنت خوانده می‌شود | خود ایجنت (advisory) | اگر ایجنت نخواند یا نادیده بگیرد | بله — این فایل‌ها در همین نشست ساخته/خوانده شدند؛ قواعد به‌عنوان ورودی مدل عمل می‌کنند |
| هوک ابزاری `.claude/settings.json` → `scripts/hooks/guard.ps1` | قبل از هر فراخوانی ابزار (Bash/PowerShell/Write/Edit) JSON را می‌گیرد؛ کد خروج 2 ابزار را بلاک می‌کند | فقط ایجنت‌هایی که هوک PreToolUse را پشتیبانی می‌کنند | اگر runtime پشتیبانی نکند | در این نشست، خود اسکریپت با ورودی نمونه تست شد (کدهای 0 و 2). اجرای خودکار توسط runtime همین ایجنت: **Not Verified** — راه مستقیمی برای مشاهدهٔ فراخوانی هوک توسط runtime وجود ندارد؛ رفتار runtime خود را نمی‌توان از داخل نشست مشاهده کرد |
| `.githooks/pre-commit` بعد از `scripts/setup-hooks.ps1` | فایل‌های secret مرحله‌شده و رشته‌های شبیه secret را در diff مرحله‌شده بلاک می‌کند | git (core.hooksPath=.githooks) | `git commit --no-verify` | بله — `setup-hooks.ps1` اجرا شد و `core.hooksPath` روی `.githooks` ثبت شد؛ بلاک شدن کامیت فایل `.env` مرحله‌شده در همین نشست با کد خروج غیرصفر دیده شد |
| `.github/workflows/verify.yml` | Tier 2 روی `windows-latest` برای push به `vibe/**` و PRها | GitHub Actions — مرجع نهایی | فقط با تغییر workflow یا حذف CI | جزئیات workflow بله (فایل ساخته شد). اجرای CI در این نشست فقط به‌صورت pending مشاهده شد؛ نتیجهٔ نهایی باید در GitHub تأیید شود |

## حد صادقانهٔ این لایه‌ها

هیچ لایهٔ محلی در برابر دور زدن عمدی مقاوم نیست: `--no-verify` هوک git را رد می‌کند، ویرایش `.claude/settings.json` هوک ابزاری را حذف می‌کند، و push مستقیم CI را نادیده می‌گیرد (تا وقتی قواعد حفاظت شاخه روی GitHub فعال شود — این تصمیم مالک است). به همین دلیل CI مرجع است و بازبینی مالک آخرین سنگر.

## چطور هر لایه را تست کنیم و بعد پاک کنیم

1. **guard.ps1** — در پوشهٔ موقت یا مستقیم در پوسته:
   ```powershell
   $j = '{"tool_input":{"command":"git commit --no-verify"}}'
   $j | powershell -NoProfile -ExecutionPolicy Bypass -File scripts/hooks/guard.ps1; echo $LASTEXITCODE
   ```
   انتظار: 2 برای `--no-verify`، `git push origin main`، مسیر فایل `.env`؛ 0 برای دستور بی‌خطر مثل `git status`. چیزی روی دیسک نوشته نمی‌شود؛ پاکسازی لازم ندارد. برای حالت محتوای secret، رشتهٔ الگو را در همان متغیر از قطعات بسازید و هرگز در فایل ننویسید.
2. **pre-commit** —
   ```powershell
   powershell -NoProfile -File scripts/setup-hooks.ps1
   New-Item .env | Out-Null; git add .env
   git commit -m "test: hook check"   # باید بلاک شود و کد خروج غیرصفر بدهد
   git reset; Remove-Item .env        # پاکسازی؛ سپس git status باید خالی باشد
   ```
   هرگز از `--no-verify` استفاده نکنید.
3. **verify.ps1** —
   ```powershell
   powershell -NoProfile -File scripts/verify.ps1 -Tier 1
   powershell -NoProfile -File scripts/verify.ps1 -Tier 2
   ```
   کد خروج و مسیر گزارش را ثبت کنید. خروجی‌ها زیر `artifacts/` هستند که git-ignored است.
4. **CI** — بعد از push، وضعیت workflow در GitHub چک می‌شود؛ ایجنت می‌تواند فقط pending را گزارش کند و نتیجهٔ نهایی را به مالک واگذار کند.
