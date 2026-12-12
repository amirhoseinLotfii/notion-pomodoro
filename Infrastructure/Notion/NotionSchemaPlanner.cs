namespace NotionPomodoro.Infrastructure.Notion;

/// <summary>
/// Dry-run planner for the draft-schema provisioning path (doc 19).
/// Pure: it reads the schema and manifest and returns the rows the real
/// provisioner would create or skip, without HTTP calls and without
/// mutating the manifest. Row decisions and skip reasons mirror
/// <see cref="NotionWorkspaceProvisioner.ProvisionFromSchemaAsync"/> in order.
/// </summary>
public static class NotionSchemaPlanner
{
    public sealed record SchemaPlanRow(string Kind, string Name, string Action, string Reason);

    public sealed record SchemaPlan(string SchemaVersion, IReadOnlyList<SchemaPlanRow> Rows)
    {
        public int CreateCount => Rows.Count(row => row.Action == "Create");
        public int AlreadyProvisionedCount => Rows.Count(row => row.Action == "AlreadyProvisioned");
        public int SkipCount => Rows.Count(row => row.Action == "Skip");
    }

    public static SchemaPlan Plan(NotionSchemaDefinition schema, NotionSchemaManifest manifest)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(manifest);

        var rows = new List<SchemaPlanRow>();

        foreach (var source in schema.Sources)
        {
            if (!source.Provision)
            {
                rows.Add(new SchemaPlanRow("source", source.Name, "Skip",
                    $"Status '{source.Status}': not provisioned by default until the missing export part is approved."));
            }
            else if (manifest.SourceIds.ContainsKey(source.Name))
            {
                rows.Add(new SchemaPlanRow("source", source.Name, "AlreadyProvisioned",
                    "Recorded in the workspace manifest."));
            }
            else
            {
                rows.Add(new SchemaPlanRow("source", source.Name, "Create",
                    "Provisioned by default and not yet recorded in the manifest."));
            }
        }

        foreach (var (source, relation) in schema.Sources.SelectMany(s =>
            s.Relations.Where(relation => relation.IsFact).Select(relation => (s, relation))))
        {
            var key = $"relation:{source.Name}.{relation.Property}->{relation.Target}";
            if (!source.Provision || !schema.Sources.Any(item => item.Name == relation.Target && item.Provision))
            {
                rows.Add(new SchemaPlanRow("relation", key, "Skip",
                    "Fail-closed: the relation target is PENDING_EXPORT and does not exist yet; no relation is created."));
            }
            else
            {
                rows.Add(new SchemaPlanRow("relation", key, "Ensure",
                    "Fact relation between provisioned sources; ensured idempotently by the provisioner."));
            }
        }

        foreach (var source in schema.Sources)
        {
            if (!source.Provision) continue;
            foreach (var view in source.Views)
            {
                var key = $"view:{source.Name}/{view.Name}";
                if (!view.Provision)
                {
                    rows.Add(new SchemaPlanRow("view", key, "Skip",
                        "Status 'PENDING_EXPORT': view filters/sorts are unknown; only default views are provisioned by default."));
                }
                else if (manifest.ViewIds.ContainsKey(NotionSchemaManifest.ViewKey(source.Name, view.Name)))
                {
                    rows.Add(new SchemaPlanRow("view", key, "AlreadyProvisioned",
                        "Recorded in the workspace manifest."));
                }
                else
                {
                    rows.Add(new SchemaPlanRow("view", key, "Create",
                        "Provisioned view attached to a provisioned source."));
                }
            }
        }

        return new SchemaPlan(schema.SchemaVersion, rows);
    }
}
