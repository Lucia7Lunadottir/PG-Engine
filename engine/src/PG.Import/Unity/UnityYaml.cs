using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace PG.Import.Unity;

/// <summary>
/// Текстовые файлы Unity: префабы, сцены, материалы. Понимает только тот YAML, который пишет сама Unity:
/// словари, списки, строки и «{fileID: 1, guid: abc}». Запись — JsonObject: ключи по порядку, значения — строки,
/// словари и списки (числа тоже строками — как в файле; перевести — <see cref="Number"/>).
/// Python-предшественник: editor/pg_editor/core/unity/unity_yaml.py.
/// </summary>
public static partial class UnityYaml
{
    [GeneratedRegex(@"^--- !u!(\d+) &(-?\d+)[^\n]*\n[^\n]*\n", RegexOptions.Multiline)]
    private static partial Regex DocumentMark();

    [GeneratedRegex(@"\\(x[0-9A-Fa-f]{2}|u[0-9A-Fa-f]{4}|U[0-9A-Fa-f]{8}|.)", RegexOptions.Singleline)]
    private static partial Regex Escape();

    [GeneratedRegex(@"(?<!\\)""")]
    private static partial Regex Quote();

    private static readonly Dictionary<char, string> Escapes = new()
    {
        ['n'] = "\n", ['t'] = "\t", ['r'] = "\r", ['"'] = "\"", ['\\'] = "\\", ['/'] = "/", ['0'] = "\0", [' '] = " ",
    };

    /// <summary>Одна запись файла: (вид — номер класса Unity, запись).</summary>
    public readonly record struct Document(string Kind, JsonNode Body);

    /// <summary>{номер записи: (вид, запись)}; kinds — только эти виды, остальные не разбираются.</summary>
    public static Dictionary<string, Document> Documents(string text, params string[] kinds)
    {
        var marks = DocumentMark().Matches(text);
        var result = new Dictionary<string, Document>();
        for (int n = 0; n < marks.Count; n++)
        {
            var mark = marks[n];
            if (kinds.Length > 0 && !kinds.Contains(mark.Groups[1].Value)) continue;
            int end = n + 1 < marks.Count ? marks[n + 1].Index : text.Length;
            result[mark.Groups[2].Value] = new Document(mark.Groups[1].Value, Parse(text[(mark.Index + mark.Length)..end]));
        }
        return result;
    }

    private readonly record struct Row(int Indent, bool Item, string? Key, string Value);

    /// <summary>Одна запись Unity: словари, списки и строки.</summary>
    public static JsonNode Parse(string text)
    {
        var rows = Rows(text).ToList();
        if (rows.Count == 0) return new JsonObject();
        return Block(rows, 0, rows[0].Indent).Value;
    }

    private static (JsonNode Value, int Next) Block(List<Row> rows, int at, int indent)
    {
        if (!rows[at].Item) return Mapping(rows, at, indent);
        var result = new JsonArray();
        while (at < rows.Count && rows[at].Indent == indent && rows[at].Item)
        {
            JsonNode value;
            if (rows[at].Key is null) (value, at) = (Inline(rows[at].Value), at + 1);
            else (value, at) = Mapping(rows, at, indent);
            result.Add(value);
        }
        return (result, at);
    }

    private static (JsonNode Value, int Next) Mapping(List<Row> rows, int at, int indent)
    {
        var result = new JsonObject();
        bool first = true;
        while (at < rows.Count && rows[at].Indent == indent && (first || !rows[at].Item) && rows[at].Key is not null)
        {
            var (_, _, key, value) = rows[at];
            at++;
            first = false;
            if (value.Length > 0) result[key!] = Inline(value);
            else if (at < rows.Count && (rows[at].Indent > indent || rows[at].Indent == indent + 2 && rows[at].Item))
            {
                (var inner, at) = Block(rows, at, rows[at].Indent);
                result[key!] = inner;
            }
            else result[key!] = "";
            while (at < rows.Count && rows[at].Indent > indent && !(rows[at].Item && rows[at].Indent == indent))
                at++;               // продолжение длинной строки
        }
        return (result, at);
    }

    /// <summary>«{fileID: 1, guid: abc}» → словарь; «[]» — пустой список; остальное — строкой.</summary>
    private static JsonNode Inline(string text)
    {
        text = text.Trim();
        if (text.StartsWith('{') && text.EndsWith('}'))
        {
            var pairs = new JsonObject();
            foreach (var part in text[1..^1].Split(','))
            {
                int colon = part.IndexOf(':');
                if (colon >= 0) pairs[part[..colon].Trim()] = part[(colon + 1)..].Trim();
            }
            return pairs;
        }
        if (text.Length > 1 && text.StartsWith('"') && text.EndsWith('"')) return Quoted(text[1..^1]);
        if (text.Length > 1 && text.StartsWith('\'') && text.EndsWith('\'')) return text[1..^1].Replace("''", "'");
        return text == "[]" ? new JsonArray() : text.Trim('\'', '"');
    }

    /// <summary>Строка в двойных кавычках: \n, \xA9, \u0410 и прочие.</summary>
    private static string Quoted(string body) => Escape().Replace(body, m =>
    {
        var e = m.Groups[1].Value;
        bool isCode = e[0] is 'x' or 'u' or 'U' && e.Length > 1;          // «©» Unity пишет как \xA9, русские буквы — как \u0410
        if (isCode) return char.ConvertFromUtf32(int.Parse(e[1..], NumberStyles.HexNumber, CultureInfo.InvariantCulture));
        return Escapes.TryGetValue(e[0], out var plain) ? plain : e;
    });

    private static IEnumerable<Row> Rows(string text)
    {
        foreach (var line in Joined(text.Split('\n').Select(l => l.TrimEnd('\r')).ToList()))
        {
            int indent = line.Length - line.TrimStart(' ').Length;
            var body = line[indent..];
            bool item = body.StartsWith("- ", StringComparison.Ordinal);
            while (body.StartsWith("- ", StringComparison.Ordinal)) (indent, body) = (indent + 2, body[2..]);
            int colon = body.IndexOf(':');
            if (colon >= 0 && (colon + 1 == body.Length || body[colon + 1] == ' ') && !body.StartsWith('{'))
                yield return new Row(indent, item, body[..colon], body[(colon + 1)..].Trim());
            else if (body.Length > 0)
                yield return new Row(indent, item, null, body);
        }
    }

    /// <summary>
    /// Unity переносит длинное значение на следующие строки, глубже отступом: склеить обратно.
    /// В кавычках перенос — пробел, пустая строка — перевод строки, как в YAML.
    /// </summary>
    private static List<string> Joined(List<string> lines)
    {
        var result = new List<string>();
        int n = 0;
        while (n < lines.Count)
        {
            var line = lines[n];
            int indent = Indent(line);
            var body = line[indent..];
            while (body.StartsWith("- ", StringComparison.Ordinal)) (indent, body) = (indent + 2, body[2..]);
            int colon = body.IndexOf(':');
            var value = colon >= 0 ? body[(colon + 1)..].Trim() : "";
            n++;
            if (colon >= 0 && value.Length > 0 && !body.StartsWith('{'))
            {
                var parts = new List<string> { line };
                while (n < lines.Count && (lines[n].Trim().Length > 0 && Indent(lines[n]) > indent
                       || lines[n].Trim().Length == 0 && (value.StartsWith('"') || value.StartsWith('\'')) && Open(string.Join(" ", parts))))
                {
                    parts.Add(lines[n].Trim().Length == 0 ? "\n" : lines[n].Trim());
                    n++;
                }
                bool backslash = parts[0].TrimEnd().EndsWith('\\');
                var joined = new StringBuilder(parts[0]);
                foreach (var p in parts.Skip(1))
                    joined.Append(backslash ? p : p != "\n" ? " " + p : "\\n");
                line = joined.ToString();
            }
            result.Add(line);
        }
        return result;
    }

    private static int Indent(string line) => line.Length - line.TrimStart(' ').Length;

    /// <summary>Кавычка значения ещё не закрыта.</summary>
    private static bool Open(string text)
    {
        int colon = text.IndexOf(':');
        var value = colon >= 0 ? text[(colon + 1)..].Trim() : "";
        if (value.StartsWith('"')) return Quote().Matches(value).Count % 2 == 1;
        return value.StartsWith('\'') && value.Count(c => c == '\'') % 2 == 1;
    }

    /// <summary>Число из значения; не число — fallback.</summary>
    public static double Number(JsonNode? value, double fallback = 0) =>
        value is JsonValue v && v.TryGetValue(out string? s) && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : fallback;

    /// <summary>Вектор {x: , y: , z: } → числа по именам names.</summary>
    public static double[] Vector(JsonNode? value, string names = "xyz", double fallback = 0) =>
        [.. names.Select(n => Number(value is JsonObject o ? o[n.ToString()] : null, fallback))];

    /// <summary>(номер записи, номер файла) из ссылки; нет — ("0", "").</summary>
    public static (string FileId, string Guid) Link(JsonNode? value) =>
        value is JsonObject o ? (Text(o["fileID"], "0"), Text(o["guid"], "")) : ("0", "");

    /// <summary>Строка значения; не строка — fallback.</summary>
    public static string Text(JsonNode? value, string fallback = "") => value is JsonValue v && v.TryGetValue(out string? s) ? s : fallback;
}
