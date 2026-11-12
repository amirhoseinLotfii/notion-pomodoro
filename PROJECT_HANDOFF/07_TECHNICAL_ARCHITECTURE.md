# Technical Architecture

## Existing System

Repository is a Windows WPF/.NET 10 application. Relevant files observed in root include App.xaml/.cs, MainWindow.xaml/.cs, SettingsWindow.xaml/.cs, Models.cs, NotionClient.cs, SettingsStore.cs, TimerMath.cs, Localization.cs, TaskTimer.ps1 and Assets/. Contract test project exists at tests/NotionPomodoro.ContractTests.

README documents current Internal Notion token, DPAPI storage, Test/Live mode and portable EXE. These are current-system facts from documentation, not an independent runtime verification.

## Target Architecture Decisions

- Keep current WPF/.NET 10 desktop stack.
- Google identity is app identity; Notion OAuth is data-space authorization.
- Minimal backend handles Google identity validation and secure Notion OAuth code exchange. Exact backend product, hosting, endpoints, account DB and secret rotation are open.
- Direct Notion REST API calls from client after OAuth; do not move all Notion data into a new developer-owned DB.
- Tokens use platform secure storage. Windows implementation detail and Android equivalent must be selected in an ADR.
- Local encrypted persistence holds settings, active timer checkpoint, last synced task list and pending session queue.
- Timer is device-local. Notion is shared history/data destination.
- Schema provisioning uses a versioned manifest derived from the read-only Notion schema inventory. Source IDs are not user IDs and must not be reused across workspaces.
- A per-account provisioning ledger stores newly created DB/data source/view IDs, schema version and checkpoint state.
- Create graph in dependency order. Reconcile by app-owned IDs, validate before reuse, add missing items only; preserve unknown user changes and data.
- Only write Live records from app UI even though generated Notion schema retains Test/QA options/views.

## Suggested Separation (Proposal, not code fact)

- Presentation: WPF views/view-models and navigation.
- Domain: timer state machine, Focus/Break cycle rules, pause/recovery semantics.
- Application services: session orchestration, setup workflow, offline queue.
- Infrastructure: Notion API client, OAuth exchange, secure storage, local persistence, audio/notifications, installer/update.
- Contracts: versioned Notion manifest and API payload/response models.

This separation is a proposal for review; it must not trigger unapproved code refactoring.

## Critical State Machines

Timer states to model: Idle, FocusRunning, FocusPaused, BreakRunning, BreakPaused, CompletionPending, InterruptedCheckpoint, RecoverableOnOpen, SyncPending. Define transitions from close, sleep, wake, minimize, fullscreen and offline conditions. Keep monotonic timing and persisted remaining-time semantics consistent with the user decision that closed/sleeping elapsed time does not count.

## Reliability Requirements

- Idempotent setup and session writes.
- API rate-limit/backoff with bounded retry.
- Durable checkpoint after each database/view creation and after local session queue updates.
- Verify server read-back for property types, relation targets, view types, filters/sorts.
- Never log tokens, authorization codes, user row contents or sensitive profile data.
- Distinguish setup succeeded from partial, retryable and blocked.


