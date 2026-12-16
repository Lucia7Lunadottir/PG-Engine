using System.Text.Json.Nodes;

namespace PG.Editor.Core;

/// <summary>
/// Что ядро документа само не знает: какие бывают компоненты и узлы графов, как старые поля стали новыми.
/// Ядро чинит устройство записей (родитель, порядок, круги, провода к пропавшим узлам), а это — правила содержимого.
/// Подключаются снаружи (описания компонентов — PG.Game, узлов — PG.LogicGraph); <see cref="KeepAsIs"/> — ничего не менять.
/// </summary>
public interface IRecordRules
{
    /// <summary>Объект сцены из файла: старые составы компонентов — в новый вид (герой одним компонентом → частями).</summary>
    void Migrate(JsonObject item);

    /// <summary>Известный компонент — в новый вид и с полями по умолчанию; неизвестный — null (остаётся как был).</summary>
    JsonNode? Component(string name, JsonNode? values);

    /// <summary>Новое имя переименованного узла графа; не переименован — то же.</summary>
    string NodeType(string type);

    /// <summary>Значения полей узла по его описанию; узел неизвестен — null (значения как были).</summary>
    JsonObject? NodeValues(string section, string type, JsonNode? values);

    /// <summary>Провод цел: у узлов такие кружки есть.</summary>
    bool LinkFits(string section, JsonObject items, JsonObject link);

    /// <summary>Узел «Логики», которого нет (метод удалили, проект не собран): запомнить пустышку с кружками по его проводам.</summary>
    void UnknownNode(string section, string type, IEnumerable<string> inputs, IEnumerable<string> outputs) { }
}

/// <summary>Правила «ничего не менять»: содержимое записей — как в файле.</summary>
public sealed class KeepAsIs : IRecordRules
{
    public static KeepAsIs Rules { get; } = new();

    public void Migrate(JsonObject item) { }

    public JsonNode? Component(string name, JsonNode? values) => null;

    public string NodeType(string type) => type;

    public JsonObject? NodeValues(string section, string type, JsonNode? values) => null;

    public bool LinkFits(string section, JsonObject items, JsonObject link) => true;
}
