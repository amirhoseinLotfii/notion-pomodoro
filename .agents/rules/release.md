---
trigger: glob
globs:
  - "installer/**"
  - "scripts/**"
  - "*.csproj"
  - ".github/**"
---

# Release, scripts, and CI rules

1. Installer: Inno Setup 6, per-user install to %LOCALAPPDATA%\Programs\NotionPomodoro, unsigned. No code signing.
2. scripts/build-release.ps1 delegates its tests to scripts/verify.ps1 -Tier 2. It keeps no allowlist of its own.
3. Outputs go to dist/: the portable EXE, the installer, and a SHA256 file for each.
4. Search ISCC in %LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe and in Program Files. Report the path used.
5. installer-smoke.ps1 has five checks (silent install, files present, launch and stay running at least 10 seconds, silent uninstall, user data kept). It launches the app with NOTIONPOMODORO_DATA_DIR set to a temporary folder and checks data preservation in that folder only.
6. Never delete user data under %LOCALAPPDATA%\NotionPomodoro to make a check pass.
7. Scripts run on Windows PowerShell 5.1 and PowerShell 7. Do not use PowerShell 7-only syntax.
8. Never create a release or tag. Never deploy the Worker.
9. The CI workflow repeats Tier 2. CI is the authoritative gate because local hooks can be bypassed.
