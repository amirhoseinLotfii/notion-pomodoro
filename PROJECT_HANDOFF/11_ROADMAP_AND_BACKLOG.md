# Roadmap and Backlog

Order is by dependency. Status means project status, not an authorization to change production code.

## P0 — Requirements and architecture package

### TASK-HO-001 — Reconcile handoff sources
- Description: Read all handoff/report files; produce traceable facts/decisions/open items.
- Priority: P0. Status: In Progress/Requested.
- Dependencies: all source docs.
- DoD: source precedence, gaps and conflicts documented without repeated questions.

### TASK-PRD-001 — PRD for Windows MVP
- Description: Stories, requirements, acceptance criteria, scope boundaries.
- Priority: P0. Status: Requested.
- Dependencies: requirements and flows.
- DoD: every confirmed requirement has an ID and acceptance criteria.

### TASK-ARCH-001 — Target architecture and ADRs
- Description: Google identity, Notion OAuth, minimal backend, secure local token/cache, sync queue, timer state model.
- Priority: P0. Status: Requested.
- Dependencies: PRD, technical caveats.
- DoD: decisions vs proposals separated; no migration from WPF/.NET10.

### TASK-DB-001 — Provisioning design/manifest plan
- Description: dependency graph, 29 sources/82 views, ownership IDs, checkpoints, retry, verification, additive migrations.
- Priority: P0. Status: Requested.
- Dependencies: Notion inventory and API validation.
- DoD: no row data, idempotent resume and no-name-only reuse.

### TASK-QA-001 — Test matrix
- Description: timer accuracy/recovery, Notion contracts, offline/idempotency, accessibility/security/visual/release.
- Priority: P0. Status: Planned.
- Dependencies: PRD/architecture.
- DoD: pass/fail/not-run criteria defined; do not execute app tests unless requested.

## P1 — API feasibility and implementation planning

### TASK-API-001 — Prototype schema types
- Description: validate unique_id mapping for 15 auto_increment_id fields, Formula/Rollup/Relation, options and permissions.
- Priority: P1. Status: Blocked until isolated disposable workspace/test authorization.
- Dependencies: API version and safe environment.
- DoD: read-back proves each type and relation; no production data.

### TASK-API-002 — Validate view types/configuration
- Description: form_editor→form mapping, view filters/sorts/layouts, 82 views.
- Priority: P1. Status: Blocked/unverified.
- Dependencies: API schema prototype.
- DoD: documented supported and unsupported properties.

### TASK-AUTH-001 — OAuth/backend deployment design
- Description: identity, redirect URIs, secret storage, refresh/revoke behavior, privacy boundary.
- Priority: P1. Status: Planned; host/service unspecified.
- Dependencies: product/legal decisions.

### TASK-REL-001 — Windows packaging design
- Description: installer technology, signing, update checks and rollback.
- Priority: P1. Status: Planned; technology/signing unspecified.
- Dependencies: Windows release requirements.

## P2 — After Windows release

### TASK-MOB-001 — Android framework decision
- Description: compare feasible stacks only after Windows is ready.
- Priority: P2. Status: Deferred by user.
- DoD: compare architecture, lifecycle, secure storage, APK and offline support before asking selection.

### TASK-MOB-002 — Android implementation and APK QA
- Status: Blocked by framework decision.

### TASK-REPORTS-001 — Reports/goals UI
- Status: Deferred; Notion structure may already exist, UI is later phase.


