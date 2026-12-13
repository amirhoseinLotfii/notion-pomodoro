# Langfuse tracing

The app can export OpenTelemetry spans to Langfuse. Tracing is disabled unless all three environment variables are present when the app starts:

- `LANGFUSE_SECRET_KEY`
- `LANGFUSE_PUBLIC_KEY` (the Langfuse project ID)
- `LANGFUSE_BASE_URL` (for example, `https://cloud.langfuse.com`)

Set these in the environment of the process that launches `NotionPomodoro.exe`. Keep the secret key out of source files, command history, screenshots, and Git. The app does not load a `.env` file.

The current app has no connected language model. The AI planning adapter is deterministic and offline, so its output is not recorded as an LLM generation. The initial instrumentation records Notion HTTP request spans with the request method, fixed service host, response status, duration, and exception type. Span input and output contain only a fixed redaction marker and status metadata. It deliberately omits request URLs and paths, headers, Notion IDs, request and response bodies, task text, and OAuth data. Only the service name is added as a resource attribute; host, user, and process details are not collected.

The exporter uses OTLP over HTTP/protobuf and Langfuse's v4 ingestion header. A missing or invalid configuration disables export without blocking app startup. Exporter shutdown is attempted when the app exits.

To inspect the implementation checks, run the repository's Tier 1 verification command from `AGENTS.md`:

```powershell
powershell -NoProfile -File scripts/verify.ps1 -Tier 1
```
