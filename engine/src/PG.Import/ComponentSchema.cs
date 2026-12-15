using System.Text.Json.Nodes;

namespace PG.Import;

/// <summary>
/// Поля компонентов из описания, которое движок пишет при сборке (editor/pg_editor/data/generated/components.json) — второй
/// копии схемы нет. Нужна переводу из Unity: значения по умолчанию и починка того, что пришло.
/// </summary>
public sealed class ComponentSchema(JsonObject all)
{
    public static ComponentSchema Read(string componentsJson) => new(JsonNode.Parse(File.ReadAllText(componentsJson)) as JsonObject ?? []);

    public bool Has(string component) => all[component] is JsonObject;

    public FieldDefaults Of(string component) => new(all[component] as JsonObject ?? []);
}
