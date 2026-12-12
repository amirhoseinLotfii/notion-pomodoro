---
trigger: glob
globs:
  - "backend/notion-pomodoro-oauth-worker/**"
---

# Cloudflare Worker rules

1. Working directory: backend/notion-pomodoro-oauth-worker. Run npm ci before the first npm test on a fresh clone.
2. Required checks: npm test and npm run typecheck. Both exit 0. The suite has 149 tests and must not shrink.
3. The contract is PROJECT_HANDOFF/contracts/OAUTH_BACKEND_API_V1_DRAFT.md. The Notion redirect path is /v1/notion/oauth/callback.
4. Never print, log, or commit Worker secrets. They come from Worker secrets or .dev.vars (git-ignored).
5. Never run wrangler deploy or change Cloudflare settings, Durable Objects, migrations, or cron jobs unless the owner asks in that task.
6. Google and Notion OAuth use PKCE. State is checked on every callback. Token redaction must hold in logs.
