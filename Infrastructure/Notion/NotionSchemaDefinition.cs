using System.Text.Json;

namespace NotionPomodoro.Infrastructure.Notion;

/// <summary>
/// Draft reconstruction of the full Notion workspace schema (schema/notion-schema.v1.json),
/// built from PROJECT_HANDOFF docs 19/22/08 after the inventory JSON was lost.
/// Every field the surviving docs do not define is marked ASSUMPTION and requires owner approval
/// before any real provisioning. This type is not used by any default code path.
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
            Sources = root.GetProperty("sources").EnumerateArray().Select(ParseSource).ToList(),
            GlobalAssumptions = root.GetProperty("globalAssumptions").EnumerateArray()
                .Select(item => new SchemaAssumption(RequiredString(item, "id"), RequiredString(item, "reason")))
                .ToList(),
            AutoIncrementIdCount = root.GetProperty("autoIncrementId").GetProperty("count").GetInt32()
        };
        definition.ViewCount = definition.Sources.Sum(source => source.Views.Count);
        definition.RelationCount = definition.Sources.Sum(source => source.RelationCount);
        definition.DataSourceCount = definition.Sources.Count;
        if (!string.Equals(definition.Status, "DRAFT", StringComparison.Ordinal))
            throw new InvalidOperationException("Only DRAFT schema definitions are supported until the owner approves one.");
        return definition;
    }

    private static SchemaSource ParseSource(JsonElement item) => new(
        RequiredString(item, "name"),
        item.GetProperty("propertyCount").GetInt32(),
        item.GetProperty("relationCount").GetInt32(),
        item.GetProperty("views").EnumerateArray().Select(ParseView).ToList(),
        item.GetProperty("relations").EnumerateArray().Select(ParseRelation).ToList(),
        IsAssumption(item.GetProperty("properties")));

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
            officialType,
            IsAssumption(item.GetProperty("config")));
    }

    private static SchemaRelation ParseRelation(JsonElement item)
    {
        if (item.TryGetProperty("property", out var property))
        {
            return new SchemaRelation(
                property.GetString()!,
                RequiredString(item, "target"),
                RequiredString(item, "syncedProperty"),
                IsFact: true,
                AssumptionCount: 0);
        }
        return new SchemaRelation(
            Property: "",
            Target: "",
            SyncedProperty: "",
            IsFact: false,
            AssumptionCount: item.GetProperty("count").GetInt32());
    }

    private static bool IsAssumption(JsonElement item) =>
        item.TryGetProperty("status", out var status) &&
        string.Equals(status.GetString(), "ASSUMPTION", StringComparison.Ordinal);

    private static string RequiredString(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String &&
        !string.IsNullOrWhiteSpace(value.GetString())
            ? value.GetString()!
            : throw new InvalidOperationException($"The schema draft is missing '{name}'.");

    public int AssumptionItemCount =>
        GlobalAssumptions.Count +
        (AutoIncrementIdCount > 0 ? 1 : 0) +
        Sources.Count(source => source.PropertiesAreAssumption) +
        Sources.Sum(source => source.Relations.Where(relation => !relation.IsFact).Sum(relation => 1)) +
        Sources.Sum(source => source.Views.Count(view => view.ConfigIsAssumption || view.OfficialType is not null));
}

public sealed record SchemaSource(
    string Name,
    int PropertyCount,
    int RelationCount,
    IReadOnlyList<SchemaView> Views,
    IReadOnlyList<SchemaRelation> Relations,
    bool PropertiesAreAssumption);

public sealed record SchemaView(
    string Name,
    string ReportedType,
    int FilterCount,
    int SortCount,
    bool MapsToDefaultView,
    string? OfficialType,
    bool ConfigIsAssumption);

public sealed record SchemaRelation(
    string Property,
    string Target,
    string SyncedProperty,
    bool IsFact,
    int AssumptionCount);

public sealed record SchemaAssumption(string Id, string Reason);
