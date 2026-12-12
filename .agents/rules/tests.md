---
trigger: glob
globs:
  - "tests/**"
---

# Test rules

1. One behavior per test, named Method_Condition_Expected or as a plain sentence.
2. Fakes: HTTP through a custom HttpMessageHandler, time through a fake TimeProvider. No real network and no real clock in unit tests.
3. Never delete, skip, or weaken a test. Wrong expectations are changed only in their own commit with the reason and whether the check becomes weaker.
4. UI tests run against the published EXE with NOTIONPOMODORO_DATA_DIR pointing to a temporary folder. They never change the owner's real profile. Check the profile file hashes before and after.
5. Select controls by AutomationId confirmed in the XAML (grep first). Never select by localized text.
6. Live tests are skipped unless RUN_LIVE_TESTS=1 and the other two variables are set. Otherwise report them as Blocked.
7. A test that did not run is not a passing test. Count tests from trx files, not from source.
8. Tests that simulate scaling carry Simulated in their names.
