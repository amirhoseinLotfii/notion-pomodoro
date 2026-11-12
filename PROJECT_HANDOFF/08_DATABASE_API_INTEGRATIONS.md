# Database and API Integrations

## Read-only schema audit facts

The saved inventory reports:
- 29 data sources.
- 82 saved views.
- 44 views with filters.
- 17 views with sorts.
- No database rows were queried/copied during the structural audit.
- No Notion write was performed.

Per-source property/relation/view names are in docs/product-discovery/notion-schema-inventory.json. That JSON omits source IDs intentionally and is an inventory, not a migration-ready official API payload.

## All 29 source names, property counts and view counts

| Data source | Properties | Views |
|---|---:|---:|
| ⏱️ Sessions | 25 | 1 |
| ✍️ Math Attempts | 19 | 1 |
| 📝 Assessments | 13 | 1 |
| 🧠 Skills | 19 | 1 |
| Assessments | 31 | 9 |
| Concepts | 18 | 1 |
| Daily Reports | 19 | 1 |
| Events | 26 | 2 |
| Goals | 16 | 1 |
| Habit Log | 9 | 1 |
| Habits | 9 | 1 |
| Key Results | 8 | 1 |
| Math Attempts | 64 | 5 |
| Math Exercises | 17 | 3 |
| Mistake Types | 5 | 1 |
| Mistakes | 17 | 1 |
| My meetings | 3 | 1 |
| Plans | 9 | 1 |
| Projects | 31 | 1 |
| Resources | 18 | 1 |
| Session Allocations | 15 | 4 |
| Sessions | 65 | 19 |
| Skills | 27 | 6 |
| Stats | 10 | 1 |
| Status Log | 7 | 1 |
| Strategies | 7 | 1 |
| Task Assignments | 34 | 7 |
| Tasks | 29 | 2 |
| Weekly Reviews | 21 | 6 |

Some data sources have similar or duplicate names; they are distinct sources and must not be collapsed. User selected all 29/82, including learning/habit/test/QA branches.

## Main task/session relation graph

Observed main chain:

Sessions → Session Allocations → Task Assignments → Tasks

Task Assignment also relates to Projects. Session Allocations relates to Session, Task Assignment and Project. The app's logical Focus/Break assignment therefore may need to create an allocation record rather than a direct Session→Task relation. Verify exact manifest definitions.

## Schema traits and limitations

Observed properties include relation, rollup, formula, select, multi-select, checkbox, date, text, number, person, title, created/edited time, URL and 15 connector-rendered auto_increment_id properties.

- Official Notion uses unique_id; exact auto_increment_id mapping/prefix behavior is untested.
- Formula/Rollup schema configuration may be API-writable while computed values are read-only.
- Relation targets require newly created data source IDs; build dependencies first.
- Connector-rendered view type form_editor may require mapping to official form.
- Formulas' exact expressions and all view filter/layout settings were not exported into a migration-ready API payload; inspect/validate before claiming exact cloning.
- Views API requires Notion API version 2025-09-03 or later.
- Do not claim exact 29/82 API creation has been tested.

Official references:
- https://developers.notion.com/guides/connections-and-tokens/oauth-integrations/preparing-for-users.md
- https://developers.notion.com/guides/data-apis/working-with-views.md
- https://developers.notion.com/reference/create-a-data-source.md
- https://developers.notion.com/reference/property-object.md

## Data behavior

- Read task and assignment schema/records only as needed.
- Write only Session and allocation/history records through the app-owned structure.
- Never update other task properties.
- New user's Notion structure is empty; no schema source rows are copied.
- Use Live values only from app UI.
- Offline records must be idempotently retried without duplication.


