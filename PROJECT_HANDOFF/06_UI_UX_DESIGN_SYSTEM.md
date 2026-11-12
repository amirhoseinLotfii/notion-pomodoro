# UI/UX و Design System

## اصول بصری تأییدشده

- Calm/focused، کاهش عوامل حواس‌پرتی.
- Native controls برای هر پلتفرم؛ Windows با زبان بومی WPF/Fluent-style، Android پس از انتخاب framework.
- تم پیش‌فرض سیستم؛ override دستی از Settings.
- English زبان اولیه؛ Persian قابل‌انتخاب با RTL واقعی.
- Sidebar جمع‌شونده، سمت چپ در English و سمت راست در Persian.
- حرکت‌های ظریف، هدفمند و کوتاه؛ احترام به reduced-motion OS setting.
- Fullscreen فقط countdown number.
- پیاده‌سازی باید برای responsive/adaptive sizing و accessibility برنامه داشته باشد؛ ابعاد و breakpoint دقیق هنوز تعیین نشده‌اند.

## Information Architecture

MVP modules:
1. Today — landing.
2. Tasks — Notion tasks/assignments.
3. Timer — Focus/Break, fullscreen, persistent compact status.
4. History — Focus, Break و interrupted sessions.
5. Notion Connection/Setup — OAuth, progress, verification, reconnect.
6. Settings — language, theme, timer durations, long break, sounds, notifications.

Reports/Goals module UI deferred.

## Design Tokens / Components to specify in PRD

### Tokens
- Color roles: background, surface, elevated surface, text-primary/secondary, border, focus, success/warning/error, timer phase.
- Typography: English/Persian family/fallback, heading/body/label/number scales.
- Spacing/radius/elevation.
- Focus indicator and contrast ratios.
- Motion duration/easing and reduced-motion fallback.
- Sound/notification preference states.
No exact brand palette or numeric token values were selected; propose them as design recommendations and label as proposed.

### Reusable components
- App shell and collapsible sidebar.
- Today task row/card and due/status indicators.
- Persistent compact timer.
- Fullscreen countdown view.
- Focus/Break completion prompt.
- Exit confirmation.
- Resume interrupted session prompt.
- Notion connection status, setup progress, retry/resume error.
- Offline/sync queue indicator.
- Theme/language/sound/duration settings.
- Accessibility states: keyboard focus, high contrast, screen reader name, reduced motion.

## Accessibility / Verification

Plan for keyboard navigation, focus order, narrator labels, contrast, scalable text, RTL mirroring, no color-only state, reduced motion and system sound volume. Tests are planned only; do not claim passed without execution.


