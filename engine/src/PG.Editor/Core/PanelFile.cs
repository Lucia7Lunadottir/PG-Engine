using System.Text.Json.Nodes;
using System.Xml;
using System.Xml.Linq;

namespace PG.Editor.Core;

/// <summary>Что в файле панели не так, по-человечески.</summary>
public sealed class PanelException(string message) : Exception(message);

/// <summary>
/// Своя панель редактора: файл .pgpanel (XML, как UXML) — перенос с editor core/assets/panel_file.py. Только чтение,
/// без окон; файл ничего не запускает сам: команды выполняются, только когда человек нажал кнопку.
/// </summary>
public static class PanelFile
{
    public const string Suffix = ".pgpanel";
    private const int Limit = 1 << 20;

    /// <summary>Элемент → (обязательные свойства, необязательные).</summary>
    public static readonly IReadOnlyDictionary<string, (string[] Needed, string[] Extra)> Elements = new Dictionary<string, (string[], string[])>
    {
        ["Panel"] = ([], ["title"]), ["Row"] = ([], []), ["Column"] = ([], []), ["Foldout"] = (["title"], ["open"]), ["Label"] = (["text"], []),
        ["Title"] = (["text"], []), ["Button"] = (["text", "run"], ["hint"]), ["Field"] = (["component", "name"], ["label"]), ["Separator"] = ([], []), ["Space"] = ([], []),
    };
    private static readonly string[] Common = ["style", "class"];

    public const string Template = """
        <!-- Моя панель. Сохрани файл, и она сразу обновится. Подсказка: docs/PANELS.md -->
        <Panel title="Моя панель">
          <Title text="Создать"/>
          <Row>
            <Button text="Куб" run="create preset=cube"/>
            <Button text="Герой" run="create preset=hero3 name=Герой"/>
          </Row>
          <Separator/>
          <Title text="Выделенный объект"/>
          <Field component="Transform" name="Position"/>
          <Field component="Light" name="Intensity"/>
          <Button text="Поставить в ноль" run="set id=$selected component=Transform field=Position value=[0,0,0]"/>
        </Panel>

        """;

    public sealed record Node(string Kind, Dictionary<string, string> Values, List<Node> Children);

    public static Node Parse(string text)
    {
        if (text.Length > Limit) throw new PanelException("файл слишком большой");
        XElement root;
        try
        {
            root = XElement.Parse(text, LoadOptions.SetLineInfo);
        }
        catch (XmlException e)
        {
            throw new PanelException($"строка {e.LineNumber}: {e.Message}");
        }
        if (root.Name.LocalName != "Panel") throw new PanelException("снаружи должен быть <Panel>");
        return NodeOf(root);
    }

    private static Node NodeOf(XElement element)
    {
        var tag = element.Name.LocalName;
        if (!Elements.TryGetValue(tag, out var spec)) throw new PanelException($"нет такого элемента <{tag}>; есть: {string.Join(", ", Elements.Keys)}");
        foreach (var name in spec.Needed)
            if (element.Attribute(name) is null) throw new PanelException($"у <{tag}> не хватает {name}=\"…\"");
        foreach (var a in element.Attributes())
            if (!spec.Needed.Concat(spec.Extra).Concat(Common).Contains(a.Name.LocalName)) throw new PanelException($"у <{tag}> не бывает {a.Name.LocalName}");
        return new Node(tag, element.Attributes().ToDictionary(a => a.Name.LocalName, a => a.Value), [.. element.Elements().Select(NodeOf)]);
    }

    /// <summary>[(команда, значения)] из «create preset=cube; play». $selected — выделенный объект, $each — по разу на каждый.</summary>
    public static List<(string Name, JsonObject Values)> Commands(string text, IReadOnlyList<string> selected)
    {
        var result = new List<(string, JsonObject)>();
        foreach (var line in text.Replace("\n", ";").Split(';').Select(p => p.Trim()).Where(p => p.Length > 0))
        {
            var words = Split(line);
            if (line.Contains("$selected") && selected.Count == 0) throw new PanelException("сначала выдели объект");
            IEnumerable<string> targets = line.Contains("$each") ? selected : selected.Count > 0 ? [selected[^1]] : [""];
            foreach (var target in targets)
            {
                var values = new JsonObject();
                foreach (var pair in words.Skip(1))
                {
                    int sign = pair.IndexOf('=');
                    if (sign < 0) throw new PanelException($"{pair}: нужно имя=значение");
                    var (key, value) = (pair[..sign], pair[(sign + 1)..]);
                    values[key] = value is "$selected" or "$each" ? target : ValueOf(value);
                }
                result.Add((words[0], values));
            }
        }
        return result;
    }

    private static JsonNode? ValueOf(string text)
    {
        try { return JsonNode.Parse(text); }
        catch (System.Text.Json.JsonException) { return text; }
    }

    /// <summary>Слова строки как shlex.split: пробелы делят, кавычки склеивают.</summary>
    private static List<string> Split(string line)
    {
        var words = new List<string>();
        var word = new System.Text.StringBuilder();
        char? quote = null;
        bool any = false;
        foreach (var c in line)
        {
            if (quote is { } q)
            {
                if (c == q) quote = null;
                else word.Append(c);
            }
            else if (c is '"' or '\'') { quote = c; any = true; }
            else if (char.IsWhiteSpace(c))
            {
                if (word.Length > 0 || any) words.Add(word.ToString());
                word.Clear();
                any = false;
            }
            else word.Append(c);
        }
        if (quote is not null) throw new PanelException($"{line}: No closing quotation");
        if (word.Length > 0 || any) words.Add(word.ToString());
        return words;
    }
}
