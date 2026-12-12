---
trigger: glob
globs:
  - "*.xaml"
  - "*.xaml.cs"
  - "Presentation/**"
  - "tests/NotionPomodoro.UiTests/**"
---

# WPF and UI rules

1. Colors, brushes, fonts, spacing, and radii come only from tokens through DynamicResource. No hex value in XAML or C# outside src/Design/Tokens.
2. Every interactive element has a localized AutomationProperties.Name, icon-only buttons included.
3. Focus ring: 2 px, Brush.Focus.Ring, never removed by a style.
4. Persian (fa): root FlowDirection RightToLeft. English (en): LeftToRight. Switching language updates it at runtime.
5. Do not mirror the timer glyph, the logo, checkmarks, or play and pause. Keep timer digits, Google and Notion names, URLs, and code LTR inside RTL text.
6. Do not force TextAlignment to Left in RTL.
7. Motion durations are 0 when Windows animations are off.
8. The Internal Connection token field and the Import from clipboard button must not exist. The connection flow is the only way to connect.
9. Live mode requires the warning dialog. Default focus is Cancel. Live stays off if the dialog is closed.
10. Clipping is a bug. Write a failing test first, then fix with tokens and wrapping or trimming with a tooltip. Do not hard-code sizes.
11. Tests that simulate scaling carry the word Simulated in their names and in reports.
