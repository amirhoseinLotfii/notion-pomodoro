# Project Overview

## Product

نام محصول: Notion Pomodoro. هدف، تبدیل برنامهٔ Pomodoro فعلی Windows به یک برنامهٔ دسکتاپ جامع‌تر است که تایمر یکی از ماژول‌های آن باشد و با فضای کاری Notion هر کاربر کار کند.

## Product Vision

ارائهٔ تجربهٔ متمرکز و بومی برای مدیریت Today، تسک‌های Notion، Focus/Break، تاریخچهٔ جلسات و تنظیمات؛ حفظ ساختار و روابط Notion کاربر در فضای کاری مجزای خودش؛ پشتیبانی از انگلیسی و فارسی RTL؛ توسعهٔ Android در مرحلهٔ بعد بدون انتخاب زودهنگام Framework.

## Repository

- GitHub: https://github.com/amirhoseinLotfii/notion-pomodoro
- مسیر محلی مشاهده‌شده: /workspace/notion-pomodoro
- Branch مشاهده‌شده: main
- Commit مشاهده‌شده: d96890a — fix: align Notion token and task sync state
- Status هنگام بررسی: branch main هم‌راستا با origin/main؛ .agents/ و docs/ untracked بودند.
- PR، deployment و آخرین release در این بررسی مشخص نشدند.

## Actors

- کاربر نهایی که با Google وارد می‌شود و Notion خودش را با OAuth متصل می‌کند.
- برنامهٔ Windows که داده‌های Notion را می‌خواند و لاگ جلسه می‌نویسد.
- سرویس حداقلی مورد انتظار برای Google Sign-In verification و مبادلهٔ کد OAuth؛ جزئیات پیاده‌سازی آن هنوز انتخاب نشده.
- Android client آینده؛ Framework و lifecycle آن باز است.

## Current Product Facts from Repository Documentation

README ریشه، برنامه را یک اپ WPF مستقل معرفی می‌کند که English پیش‌فرض و فارسی RTL دارد، زمان Focus پیش‌فرض ۲۵ دقیقه است، توکن Internal Notion با DPAPI نگهداری می‌شود، خروجی فعلی portable EXE است، و حالت‌های Test/Live وجود دارند. README می‌گوید هر Focus و Break یک Session و یک Session Allocation می‌سازند. README همچنین در Live از به‌روزرسانی برخی فیلدهای Task Assignment و وضعیت Not Started به In Progress نام می‌برد.

اینها مستندات وضعیت فعلی هستند؛ در این handoff اجرای واقعی آن‌ها در کد یا آزمون مستقل تأیید نشده است.

## Future Target — Not Yet Implemented

- WPF/.NET 10 حفظ شود.
- Google login و Notion OAuth از هم جدا باشند.
- نصب‌کنندهٔ Windows واقعی جای تحویل صرفاً portable را بگیرد.
- رابط برنامه Test mode نداشته باشد و فقط Live بنویسد.
- برنامه ویژگی‌های تسک را تغییر ندهد.
- ساختار کامل ۲۹ منبع داده و ۸۲ نما برای کاربر خودکار، بدون ردیف داده، ساخته شود.
- Android بعد از Windows و بدون انتخاب Framework در حال حاضر.

## Scope

نسخهٔ اول: Today، Notion tasks، تایمر، تاریخچه، اتصال/راه‌اندازی Notion و تنظیمات. گزارش‌ها و اهداف در UI مرحلهٔ بعد هستند؛ با این حال کاربر ساخت کامل کل ساختار Notion فعلی را برای کاربران انتخاب کرده است.

Out of scope فعلی: تغییر Stack، حذف یا انتقال دادهٔ Notion، انتشار EXE/APK، push به GitHub، انتخاب Android framework، تغییر دیتابیس Live شخصی کاربر.


