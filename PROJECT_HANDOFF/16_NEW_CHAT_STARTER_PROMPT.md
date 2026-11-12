# New Chat Starter Prompt

ادامهٔ پروژهٔ Notion Pomodoro را از فایل‌های موجود در Repository شروع کن. چت قبلی ممکن است حذف شده باشد؛ به آن تکیه نکن.

نسخهٔ Google Drive شامل بستهٔ handoff و منابع محلیِ ارجاع‌شده:
https://drive.google.com/drive/folders/1xlt2rViKSKFEC4VV9OIGRw5Zmw9el7-K
اگر مسیرهای محلی زیر در محیط جدید وجود ندارند، از همین پوشهٔ Drive استفاده کن و فایل‌های `PROJECT_HANDOFF/`، `docs/product-discovery/`، `.agents/` و پیوست‌ها را بخوان. از من نخواه تاریخچه‌ای را که در این پوشه هست دوباره توضیح بدهم.

ابتدا PROJECT_HANDOFF/00_MASTER_HANDOFF.md را بخوان و سپس فایل‌های 01 تا 15 را به‌عنوان مرجع بخوان. پوشهٔ product requirements و گزارش نصب مهارت‌ها نیز اینجاست:

- docs/product-discovery/
- docs/product-discovery/reports/skills-installation/
- Google Drive handoff prompt: https://drive.google.com/file/d/1KQq0DVepyBYNoue-mMgE6SkYm-lBuxSU/view?usp=drivesdk

Repository: https://github.com/amirhoseinLotfii/notion-pomodoro
Local path: /workspace/notion-pomodoro
Observed branch/commit: main / d96890a. Recheck current state before any work.

The current app is WPF/.NET10. Preserve it. The product target is a larger Windows app with installer, Google login plus separate Notion OAuth, automatic empty Notion schema provisioning and an offline-capable Pomodoro workflow. User-approved Notion setup copies all 29 data sources/82 views with no rows, preserves Test/QA schema but app writes Live only, creates under each user's Private section, uses only app-owned IDs for reuse, displays progress and can resume after errors. Do not reduce the schema.

Key UX: English default/Persian RTL; calm/native design; OS theme with override; subtle motion/reduced-motion; Today/Tasks/Timer/History/Notion setup/Settings; Focus optional task; 25/5 adjustable, long break after four, 6–7 sounds, separate Focus/Break records, break inherits Focus task, interrupted records are not complete. Exit/Sleep pauses at saved remaining, reopen asks to resume; decline logs interrupted then asks for task before new Focus. Minimize continues in tray. Offline works only after initial setup, using encrypted last task cache and a sync queue. Timer/settings are not cross-device synced; Notion history is shared.

First deliverable: produce an evidence-based Persian PRD, architecture proposal, ADRs, acceptance criteria, detailed flows, API/schema provisioning plan, QA matrix, risks and open items under PROJECT_HANDOFF/. Do not alter app code, Notion, releases, GitHub, or tests in this planning phase. Read current README as actual current state, not the new target. Distinguish confirmed decisions, current implementation, recommendations and unverified technical claims. Do not ask questions already answered; only ask one essential open question at a time with a clearly marked recommendation.

Important open risks: 15 auto_increment_id→unique_id mappings, form_editor→form mapping, exact formula/rollup/relation/view fidelity, API rate limits and restart-safe provisioning are not tested against a live API. No actual creation of the 29/82 schema has occurred. Do not claim it has.

Use the smallest relevant set of existing Codex skills via .agents/SKILL-ROUTING.md. Do not install skills again. Keep all output Persian/RTL and report exact file paths and unrun tests honestly.


