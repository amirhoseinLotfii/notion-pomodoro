# Feature Inventory

وضعیت پیاده‌سازی برای قابلیت‌های هدف آینده عموماً Requested/Planned است؛ تصمیم محصول تأیید شده اما کد اجرا/آزمون نشده.

## برنامه و Shell

- ماژول‌های MVP: Today، Tasks، Timer، Session History، Notion Setup/Connection، Settings.
- Timer داخل برنامهٔ دسکتاپ جامع‌تر است، نه کل اپ.
- Goals/Reports در UI بعد از MVP.
- Collapsible sidebar؛ در فارسی سمت راست.
- Landing screen برابر Today.
- Windows WPF/.NET10 حفظ می‌شود.
- Release target: installer واقعی، update prompt.

## هویت و Notion

- Google login.
- Notion OAuth مستقل.
- یک workspace/Google account در MVP.
- auto-provision ساختار در Private پس از consent.
- reuse بر اساس IDs و validation، نه نام.
- full schema: 29 data sources/82 views، 0 rows copied.
- Test/QA structures preserved، app writes Live only.
- auto setup progress, verification, retry/resume.
- no task property writes.
- secure local token storage, minimal auth backend.

## Task management

- read Notion tasks and assignments.
- Today query: incomplete due today plus incomplete undated.
- Focus task optional.
- No task property update.
- After declined interrupted session: task picker first, then new Focus.

## Timer and sessions

- Focus/Break, default 25/5, adjustable.
- Long Break each 4 Focus, configurable interval/duration.
- 6–7 short sounds, mute, system volume, distinct Focus/Break sound.
- Completion notifications and prompts before next phase.
- One record per Focus and one per Break.
- Break inherits previous Focus task relation.
- Interrupted session record with actual time/status; not counted complete.
- Fullscreen numeric-only countdown.
- close confirmation and pause at last saved remaining; reopening asks resume.
- no elapsed countdown while closed or in Sleep.
- minimize continues and tray stays active.

## Offline and devices

- Before first successful Notion setup: app blocked.
- After setup: encrypted task cache, offline timer and locally queued session records.
- automatic sync after reconnect.
- timer/settings local per device; Notion session history is shared.

## Design System and accessibility

- calm/focused style; native controls per platform.
- Windows system theme by default with manual override.
- English default; Persian RTL.
- subtle purposeful motion, reduced-motion support.
- responsive/adaptive layouts and accessibility must be planned; exact breakpoints/component tokens were not specified.

## Explicitly deferred

- Android framework selection.
- public store distribution for Android.
- Goals/Reports UI.
- Exact installer technology, signing, and auto-update implementation.
- Cross-device timer sync (rejected for current architecture).


