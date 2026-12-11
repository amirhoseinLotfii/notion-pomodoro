using System.Text.Json;

namespace NotionPomodoro.Infrastructure.Notion;

/// <summary>
/// Draft reconstruction of the full Notion workspace schema (schema/notion-schema.v1.json).
/// Every field carries a source tag: EXPORT, DOC19, DOC22, ADDITIVE, ASSUMPTION or PENDING_EXPORT.
/// PENDING_EXPORT items are never provisioned by default. This type is not used by any default code path.
/// </summary>
public sealed class NotionSchemaDefinition
{
    public string SchemaVersion { get; private set; } = "";
    public string Status { get; private set; } = "";
    public bool RequiresOwnerApproval { get; private set; }
    public int DataSourceCount { get; private set; }
    public int ViewCount { get; private set; }
    public int RelationCount { get; private set; }
    public int AutoIncrementIdCount { get; private set; }
    public IReadOnlyList<SchemaSource> Sources { get; private set; } = [];
    public IReadOnlyList<SchemaAssumption> GlobalAssumptions { get; private set; } = [];

    public static NotionSchemaDefinition LoadFromJson(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var definition = new NotionSchemaDefinition
        {
            SchemaVersion = RequiredString(root, "schemaVersion"),
            Status = RequiredString(root, "status"),
            RequiresOwnerApproval = root.GetProperty("requiresOwnerApproval").GetBoolean(),
            AutoIncrementIdCount = root.GetProperty("autoIncrementId").GetProperty("count").GetInt32(),
            Sources = root.GetProperty("sources").EnumerateArray().Select(ParseSource).ToList(),
            GlobalAssumptions = root.GetProperty("globalAssumptions").EnumerateArray()
                .Select(item => new SchemaAssumption(RequiredString(item, "id"), RequiredString(item, "source")))
                .ToList()
        };
        definition.DataSourceCount = definition.Sources.Count;
        definition.ViewCount = definition.Sources.Sum(source => source.Views.Count);
        definition.RelationCount = definition.Sources.Sum(source => source.TargetRelationCount);
        if (!string.Equals(definition.Status, "DRAFT", StringComparison.Ordinal))
            throw new InvalidOperationException("Only DRAFT schema definitions are supported until the owner approves one.");
        return definition;
    }

    private static SchemaSource ParseSource(JsonElement item) => new(
        RequiredString(item, "name"),
        RequiredString(item, "status"),
        item.GetProperty("provision").GetBoolean(),
        item.GetProperty("doc19Target").GetProperty("relationCount").GetInt32(),
        item.GetProperty("views").EnumerateArray().Select(ParseView).ToList(),
        item.GetProperty("relations").EnumerateArray().Select(ParseRelation).ToList());

    private static SchemaView ParseView(JsonElement item)
    {
        string? officialType = null;
        if (item.TryGetProperty("officialTypeMapping", out var mapping) &&
            mapping.TryGetProperty("targetOfficialType", out var target))
            officialType = target.GetString();
        return new SchemaView(
            RequiredString(item, "name"),
            RequiredString(item, "reportedType"),
            item.GetProperty("filterCount").GetInt32(),
            item.GetProperty("sortCount").GetInt32(),
            item.TryGetProperty("mapsToDefaultView", out var maps) && maps.GetBoolean(),
            item.GetProperty("provision").GetBoolean(),
            officialType);
    }

    private static SchemaRelation ParseRelation(JsonElement item)
    {
        if (item.TryGetProperty("property", out var property))
        {
            var targetStatus = item.TryGetProperty("targetStatus", out var targetStatusValue)
                ? targetStatusValue.GetString()
                : "EXPORT";
            return new SchemaRelation(
                property.GetString()!,
                RequiredString(item, "target"),
                RequiredString(item, "syncedProperty"),
                IsFact: true,
                TargetProvisioned: !string.Equals(targetStatus, "PENDING_EXPORT", StringComparison.Ordinal),
                AssumptionCount: 0);
        }
        return new SchemaRelation(
            Property: "",
            Target: "",
            SyncedProperty: "",
            IsFact: false,
            TargetProvisioned: false,
            AssumptionCount: item.GetProperty("count").GetInt32());
    }

    private static string RequiredString(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String &&
        !string.IsNullOrWhiteSpace(value.GetString())
            ? value.GetString()!
            : throw new InvalidOperationException($"The schema draft is missing '{name}'.");

    public int ProvisionedSourceCount => Sources.Count(source => source.Provision);
    public int ProvisionedViewCount => Sources.Where(source => source.Provision)
        .Sum(source => source.Views.Count(view => view.Provision));

    public int UnresolvedItemCount =>
        GlobalAssumptions.Count +
        (AutoIncrementIdCount > 0 ? 1 : 0) +
        Sources.Count(source => !source.Provision) +
        Sources.Sum(source => source.Relations.Count(relation => !relation.IsFact || !relation.TargetProvisioned)) +
        Sources.Sum(source => source.Views.Count(view => !view.Provision));
}

public sealed record SchemaSource(
    string Name,
    string Status,
    bool Provision,
    int TargetRelationCount,
    IReadOnlyList<SchemaView> Views,
    IReadOnlyList<SchemaRelation> Relations);

public sealed record SchemaView(
    string Name,
    string ReportedType,
    int FilterCount,
    int SortCount,
    bool MapsToDefaultView,
    bool Provision,
    string? OfficialType);

public sealed record SchemaRelation(
    string Property,
    string Target,
    string SyncedProperty,
    bool IsFact,
    bool TargetProvisioned,
    int AssumptionCount);

public sealed record SchemaAssumption(string Id, string Source);
