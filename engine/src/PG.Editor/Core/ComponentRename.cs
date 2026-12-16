using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace PG.Editor.Core;

/// <summary>
/// Переименовать компонент из своего скрипта или «Логики» — и всё, что его называет (перенос с editor
/// core/component_rename.py; её 12.12: «переименование нужно»). Компонент зовётся по имени: Mover на объекте, событие
/// «Mover.Jump», дорожка клипа «Lamp/Mover.Speed», узлы «Логики» (поле Component, Logic), список выключенных (off).
/// </summary>
public static partial class ComponentRename
{
    /// <summary>Где бывают имена компонентов: файлы со ссылками (asset_meta.LINKING) и клипы, графы «Логики».</summary>
    public static readonly string[] Files = [".pgscene", ".pgprefab", ".pgdata", ".pgmat", ".pgshader", ".pgvfx", ".pgcontroller", ".pgtimeline", ".meta", ".pganim", ".pglogic"];

    /// <summary>Поля узлов «Логики», где имя компонента — значение целиком.</summary>
    private static readonly string[] NamedBy = ["Component", "Logic"];

    /// <summary>«Mover.Jump», «Arm/Lamp/Mover.Speed» — но не «Mover.cs».</summary>
    [GeneratedRegex(@"^((?:[^/]+/)*)(\w+)\.([A-Z]\w*)$")]
    private static partial Regex Code();

    /// <summary>Объявление компонента в скрипте: struct Имя : … IComponent (script_files.DECLARED).</summary>
    [GeneratedRegex(@"\bstruct\s+(\w+)\s*:\s*[^{]*\bIComponent\b")]
    public static partial Regex Declared();

    /// <summary>Копия данных, где компонент old зовётся fresh. key — под каким ключом лежит value.</summary>
    public static JsonNode? Renamed(JsonNode? value, string old, string fresh, string key = "")
    {
        switch (value)
        {
            case JsonObject map:
                var result = new JsonObject();
                foreach (var (k, v) in map)
                {
                    var name = k == old && key == "components" ? fresh : k;
                    var renamed = Renamed(v, old, fresh, k);
                    result[name] = renamed;                 // как у словаря Python: тот же ключ — значение позже, место первое
                }
                return result;
            case JsonArray list:
                return new JsonArray([.. list.Select(v => Renamed(v, old, fresh, key))]);
            case JsonValue v when v.TryGetValue<string>(out var text):
                if (text == old && (NamedBy.Contains(key) || key == "off")) return fresh;
                if (Code().Match(text) is { Success: true } m && m.Groups[2].Value == old) return $"{m.Groups[1].Value}{fresh}.{m.Groups[3].Value}";
                return v.DeepClone();
            default:
                return value?.DeepClone();
        }
    }

    /// <summary>Файлы проекта, где компонент называется, — поправить (запись как у Python). Возвращает изменённые.</summary>
    public static List<string> RenameInFiles(string project, string old, string fresh, IReadOnlyCollection<string>? skip = null)
    {
        var changed = new List<string>();
        foreach (var path in Directory.EnumerateFiles(project, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(project, path);
            if (!Files.Contains(Path.GetExtension(path)) || skip?.Contains(path) == true || relative.Split(Path.DirectorySeparatorChar).Any(p => p.StartsWith('.'))) continue;
            JsonNode? before;
            try
            {
                before = JsonNode.Parse(File.ReadAllText(path));
            }
            catch (Exception e) when (e is IOException or System.Text.Json.JsonException or System.Text.DecoderFallbackException)
            {
                continue;
            }
            var after = Renamed(before, old, fresh);
            if (PyJson.Write(before) == PyJson.Write(after)) continue;
            var temporary = path + ".saving";
            File.WriteAllText(temporary, PyJson.Write(after), new System.Text.UTF8Encoding(false));
            File.Move(temporary, path, overwrite: true);
            changed.Add(path);
        }
        return changed;
    }

    /// <summary>Имя файла → имя компонента C#: буквы, цифры, _; не с цифры («3d» → «Logic3d») (logic/names.name_of).</summary>
    public static string NameOf(string text)
    {
        var clean = Regex.Replace(text, @"\W", "");
        if (clean.Length == 0) clean = "Logic";
        return char.IsDigit(clean[0]) ? "Logic" + clean : clean;
    }

    /// <summary>«struct Old» → «struct New» в самом скрипте (и «public Old(» у конструктора). true — поменяли.</summary>
    public static bool RenameDeclaration(string path, string old, string fresh)
    {
        var text = File.ReadAllText(path);
        var fixedText = Regex.Replace(text, $@"\bstruct\s+{Regex.Escape(old)}\b", $"struct {fresh}");
        fixedText = Regex.Replace(fixedText, $@"\bpublic\s+{Regex.Escape(old)}\s*\(", $"public {fresh}(");
        if (fixedText == text) return false;
        File.WriteAllText(path, fixedText);
        return true;
    }

    /// <summary>Переименованный файл → (старое имя компонента, новое) или null: .cs с таким компонентом или граф .pglogic.</summary>
    public static (string Old, string New)? Names(string oldPath, string newPath)
    {
        string oldStem = Path.GetFileNameWithoutExtension(oldPath), newStem = Path.GetFileNameWithoutExtension(newPath), ext = Path.GetExtension(newPath);
        if (Path.GetExtension(oldPath) != ext || oldStem == newStem) return null;
        if (ext == ".pglogic")
        {
            var (o, n) = (NameOf(oldStem), NameOf(newStem));
            return o != n ? (o, n) : null;
        }
        if (ext == ".cs" && Declares(newPath, oldStem) && Regex.IsMatch(newStem, @"^[A-Za-z_]\w*$")) return (oldStem, newStem);
        return null;
    }

    /// <summary>Скрипт объявляет компонент с именем своего (прежнего) файла.</summary>
    private static bool Declares(string path, string name)
    {
        try
        {
            return Declared().Matches(File.ReadAllText(path)).Any(m => m.Groups[1].Value == name);
        }
        catch (IOException)
        {
            return false;
        }
    }
}
