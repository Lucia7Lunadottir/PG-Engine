using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace PG.Editor.Core;

/// <summary>
/// Настройки проекта: файл Settings.pgsettings (перенос с editor core/project_settings.py). Что бывает — struct с
/// [SettingsPage("project/…")] в PG.Game/Settings. Испорченный или отсутствующий файл — обычные значения: игра важнее.
/// </summary>
public static class ProjectSettings
{
    public const string File = "Settings.pgsettings";

    public static JsonObject Load(SchemaRules rules, string? project)
    {
        var raw = project is null ? new JsonObject() : ProjectJson.Read(Path.Combine(ProjectLayout.SettingsOf(project), File));
        if (project is not null && !raw.ContainsKey("Game")) raw["Game"] = Before(project);
        var result = new JsonObject();
        foreach (var (page, fields) in rules.SettingsPages)
        {
            var values = SchemaRules.Fill(raw[page], fields);
            var kept = new JsonObject();
            foreach (var (name, node) in fields)
            {
                var field = node!.Map();
                var kind = Records.Text(field["kind"]);
                if (kind is "header" or "button") continue;
                var value = values[name];
                if (kind == "enum" && !(field["options"] as JsonArray ?? []).Any(o => JsonNode.DeepEquals(o, value))) value = field["default"];
                else if (kind == "float")
                {
                    double v = Section.Number(value)!.Value, low = Section.Number(field["min"]) ?? -1e6, high = Section.Number(field["max"]) ?? 1e6;
                    // min(max, max(min, v)): из равных — первый, как у Python
                    var atLeast = low >= v ? field["min"] ?? JsonValue.Create(-1e6) : value;
                    value = high <= Section.Number(atLeast)! ? field["max"] ?? JsonValue.Create(1e6) : atLeast;
                }
                kept[name] = value?.DeepClone();
            }
            result[page] = kept;
        }
        if (project is not null && result["Game"] is JsonObject game)
        {
            var name = (Records.Text(game["Name"]) ?? "").Trim();
            game["Name"] = name.Length > 0 ? name : Path.GetFileName(ProjectLayout.Root(project));
        }
        return result;
    }

    /// <summary>До 09.12.2026 название, автор, версия и значок лежали в файле сборки.</summary>
    private static JsonObject Before(string project)
    {
        var old = ProjectJson.Read(Path.Combine(ProjectLayout.SettingsOf(project), BuildSettings.File));
        var result = new JsonObject();
        foreach (var name in new[] { "Name", "Company", "Version", "Icon" })
            if (old.ContainsKey(name.ToLowerInvariant())) result[name] = old[name.ToLowerInvariant()]?.DeepClone();
        return result;
    }

    public static void Save(string project, JsonObject values) => ProjectJson.Write(Path.Combine(ProjectLayout.SettingsOf(project), File), values);
}

/// <summary>Профили сборки игры: ProjectSettings/Build.pgbuild — что из проекта едет в сборку (перенос с editor core/build_settings.py).</summary>
public static partial class BuildSettings
{
    public const string File = "Build.pgbuild", Linux = "linux-x64", Windows = "win-x64", Editor = "PG_EDITOR";
    public static readonly string[] Targets = [Linux, Windows];
    public static readonly IReadOnlyDictionary<string, string> Titles = new Dictionary<string, string> { [Linux] = "Linux", [Windows] = "Windows" };
    public static readonly IReadOnlyDictionary<string, string> SystemDefines = new Dictionary<string, string> { [Linux] = "PG_LINUX", [Windows] = "PG_WINDOWS" };
    public static readonly (int, int)[] Sizes = [(1280, 720), (1280, 800), (1920, 1080), (2560, 1440), (3840, 2160)];

    /// <summary>Профиль по умолчанию; defines — Scripting Defines через «;».</summary>
    public static JsonObject Profile() => (JsonObject)JsonNode.Parse("""
        {"title": "Linux", "target": "linux-x64", "folder": "", "scenes": [], "defines": "", "fullscreen": true, "width": 1920, "height": 1080,
         "vsync": true, "background": false, "protect": true, "graphics": ["Vulkan"], "auto_graphics": true, "strip": true}
        """)!;

    /// <summary>Графический API: у Linux — только Vulkan; Direct3D у Windows (шейдеры соберутся у игрока). «Автоматически» — все API системы.</summary>
    public static readonly IReadOnlyDictionary<string, string[]> Graphics = new Dictionary<string, string[]> { [Linux] = ["Vulkan"], [Windows] = ["Vulkan", "Direct3D11", "Direct3D12"] };
    public static readonly IReadOnlyDictionary<string, string[]> AutoGraphics = new Dictionary<string, string[]> { [Linux] = ["Vulkan"], [Windows] = ["Direct3D11", "Direct3D12", "Vulkan"] };

    /// <summary>Это нужно, чтобы делать игру, а не чтобы играть.</summary>
    private static readonly string[] Sources = [".cs", ".blend", ".blend1", ".psd", ".kra", ".xcf", ".pgpanel", ".csproj", ".slnx"];
    private static readonly string[] Workshop = ["Scripts", "Editor"];

    private static string Kind(JsonNode? n) => n switch
    {
        null => "none", JsonObject => "dict", JsonArray => "list",
        JsonValue v => v.GetValueKind() switch
        {
            System.Text.Json.JsonValueKind.String => "str",
            System.Text.Json.JsonValueKind.True or System.Text.Json.JsonValueKind.False => "bool",
            System.Text.Json.JsonValueKind.Number => v.ToJsonString().IndexOfAny(['.', 'e', 'E']) < 0 ? "int" : "float",
            _ => "none",
        },
        _ => "none",
    };

    /// <summary>(профили, номер выбранного). Испорченный или отсутствующий файл — один обычный профиль.</summary>
    public static (List<JsonObject> Profiles, int Active) LoadProfiles(string project)
    {
        var raw = ProjectJson.Read(Path.Combine(ProjectLayout.SettingsOf(project), File));
        var items = raw["profiles"] is JsonArray many ? many.OfType<JsonObject>().ToList() : [];
        var result = new List<JsonObject>();
        foreach (var item in items.Count > 0 ? items : [raw.ContainsKey("profiles") ? new JsonObject() : raw])       // прежний файл — сам профиль
        {
            var profile = ProfileOf(project, item);
            profile["title"] = FreeTitle((string)profile["title"]!, result.Select(p => (string)p["title"]!));
            result.Add(profile);
        }
        var titles = result.Select(p => (string)p["title"]!).ToList();
        return (result, Records.Text(raw["active"]) is { } active && titles.Contains(active) ? titles.IndexOf(active) : 0);
    }

    private static JsonObject ProfileOf(string project, JsonObject raw)
    {
        var values = new JsonObject();
        foreach (var (k, v) in Profile()) values[k] = Kind(raw[k]) == Kind(v) && raw.ContainsKey(k) ? raw[k]!.DeepClone() : v!.DeepClone();
        if (!Targets.Contains((string)values["target"]!)) values["target"] = Linux;
        if (raw["graphics"] is JsonValue g && g.TryGetValue<string>(out var one))               // прежний профиль: один API, выбранный руками
        {
            values["graphics"] = new JsonArray(one);
            values["auto_graphics"] = false;
        }
        values["graphics"] = new JsonArray([.. GraphicsOrder(values).Select(x => (JsonNode)x)]);
        var title = raw.ContainsKey("title") ? ((string)values["title"]!).Trim() : "";
        values["title"] = title.Length > 0 ? title : Titles[(string)values["target"]!];
        if (((string)values["folder"]!).Length == 0) values["folder"] = Path.Combine(ProjectLayout.Root(project), "Build");
        values["defines"] = string.Join(";", Defines((string)values["defines"]!));
        var known = AllScenes(project);
        var chosen = (values["scenes"] as JsonArray ?? []).Select(Records.Text).OfType<string>().Where(known.Contains).ToList();
        values["scenes"] = new JsonArray([.. (chosen.Count > 0 ? chosen : known.Take(1)).Select(s => (JsonNode)s)]);
        return values;
    }

    /// <summary>API сборки по порядку: первый — главный, следующие — запасные. Чужие системе выпадают; пусто — Vulkan.</summary>
    public static List<string> GraphicsOrder(JsonObject values)
    {
        var target = (string)values["target"]!;
        if (values["auto_graphics"] is not JsonValue a || !a.TryGetValue<bool>(out var auto) || auto) return [.. AutoGraphics[target]];
        var chosen = (values["graphics"] as JsonArray ?? []).Select(Records.Text).OfType<string>().Distinct().Where(Graphics[target].Contains).ToList();
        return chosen.Count > 0 ? chosen : ["Vulkan"];
    }

    public static void SaveProfiles(string project, IReadOnlyList<JsonObject> profiles, int active) =>
        ProjectJson.Write(Path.Combine(ProjectLayout.SettingsOf(project), File),
            new JsonObject { ["active"] = profiles[active]["title"]!.DeepClone(), ["profiles"] = new JsonArray([.. profiles.Select(p => (JsonNode)p.DeepClone())]) });

    /// <summary>«Демо», «Демо 2»…: у каждого профиля своя папка сборки.</summary>
    public static string FreeTitle(string title, IEnumerable<string> taken)
    {
        var used = taken.ToHashSet();
        var result = title;
        for (int number = 2; used.Contains(result); number++) result = $"{title} {number}";
        return result;
    }

    [GeneratedRegex(@"[;,\s]+")]
    private static partial Regex Separators();

    [GeneratedRegex(@"^[^\W\d]\w*$")]
    private static partial Regex Word();

    /// <summary>Scripting Defines списком. Что не годится в имена, пропускаем.</summary>
    public static List<string> Defines(string text) => [.. Separators().Split(text).Where(w => Word().IsMatch(w)).Distinct()];

    public static List<string> AllScenes(string project) =>
        [.. Files(project).Where(p => Path.GetExtension(p) == ".pgscene").Select(p => Path.GetRelativePath(project, p).Replace('\\', '/')).Order(StringComparer.Ordinal)];

    /// <summary>Все файлы проекта, которые нужны игре: обход папками по порядку, без скрытого, кода и исходников.</summary>
    public static IEnumerable<string> Files(string project)
    {
        IEnumerable<string> Walk(string folder, bool top)
        {
            foreach (var name in Directory.EnumerateFiles(folder).Select(Path.GetFileName).Order(StringComparer.Ordinal))
                if (!name!.StartsWith('.') && !Sources.Any(s => name.EndsWith(s, StringComparison.OrdinalIgnoreCase))) yield return Path.Combine(folder, name);
            foreach (var name in Directory.EnumerateDirectories(folder).Select(Path.GetFileName).Order(StringComparer.Ordinal))
                if (!name!.StartsWith('.') && !(top && Workshop.Contains(name)))
                    foreach (var f in Walk(Path.Combine(folder, name), false)) yield return f;
        }
        return Walk(project, true);
    }

    /// <summary>Имя, которое годится для файла на любой системе.</summary>
    public static string SafeName(string name)
    {
        var safe = new string([.. name.Select(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '_' ? c : '_')]).Trim();
        return safe.Length > 0 ? safe : "Game";
    }

    /// <summary>Куда ляжет сборка: «Моя игра Linux», «Моя игра Демо».</summary>
    public static string Place(JsonObject values) => Path.Combine((string)values["folder"]!, $"{SafeName((string)values["name"]!)} {SafeName((string)values["title"]!)}");

    /// <summary>Это прошлая сборка: её можно заменить. Чужую папку трогать нельзя.</summary>
    public static bool IsOurs(string folder) =>
        !Directory.Exists(folder) || !Directory.EnumerateFileSystemEntries(folder).Any()
        || new[] { "Game.json", "Game.pgpack" }.Any(n => System.IO.File.Exists(Path.Combine(folder, "Data", n))) && System.IO.File.Exists(Path.Combine(folder, "Engine", "PG.EditorHost.dll"));
}
