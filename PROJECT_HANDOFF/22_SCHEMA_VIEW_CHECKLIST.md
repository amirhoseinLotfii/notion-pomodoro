# چک‌لیست دقیق ۸۲ نمای Notion

منبع: Product Discovery/notion-schema-inventory.json، تولیدشده در 2026-11-11. این چک‌لیست فقط نام، نوع connector و شمار فیلتر/مرتب‌سازی را ثبت می‌کند؛ مقادیر واقعی config در منبع ورودی وجود نداشت و این جدول migration payload نیست.

جمع‌بندی: ۲۹ منبع داده، ۸۲ view: ۶۲ table، ۴ calendar، ۴ form_editor، ۱۰ chart و ۲ board. ۴۴ view دست‌کم یک filter و ۱۷ view دست‌کم یک sort دارند. هیچ row یا مقدار شخصی در این چک‌لیست نیست.

## فهرست

| منبع داده | نام view | نوع گزارش‌شده | filter_count | sort_count |
|---|---|---:|---:|---:|
| ⏱️ Sessions | Default view | table | 0 | 0 |
| ✍️ Math Attempts | Default view | table | 0 | 0 |
| 📝 Assessments | Default view | table | 0 | 0 |
| 🧠 Skills | Default view | table | 0 | 0 |
| Assessments | Default view | table | 0 | 0 |
| Assessments | Skill Reviews · Calendar | calendar | 2 | 0 |
| Assessments | QA · Invalid Assessment Score | table | 2 | 0 |
| Assessments | QA · Verified Assessments | table | 3 | 0 |
| Assessments | QA · Rejected Assessments | table | 3 | 0 |
| Assessments | QA · Dated Verified Mastery Evidence | table | 5 | 1 |
| Assessments | Reviews Today | table | 0 | 0 |
| Assessments | ❌ Needs fix | table | 3 | 1 |
| Assessments | Live only | table | 2 | 1 |
| Concepts | Default view | table | 0 | 0 |
| Daily Reports | Default view | table | 0 | 0 |
| Events | Default view | table | 0 | 0 |
| Events | QA · Invalid Event Target | table | 2 | 0 |
| Goals | Default view | table | 0 | 0 |
| Habit Log | Default view | table | 0 | 0 |
| Habits | Default view | table | 0 | 0 |
| Key Results | Default view | table | 0 | 0 |
| Math Attempts | Default view | table | 0 | 0 |
| Math Attempts | Quick Capture · Math Attempt | form_editor | 0 | 0 |
| Math Attempts | ❌ Needs fix | table | 3 | 1 |
| Math Attempts | Live only | table | 2 | 1 |
| Math Attempts | 📊 Frequent mistakes | chart | 3 | 0 |
| Math Exercises | Default view | table | 0 | 0 |
| Math Exercises | Quick Capture · Math Exercise | form_editor | 0 | 0 |
| Math Exercises | Live only | table | 2 | 1 |
| Mistake Types | Default view | table | 0 | 0 |
| Mistakes | Default view | table | 0 | 0 |
| My meetings | Table | table | 0 | 1 |
| Plans | Default view | table | 0 | 0 |
| Projects | Default view | table | 0 | 0 |
| Resources | Default view | table | 0 | 0 |
| Session Allocations | Default view | table | 0 | 0 |
| Session Allocations | Minutes by Project | chart | 0 | 0 |
| Session Allocations | Minutes by Kind | table | 0 | 0 |
| Session Allocations | Today · Tehran | table | 3 | 1 |
| Sessions | Default view | table | 0 | 0 |
| Sessions | Quick Capture · Session | form_editor | 0 | 0 |
| Sessions | TEST · Expected 90-75-15 | table | 2 | 0 |
| Sessions | Session Planner · Calendar | calendar | 2 | 0 |
| Sessions | Test Baseline Sessions | table | 1 | 0 |
| Sessions | Test Validation OK | table | 2 | 0 |
| Sessions | Test Actual 90 | table | 1 | 0 |
| Sessions | QA 90-75-15 PASS | table | 2 | 0 |
| Sessions | QA 90-75-15 FAIL | table | 2 | 0 |
| Sessions | QA · Invalid Time | table | 2 | 0 |
| Sessions | QA · Missing End | table | 2 | 0 |
| Sessions | QA · Missing Start | table | 2 | 0 |
| Sessions | QA · Overallocated | table | 2 | 0 |
| Sessions | By Week | table | 0 | 1 |
| Sessions | ❌ Needs fix | table | 3 | 1 |
| Sessions | Live only | table | 2 | 1 |
| Sessions | 📊 Daily minutes | chart | 2 | 0 |
| Sessions | 📈 Anxiety trend | chart | 3 | 0 |
| Sessions | Today · Tehran | table | 3 | 1 |
| Skills | Default view | table | 0 | 0 |
| Skills | Reviews Today | table | 0 | 1 |
| Skills | Math Progress by State | chart | 1 | 0 |
| Skills | Math Skills Board (State) | board | 1 | 0 |
| Skills | 🧠 Mastery board | board | 2 | 0 |
| Skills | ⏰ Reviews due today | table | 2 | 1 |
| Stats | Default view | table | 0 | 0 |
| Status Log | Default view | table | 0 | 0 |
| Strategies | Default view | table | 0 | 0 |
| Task Assignments | Default view | table | 0 | 0 |
| Task Assignments | Task Deadlines · Calendar | calendar | 2 | 0 |
| Task Assignments | QA · Missing Assignment Relation | table | 2 | 0 |
| Task Assignments | QA · Notion Due Date Calendar (Test) | calendar | 2 | 0 |
| Task Assignments | Due Today | table | 2 | 1 |
| Task Assignments | Overdue | table | 2 | 1 |
| Task Assignments | Today · Tehran | table | 4 | 1 |
| Tasks | Default view | table | 0 | 0 |
| Tasks | Quick Capture · Task | form_editor | 0 | 0 |
| Weekly Reviews | Default view | table | 0 | 0 |
| Weekly Reviews | Math · Weekly Strong Skills | chart | 1 | 0 |
| Weekly Reviews | Math · Weekly Provisional Skills | chart | 1 | 0 |
| Weekly Reviews | Math · Weekly Fragile Skills | chart | 1 | 0 |
| Weekly Reviews | Math · Weekly Weak Skills | chart | 1 | 0 |
| Weekly Reviews | Math · Weekly Unknown Skills | chart | 1 | 0 |

## محدودیت‌های استفاده

- برای ساخت واقعی باید تعریف کامل filter، sort، layout/chart configuration، view permissions و هر تنظیم API از منبع schema کامل تهیه شود.
- connector type یعنی form_editor برای چهار Quick Capture form باید با نوع رسمی form و قابلیت‌های API تطبیق داده شود؛ تشابه نام/نوع به‌تنهایی کافی نیست.
- Default viewها باید با table view برگشتی از ساخت database تطبیق داده شوند؛ بدون تطبیق، table تکراری ساخته نشود.
- viewهای همنام در منابع متفاوت مستقل‌اند؛ هویت view با data source ID + view ID تعیین می‌شود، نه نام تنها.
- این فهرست از inventory فقط‌خواندنی تولید شده؛ viewها نه ساخته شدند و نه در Notion آزمایش شدند.
