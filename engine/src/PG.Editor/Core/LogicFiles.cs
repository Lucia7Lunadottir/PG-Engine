using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace PG.Editor.Core;

/// <summary>
/// Графы «Логика» на диске (*.pglogic) и ошибки сборки их C# (перенос с editor core/logic/files.py и errors.py).
/// Рядом при сохранении пишется собранный компонент Scripts/Logic/Имя.cs.
/// </summary>
public static partial class LogicFiles
{
    public const string Suffix = ".pglogic", Section = "logic", Folder = "Scripts/Logic";
    public const int Format = 1;

    /// <summary>С чего начинается новая логика: каждый кадр поворачивать объект — сразу видно, что работает.</summary>
    public static JsonObject Starter(SchemaRules rules)
    {
        var nodes = new JsonObject();
        string Put(string kind, double x, double y)
        {
            var item = Document.NewId();
            nodes[item] = new JsonObject { ["type"] = kind, ["x"] = x, ["y"] = y, ["values"] = SchemaRules.DefaultsOf(rules.Node(Section, kind)?["fields"] as JsonObject ?? []) };
            return item;
        }
        var update = Put("OnUpdate", 0.0, 0.0);
        var turn = Put("Turn", 260.0, 0.0);
        nodes[Document.NewId()] = new JsonObject { ["type"] = "link", ["from"] = new JsonArray(update, "Do"), ["to"] = new JsonArray(turn, "Do") };
        return nodes;
    }

    public static JsonObject Load(string path, IRecordRules rules) => GraphFiles.Read(path, Section, rules).Nodes;

    public static void Save(string path, JsonObject nodes) => GraphFiles.Write(path, nodes, Format);

    /// <summary>Куда пишется собранный C# графа: «Logic/Door.pglogic» → Scripts/Logic/Door.cs.</summary>
    public static string CodePath(string project, string key) => Path.Combine(project, Folder, ComponentRename.NameOf(Path.GetFileNameWithoutExtension(key)) + ".cs");

    /// <summary>Другие графы проекта, которые собрались бы в тот же компонент (то же имя в другой папке).</summary>
    public static List<string> Namesakes(string project, string key, bool anyKey = false)
    {
        var mine = CodePath(project, key);
        return [.. Directory.EnumerateFiles(project, "*" + Suffix, SearchOption.AllDirectories).Select(p => Path.GetRelativePath(project, p).Replace('\\', '/'))
            .Where(k => (anyKey || k != key.Replace('\\', '/')) && CodePath(project, k) == mine).Order(StringComparer.Ordinal)];
    }

    /// <summary>Собранные C# «Логики», чьих графов больше нет: [(путь .cs, граф из заголовка)].</summary>
    public static List<(string Code, string Key)> Orphans(string project)
    {
        var found = new List<(string, string)>();
        var folder = Path.Combine(project, Folder);
        if (!Directory.Exists(folder)) return found;
        foreach (var path in Directory.EnumerateFiles(folder, "*.cs").Order(Records.PathOrder))
        {
            string text;
            try { text = File.ReadAllText(path); }
            catch (IOException) { continue; }
            if (SourceOf(text) is { } key && key.EndsWith(Suffix) && !File.Exists(Path.Combine(project, key)) && Namesakes(project, key, anyKey: true).Count == 0)
                found.Add((path, key));
        }
        return found;
    }

    // --- ошибки сборки: строка C# → узел графа ----------------------------------------------------
    [GeneratedRegex(@"// @(\S+)\s*$")]
    private static partial Regex Mark();

    [GeneratedRegex(@"^// Собрано из графа «Логика» (\S+\.pglogic)")]
    private static partial Regex Source();

    [GeneratedRegex(@"^    (public |private |static )*[\w<>\[\]]+ \w+\(")]
    private static partial Regex Header();

    [GeneratedRegex(@"^(?<file>.+?\.cs):(?<line>\d+)\s+(?<text>.+)$")]
    private static partial Regex Problem();

    /// <summary>Какой граф собран в этот файл: «Logic/Door.pglogic»; null — файл не из «Логики».</summary>
    public static string? SourceOf(string text)
    {
        var first = text.Length > 0 ? text.Split('\n')[0].TrimEnd('\r') : "";
        return Source().Match(first) is { Success: true } m ? m.Groups[1].Value : null;
    }

    /// <summary>Номер узла для строки line (с 1): метка на ней, иначе ближайшая выше в том же методе; у заголовка метода — ниже.</summary>
    public static string? NodeAt(string text, int line)
    {
        var lines = text.Split('\n').Select(l => l.TrimEnd('\r')).ToList();
        if (text.EndsWith('\n')) lines.RemoveAt(lines.Count - 1);
        if (line < 1 || line > lines.Count) return null;
        int at = line - 1;
        if (Mark().Match(lines[at]) is { Success: true } here) return here.Groups[1].Value;
        int step = Header().IsMatch(lines[at]) ? 1 : -1;
        for (int i = at + step; step > 0 ? i < lines.Count : i > -1; i += step)
        {
            if (Mark().Match(lines[i]) is { Success: true } m) return m.Groups[1].Value;
            if (step < 0 && Header().IsMatch(lines[i])) break;
        }
        return null;
    }

    /// <summary>«Scripts/Logic/Door.cs:12  текст (CS0103)» → (файл, строка, текст); null — не такая строка.</summary>
    public static (string File, int Line, string Text)? Parse(string problem) =>
        Problem().Match(problem.Trim()) is { Success: true } m ? (m.Groups["file"].Value, int.Parse(m.Groups["line"].Value), m.Groups["text"].Value.Trim()) : null;
}
