namespace PG.Editor.Core;

/// <summary>
/// Поиск по сцене и файлам проекта (перенос с editor core/search.py). Слова ищутся в имени и пути. «t:свет» или
/// «t:Light» — только такого типа, «-слово» — без него, «in:Models» — из этой папки.
/// </summary>
public static class Search
{
    public const string Scene = "scene", Asset = "asset";

    /// <summary>Тип файла → расширения.</summary>
    public static readonly IReadOnlyDictionary<string, string[]> FileTypes = new Dictionary<string, string[]>
    {
        ["model"] = ["glb", "gltf"], ["material"] = ["pgmat"], ["texture"] = ["png", "jpg", "jpeg", "bmp", "tga"], ["clip"] = ["anim", "pganim"],
        ["controller"] = ["pgcontroller", "controller"], ["prefab"] = ["pgprefab"], ["scene"] = ["pgscene"], ["script"] = ["cs"],
        ["audio"] = ["wav", "ogg", "mp3", "flac"], ["data"] = ["pgdata"], ["panel"] = ["pgpanel"], ["shader"] = ["pgshader", "pgsl"], ["vfx"] = ["pgvfx"], ["logic"] = ["pglogic"],
        ["lighting"] = ["pglight"], ["navigation"] = ["pgnav"], ["source"] = ["fbx", "obj", "blend", "dae", "3ds"],
        ["video"] = ["mp4", "webm", "mkv", "mov", "ogv"], ["page"] = ["html", "css", "uxml", "uss"], ["font"] = ["ttf", "otf"], ["timeline"] = ["pgtimeline"],
    };

    private static readonly Dictionary<string, string> TypeOf = FileTypes.SelectMany(t => t.Value.Select(s => (s, t.Key))).ToDictionary(p => p.s, p => p.Key);

    /// <summary>Найденное: где (Scene/Asset), id объекта или путь, имя, где лежит (папки или родители), слова для t:.</summary>
    public sealed record Found(string Where, string Key, string Name, string Place, IReadOnlyList<string> Types);

    public static IEnumerable<Found> SceneItems(Document doc)
    {
        var scene = doc.Data["scene"];
        foreach (var (id, entity) in doc.Ordered("scene"))
        {
            if (entity["folder"] is System.Text.Json.Nodes.JsonValue f && f.TryGetValue<bool>(out var folder) && folder) continue;
            var chain = new List<string>();
            for (var parent = (string?)entity["parent"]; parent is not null && scene.ContainsKey(parent) && chain.Count < 50; parent = (string?)scene[parent]!["parent"])
                chain.Insert(0, (string)scene[parent]!["name"]!);
            var types = entity["components"]!.AsObject().Select(c => c.Key).ToList();
            if (entity.ContainsKey("source")) types.Add("prefab");
            yield return new Found(Scene, id, (string)entity["name"]!, string.Join(" / ", chain), types);
        }
    }

    /// <summary>Файлы проекта (скрытые папки не смотрим); clipsOf — клипы внутри модели, отдельными строками.</summary>
    public static IEnumerable<Found> AssetItems(string project, Func<string, IEnumerable<string>>? clipsOf = null)
    {
        var paths = Directory.EnumerateFiles(project, "*", SearchOption.AllDirectories).Select(p => Path.GetRelativePath(project, p).Replace('\\', '/')).Order(StringComparer.Ordinal);
        foreach (var inside in paths)
        {
            var suffix = Path.GetExtension(inside).TrimStart('.').ToLowerInvariant();
            if (!TypeOf.TryGetValue(suffix, out var kind) || inside.Split('/').Any(p => p.StartsWith('.'))) continue;
            var folder = Path.GetDirectoryName(inside)?.Replace('\\', '/') ?? "";
            yield return new Found(Asset, inside, Path.GetFileNameWithoutExtension(inside), folder.Trim('.'), [kind, suffix]);
            if (kind == "model" && clipsOf is not null)
                foreach (var clip in clipsOf(inside))
                    yield return new Found(Asset, clip, clip[(clip.IndexOf('#') + 1)..], inside, ["clip"]);
        }
    }

    /// <summary>Насколько подходит: меньше — лучше; null — не подходит.</summary>
    public static int? Rank(Found item, string query)
    {
        var name = item.Name.ToLowerInvariant();
        var text = $"{item.Name} {item.Place} {(item.Where == Asset ? item.Key : "")}".ToLowerInvariant();
        int score = 0;
        foreach (var word in query.ToLowerInvariant().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            if (word.StartsWith("t:"))
            {
                if (!item.Types.Any(t => t.ToLowerInvariant().StartsWith(word[2..]))) return null;
            }
            else if (word.StartsWith("in:"))
            {
                if (!item.Place.ToLowerInvariant().Contains(word[3..])) return null;
            }
            else if (word.StartsWith('-') && word.Length > 1)
            {
                if (text.Contains(word[1..])) return null;
            }
            else if (!text.Contains(word)) return null;
            else score += name == word ? 0 : name.StartsWith(word) ? 1 : name.Contains(word) ? 2 : 5;
        }
        return score;
    }

    public static List<Found> Find(IEnumerable<Found> items, string query) =>
        [.. items.Select((item, n) => (Score: Rank(item, query), n, item)).Where(r => r.Score is not null).OrderBy(r => r.Score).ThenBy(r => r.n).Select(r => r.item)];
}
