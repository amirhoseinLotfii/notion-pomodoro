# Brand tokens and assumptions

Status: ASSUMPTIONS — the owner must confirm every value in this file.

## Color palette (starting values, recorded as assumption)

The starting palette from the design task was adopted unchanged. It was
verified against WCAG 2.1 with the computed formula in
`ContrastTests` before the token files were created:

- All text pairs are at least 4.5:1 in both themes (minimum measured:
  white on `Brush.Action.Primary #4F6BED` in the light theme, 4.51:1).
- All UI pairs (primary action, focus ring, status colors on the default
  surface) are at least 3.0:1 (minimum measured: light-theme
  `Brush.Status.Success #16A34A` on white, 3.30:1).

No token value had to be adjusted from the starting palette to pass
contrast. If the owner later changes a brand color, `ContrastTests` is
the judge.

Primary: #4F6BED (light) / #7C92F5 (dark). Success #16A34A / #4ADE80.
Warning #B45309 / #FBBF24. Error #DC2626 / #F87171. Info #2563EB / #60A5FA.
Full values: docs/design/tokens.json and src/Design/Tokens/Color.*.xaml.

## Logo

The existing blue timer glyph remains the logo (ASSUMPTION). It is
non-directional and is never mirrored in RTL.

## Typography

- Latin: Segoe UI Variable, fallback Segoe UI.
- Persian: Vazirmatn when bundled, fallback Segoe UI (ASSUMPTION —
  bundling Vazirmatn needs the owner's font license decision).
- Sizes: Caption 12, Body 14, BodyLarge 16, Title 20, Display 32 (timer
  digits). Weights: Regular, SemiBold.
- Latin digits are kept everywhere; Persian digits stay an open
  assumption until the owner confirms.

## WPF-UI package

Not adopted in this change-set. Task 4 (component library) is implemented
with token-based ResourceDictionary styles on plain WPF; no fork of any
third-party template was needed for the components built so far. Adding
WPF-UI remains approved but pending: no exact version targeting
net10.0-windows has been pinned yet, and the repository rule allows only
WPF-UI as a new runtime package. This decision is revisited in Task 4 of
the design plan.
