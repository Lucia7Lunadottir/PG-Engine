using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace PG.Import.Unity;

/// <summary>
/// Что видит перевод одного компонента (<see cref="IUnityPart"/>): файлы, материалы, потерянное и соседей по объекту.
/// Python-предшественник: unity_scene.Context.
/// </summary>
public sealed partial class SceneContext
{
    [GeneratedRegex(@"m_SourceFontFile: \{fileID: \d+, guid: (\w+)")]
    private static partial Regex SourceFont();

    [GeneratedRegex(@"spriteBorder: \{x: ([\d.]+), y: ([\d.]+), z: ([\d.]+), w: ([\d.]+)\}")]
    private static partial Regex SpriteBorder();

    private readonly Dictionary<string, string> fonts = [];
    private readonly Dictionary<string, double> borders = [];
    private readonly Func<UnityNode, string> scriptName;
    private readonly Func<long, string?> idOf;

    internal SceneContext(Bringer bringer, string project, ComponentSchema schema, FieldDefaults material, Func<UnityNode, string> scriptName, Func<long, string?> idOf)
    {
        (Bringer, Project, Schema, this.scriptName, this.idOf) = (bringer, project, schema, scriptName, idOf);
        Materials = new UnityMaterials(bringer, project, material);
        Looks = new ParticleLooks(bringer.Files, project, LostNames);
    }

    public Bringer Bringer { get; }
    public string Project { get; }
    public ComponentSchema Schema { get; }
    public UnityMaterials Materials { get; }
    public ParticleLooks Looks { get; }

    /// <summary>Что не перевелось: «имя: сколько раз».</summary>
    public Dictionary<string, int> Lost { get; } = [];

    /// <summary>Потерянное частицами (по разу).</summary>
    public HashSet<string> LostNames { get; } = [];

    /// <summary>(компоненты объекта с LODGroup, пороги): модели находит перевод сцены, когда всё дерево готово.</summary>
    public List<(JsonObject Parts, List<double> Edges)> LodGroups { get; } = [];

    /// <summary>Записи соседних компонентов объекта по виду и они сами.</summary>
    internal Dictionary<string, JsonObject> Neighbors { get; set; } = [];
    internal List<UnityNode> Nodes { get; set; } = [];

    public string Bring(string guid) => guid.Length > 0 ? Bringer.Bring(guid) : "";

    public void Lose(string what) => Lost[what] = Lost.GetValueOrDefault(what) + 1;

    public JsonObject? Sibling(string kind) => Neighbors.GetValueOrDefault(kind);

    /// <summary>Запись соседнего скрипта с этим именем или null.</summary>
    public JsonObject? Script(string name) => Nodes.FirstOrDefault(n => n.Kind == SceneConverter.Script && scriptName(n) == name)?.Data;

    public bool HasScript(string name) => Script(name) is not null;

    /// <summary>Наш номер ребёнка объекта Unity owner по пути из клипа («Icon», «Panel/Text»); пустой путь — сам объект.</summary>
    internal Func<long, string, string?> ChildAt { get; set; } = (_, _) => null;

    /// <summary>Наш номер объекта по номеру Unity (объекта или его места); null — такого нет.</summary>
    public string? IdOf(long unity) => idOf(unity);

    /// <summary>Своя картинка вместо встроенной в Unity: кладётся один раз в Packages/unity-built-in.</summary>
    public string Drawn(string name)
    {
        var where = $"Packages/unity-built-in/{name}.png";
        var target = Path.Combine(Project, where);
        if (!File.Exists(target))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            using var source = typeof(SceneContext).Assembly.GetManifestResourceStream($"BuiltIn/{name}.png")!;
            using var file = File.Create(target);
            source.CopyTo(file);
        }
        return where;
    }

    /// <summary>Шрифт TextMeshPro: сам файл .ttf/.otf, из которого его сделали.</summary>
    public string Font(string guid)
    {
        if (fonts.TryGetValue(guid, out var known)) return known;
        var result = "";
        if (guid.Length > 0 && Bringer.Files.Find(guid) is { } asset && File.Exists(asset))
        {
            using var reader = new StreamReader(asset);
            var buffer = new char[200000];
            var head = new string(buffer, 0, reader.ReadBlock(buffer, 0, buffer.Length));
            if (SourceFont().Match(head) is { Success: true } found) result = Bring(found.Groups[1].Value);
        }
        return fonts[guid] = result;
    }

    /// <summary>
    /// Спрайт из листа (Sprite Mode: Multiple): какая часть картинки — он, углы от нуля до единицы, сверху вниз.
    /// null — спрайт и есть вся картинка. fileId — номер спрайта в ссылке (internalID в .meta).
    /// </summary>
    public double[]? SpriteRect(string guid, long fileId)
    {
        if (guid.Length == 0 || Bringer.Files.Find(guid) is not { } source || !File.Exists(source + ".meta")) return null;
        if (PictureSize(source) is not { } size) return null;
        var importer = (UnityYaml.Parse(File.ReadAllText(source + ".meta")) as JsonObject)?["TextureImporter"] as JsonObject;
        var sprites = (importer?["spriteSheet"] as JsonObject)?["sprites"] as JsonArray ?? [];
        foreach (var sprite in sprites.OfType<JsonObject>())
        {
            if ((long)UnityYaml.Number(sprite["internalID"]) != fileId || sprite["rect"] is not JsonObject rect) continue;
            double x = UnityYaml.Number(rect["x"]), y = UnityYaml.Number(rect["y"]), width = UnityYaml.Number(rect["width"]), height = UnityYaml.Number(rect["height"]);
            double top = size.Height - (y + height);            // у Unity y — от низа картинки
            return [x / size.Width, top / size.Height, (x + width) / size.Width, (top + height) / size.Height];
        }
        return null;
    }

    /// <summary>Ширина и высота PNG из заголовка файла; другое — null.</summary>
    private static (double Width, double Height)? PictureSize(string path)
    {
        if (!path.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) return null;
        Span<byte> head = stackalloc byte[24];
        using var file = File.OpenRead(path);
        if (file.Read(head) < 24) return null;
        int width = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(head[16..]);
        int height = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(head[20..]);
        return width > 0 && height > 0 ? (width, height) : null;
    }

    /// <summary>Рамка Sliced из .meta картинки (spriteBorder), самая широкая сторона.</summary>
    public double Border(string guid)
    {
        if (borders.TryGetValue(guid, out var known)) return known;
        double result = 0;
        if (guid.Length > 0 && Bringer.Files.Find(guid) is { } source && File.Exists(source + ".meta")
            && SpriteBorder().Match(File.ReadAllText(source + ".meta")) is { Success: true } found)
            result = found.Groups.Values.Skip(1).Max(g => double.Parse(g.Value, System.Globalization.CultureInfo.InvariantCulture));
        return borders[guid] = result;
    }
}

/// <summary>Перевод одного вида компонента Unity в наши. Новый вид — новый класс в <see cref="UnityParts.All"/>.</summary>
public interface IUnityPart
{
    /// <summary>Виды записей Unity (20 — камера, 108 — свет…).</summary>
    IReadOnlyCollection<string> Kinds => [];

    /// <summary>Или имена скриптов (MonoBehaviour).</summary>
    IReadOnlyCollection<string> Scripts => [];

    /// <summary>parts — наши компоненты объекта: дописать свои.</summary>
    void Put(SceneContext ctx, JsonObject parts, JsonObject data);
}
