---
trigger: glob
globs:
  - "src/Design/**"
  - "docs/design/**"
---

# Design system rules

1. Structure: src/Design/Tokens (Color.Light, Color.Dark, Typography, Spacing, Radius, Motion), src/Design/Themes (Theme.Light, Theme.Dark), src/Design/Components, plus ThemeService and DirectionService.
2. Token names describe the role, not the color: Brush.Surface.Default, Brush.Text.Primary, Brush.Action.Primary, Brush.Focus.Ring, Brush.Status.Error. Every key exists in both light and dark.
3. Components reference semantic tokens only. They define states: default, hover, pressed, focus, disabled, and error where relevant.
4. WPF-UI is not available for net10.0-windows. Build components with plain WPF ResourceDictionary styles. Adding any UI package needs the owner's decision.
5. Brand colors in docs/design/BRAND.md are ASSUMPTIONS until the owner confirms them. A change to a brand color touches token files only.
6. Contrast must meet WCAG 2.1 AA in both themes (4.5:1 text, 3:1 UI and focus). A test computes the ratio.
7. Tests for this area: keys present in both themes, no hex literals outside tokens, contrast, tokens.json matches the XAML, reduced motion gives zero durations.
8. Remaining components to build (each with tests first): Dialog, ProgressRing, SessionRow, TaskRow, FilterChip, EmptyState, NavItem, SearchBox, ConnectionStatus.
