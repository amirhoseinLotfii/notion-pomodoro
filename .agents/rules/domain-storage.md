---
trigger: glob
globs:
  - "Domain/**"
  - "Application/**"
  - "Infrastructure/Storage/**"
  - "Models.cs"
  - "TimerMath.cs"
---

# Domain, application, and storage rules

1. The timer uses TimeProvider and a monotonic clock. Test clock jump, sleep gap, pause and resume, and overflow.
2. Local secrets and tokens use DPAPI. Stored envelopes carry a version. A version mismatch fails closed with ProtectedStorageException.
3. Corrupted or partial files raise an error. They are never silently replaced with defaults. A corrupted offline queue is never wiped.
4. Offline (ADR-005): never reconstruct a session offline. Failed writes go to the encrypted queue (ADR-002) and replay in order, idempotently, with a stable client event ID.
5. Crash resume: timer state is saved to a DPAPI-protected state file. On restart, offer resume or discard. A resumed session the owner does not confirm is marked Interrupted.
6. Interrupted sessions sync as Interrupted (R-10), never as Completed or Voided.
7. Data Mode is canonical. isTest is derived from it, and a test checks that both always agree.
8. R-11 (Live mode writes Assignment status In Progress): keep the current behavior unless an accepted ADR settles it. Record it as an assumption.
9. Dependency direction: Domain depends on nothing else in the repository. Application depends on Domain. Infrastructure implements Application abstractions. Presentation depends on Application.
