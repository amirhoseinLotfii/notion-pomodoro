# اعتبارسنجی و خودارزیابی (VALIDATION_FA)

## چهار Tier و این که هر کدام چه چیزی را اجرا می‌کند

همه از طریق `scripts/verify.ps1` اجرا می‌شوند: `powershell -NoProfile -File scripts/verify.ps1 -Tier <N>`

| Tier | چه چیزی اجرا می‌شود | چه زمانی | ملاک تمام‌بودن |
|---|---|---|---|
| 0 | همیشه اجرا می‌شود: اسکن secret با `git grep` و بررسی ورودی‌های `.gitignore` | هر اجرا | کد خروج 0 |
| 1 | Tier 0 + تست Worker (`npm test`)، typecheck Worker، build اپ و هر سه پروژهٔ تست | بعد از هر تغییر | کد خروج 0 |
| 2 | Tier 1 + تست‌های واحد (بدون قرمزهای موردانتظار)، تست‌های قرارداد، و چهار تست `ProvisionerTargetSchemaTests` به‌عنوان EXPECTED_RED | قبل از هر کامیت کد/تست | کد خروج 0 |
| 3 | Tier 2 + publish EXE، تست‌های FlaUI رابط کاربری، build-release و installer-smoke | فقط انتشار؛ دسکتاپ باز و مالک حاضر | کد خروج 0 |

هر اجرا گزارشی زیر `artifacts/evidence/verify-tier<N>-<زمان>.md` می‌نویسد و فایل‌های trx زیر `artifacts/trx/` ذخیره می‌شوند. «تمام» یعنی فقط کد خروج 0؛ آخرین خط خروجی ملاک نیست.

## قاعدهٔ Expected Failure برای چهار تست هدف

چهار تست `ProvisionerTargetSchemaTests` عمداً قرمزند تا وقتی `schema/source/notion-export-current.md` در مخزن قرار گیرد (الان حتی پوشهٔ `schema/source/` هم وجود ندارد). در Tier 2 این چهار تست با فیلتر جداگانه و پرچم `-ExpectRed` اجرا می‌شوند: اگر قرمز باشند `EXPECTED_RED` ثبت می‌شود و شکست حساب نمی‌شود؛ اگر سبز شوند `INFO_NOW_GREEN` می‌شود — یعنی اسکیمای صادرشده آمده و باید بازبینی شود. انتظارات این تست‌ها را تغییر ندهید.

## شمارش تست از فایل trx

تعداد تست‌ها فقط از فایل trx خوانده می‌شود، نه از سورس. دستور تأییدشده (روی `artifacts/trx/unit.trx` نتیجهٔ Tier 2):

```powershell
[xml]$t = Get-Content -LiteralPath artifacts/trx/unit.trx
$t.TestRun.ResultSummary.Counters | Select-Object total, executed, passed, failed
```

خروجی چهار عدد می‌دهد: total، executed، passed، failed. «skipped» در همین schema به‌صورت total منهای executed دیده می‌شود. برای فایل‌های trx دیگر همان مسیر را عوض کنید (مثلاً `artifacts/trx/uismoke.trx`).

## چک‌لیست خودارزیابی قبل از گزارش (هر مورد: بله/خیر + شاهد)

1. محدودهٔ درخواست رعایت شده است؟ (diff فقط کار خواسته‌شده را دارد)
2. تستی حذف، skip یا تضعیف نشده است؟ (`git diff` روی پوشهٔ tests خالی از این موارد)
3. برای هر تغییر رفتار، تست قرمز قبل از اصلاح دیده شده است؟ (پیام خطای ثبت‌شده)
4. هیچ رنگ/سایز/فاصلهٔ هاردکد خارج از `src/Design/Tokens` اضافه نشده؟
5. هیچ انتخابگر UI بر اساس متن بومی‌سازی‌شده نوشته نشده؟ (فقط AutomationId تأییدشده در XAML)
6. هیچ secret یا شناسهٔ شخصی در diff نیست؟ (خروجی اسکن Tier 0)
7. هش‌های پروفایل واقعی پس از تست‌های UI تغییری نکرده‌اند؟ (مقایسهٔ SHA256 قبل/بعد)
8. هیچ فایل آزمایشی یا لاگی در مخزن باقی نمانده؟ (`git status --short` خالی)
9. فایل شواهد زیر `artifacts/evidence/` ارجاع شده است؟

## معنای برچسب‌های وضعیت + مثال درست و نادرست

| برچسب | معنا |
|---|---|
| Implemented & Verified | در همین نشست روی ویندوز اجرا شده، با دستور و نتیجهٔ نشان‌داده‌شده |
| Partially Verified | اجرا شده ولی بخشی از ادعا بررسی نشده؛ همان بخش نام ببرید |
| Implemented Not Verified | کد و تست موجودند ولی در این نشست اجرا نشده‌اند |
| Expected Failure | تست عمداً قرمز، با دلیل |
| Blocked | نمی‌توان ادامه داد؛ علت دقیق ذکر می‌شود |
| Simulated | نتیجه تحت شرایط شبیه‌سازی‌شده مثل text scaling؛ هرگز به‌جای DPI واقعی گزارش نمی‌شود |
| Planned | شروع نشده |

- **درست:** «تست‌های UI: Implemented & Verified — `dotnet test …UiTests`، کد خروج 0، 12/12 از trx.»
- **نادرست:** «تست‌های UI PASS» بدون کد خروج، یا «DPI در ۱۲۵٪ تأیید شد» وقتی فقط شبیه‌سازی text scaling اجرا شده (درست: Simulated).
- **نادرست:** «Implemented & Verified» برای کاری که فقط کد نوشته شده و اجرا نشده (درست: Implemented Not Verified).
