---
trigger: glob
globs:
  - "PROJECT_HANDOFF/**"
  - "docs/**"
  - "*.md"
---

# Documentation rules

1. PROJECT_HANDOFF/ is the product source of truth. Do not change an ADR status without the owner's decision (accepted, proposed, rejected, deprecated, superseded).
2. Persian documents use plain Markdown that renders right-to-left. Keep identifiers, commands, and code in English.
3. Never put tokens, client secrets, personal Notion IDs, or real user data in documentation. Use placeholders.
4. Use only the status labels from AGENTS.md.
5. Known: some files may contain personal Notion data-source IDs. Do not add more. Report existing ones to the owner. Do not remove them without the owner's decision.
6. docs/agent/ describes how agents work in this repository. Keep it consistent with AGENTS.md. If they disagree, AGENTS.md wins and you fix the doc.
