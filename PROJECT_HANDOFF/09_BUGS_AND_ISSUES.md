# Bugs and Known Issues

## Confirmed application-code bugs

No new code-level application bug was reported or reproduced during the product discovery and handoff work. This does not mean the codebase is bug-free; no app test/build was run in this session.

## Chat interaction / presentation issues

### CHAT-UX-001 — Interactive choice UI not visible
User reported not seeing the proposed interactive chat controls/cards and supplied screenshots. Workaround adopted: ask in plain Persian chat with visible numbered choices and mark the Codex recommendation. Do not rely on hidden or unavailable interactive cards.

### CHAT-UX-002 — Persian RTL rendering
User objected that Persian text appeared left-to-right. Workaround: keep Persian-first phrasing, right-align/RTL where supported, use Persian digits and avoid English-led lines. This is a chat presentation issue, not a confirmed app UI bug.

## Technical blockers from prior installation report

According to the previous installation report:
- Codex authorization returned 401, preventing actual representative skill execution tests.
- .NET, PowerShell, Android SDK and ADB were unavailable at that time; actual EXE/APK builds were not performed.
- See installation-report.fa.md for exact command results, counts and security findings.
These are environment limitations from that run, not confirmed current-environment blockers; recheck before future build work.

## Product risks, not yet bugs

- Current README describes Test/Live UI, direct Internal Connection, and portable EXE; future requirements differ.
- Full Notion schema contains duplicate/parallel data sources and QA/Test views; setup scope is intentionally all 29/82.
- API exact cloning and auto_increment_id mapping remain untested.


