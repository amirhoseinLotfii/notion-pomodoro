---
trigger: glob
globs:
  - "Infrastructure/Notion/**"
  - "NotionClient.cs"
  - "schema/**"
  - "docs/schema/**"
---

# Notion schema and client rules

1. Additive changes only. Never shrink data sources, properties, options, or views.
2. Every field in schema/notion-schema.v1.json has a source tag: EXPORT, DOC19, DOC22, ADDITIVE, ASSUMPTION, or PENDING_EXPORT.
3. Do not invent properties, formula bodies, filter values, sort direction, or layout. Mark unknowns ASSUMPTION or PENDING_EXPORT and keep them disabled by default.
4. The Projects data source is fail-closed. Never create a relation to a data source that does not exist.
5. Every create is idempotent. After an ambiguous timeout, read back before any retry. Never create a duplicate.
6. A session is Verified only after a readback matches the written values.
7. Retry reads only, plus idempotent creates. Respect Retry-After on 429.
8. Tests use a fake HTTP handler. Live writes are allowed only in the owner's test page, behind RUN_LIVE_TESTS=1, NOTION_TEST_TOKEN, and NOTION_TEST_PARENT_PAGE.
9. The four ProvisionerTargetSchemaTests stay as Expected Failures until schema/source/notion-export-current.md exists.
