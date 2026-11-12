# Open Questions, Risks and Missing Context

## Decisions intentionally deferred

1. Android Framework: user said wait until Windows is released.
2. Backend hosting/product, OAuth redirect deployment and credential rotation.
3. Windows installer technology, code signing, update feed and rollback.
4. Android distribution beyond initial direct APK; Play Store not decided.
5. Policy details for revoked OAuth, refresh-token expiry and account unlink/delete.
6. UI breakpoints, exact token values, icon set and sound asset selection.

## Technical risks requiring verification

### Notion schema cloning
- 15 connector-reported auto_increment_id properties need mapping to official unique_id and prefix.
- form_editor may map to official form; exact configuration fidelity not verified.
- Formula expressions, Rollup configuration, property option colors/defaults and relation direction must be captured in a migration-ready manifest.
- Existing inventory has property names/types/options, relation targets and view names/types/filter/sort counts; it is not an exact official API payload.
- Multiple similar data-source names exist; no ID/name-only shortcuts.
- 29 sources/82 views implies API rate limits, long setup time, partial completion, retries, and recoverability.
- No actual create/update API calls were run. Official docs do not prove each source object's fidelity.

### Identity and security
- Need secure code exchange and no client secret in WPF/Android code.
- Determine secure Windows token storage, refresh handling, revoke and cache encryption details.
- Public Notion integration capability/scopes, OAuth redirect and Private section creation must be verified.
- Local queue must avoid leaking task text into logs and prevent duplicate uploads.

### Lifecycle/timer
- Persisted remaining time across process exit/Sleep must be deterministic and robust to crash/clock changes.
- Minimize/tray remains process-active; explicit exit ends process.
- Define interrupted Focus/Break accounting consistently; no timer should silently continue while process is closed.

### Product scope
- User explicitly picked all 29/82 including study, habit, meeting and QA/Test structures, despite only using a subset in the first UI.
- Ensure full schema creation and future app surface remain distinct; do not quietly omit sources.
- Current app README's Live behavior updates assignment fields, while future requirement says do not update task properties; reconcile in target API contract without changing code before approval.

## Missing historical details

- Exact timestamps and verbatim text for many earlier short numeric answers are not present; timeline reconstruction is thematic.
- Screenshot attachment paths are unknown.
- PR/release status was not inspected.
- Exact app build/test results from the prior environment belong in the installation report; do not infer new results.
- کاربر قبلاً خواسته بود پس از کار نصب مهارت‌ها، با کمک مهارت product-lead دربارهٔ Design System، قابلیت‌ها و اتصال سؤال‌های کشف محصول مطرح شود. بخش عمدهٔ تصمیم‌های MVP در همین گفتگو پاسخ داده شده است؛ آن پرسش‌وپاسخ را از صفر تکرار نکن. در ادامه فقط ابهام‌های واقعی و لازم را با متن فارسی آشکار و پیشنهاد مشخص بپرس.


