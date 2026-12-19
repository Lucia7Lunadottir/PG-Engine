using System.Text.Json;

namespace PG.Editor.Graphs;

/// <summary>Кружок узла: имя, тип значения и цвет этого типа. Поток частиц (particles) идёт сверху вниз.</summary>
public sealed record GraphPort(string Name, string Kind, string Color)
{
    public bool Down => Kind == "particles";
}

/// <summary>
/// Узел на поле графа, как его прислал редактор (команда graph_state). Look: пусто — обычный узел, frame — рамка-комментарий
/// (у неё свои Width, Height и Color), reroute — точка на проводе.
/// </summary>
public sealed record GraphNode(string Id, string Kind, string Look, string Title, float X, float Y)
{
    public IReadOnlyList<GraphPort> Inputs { get; init; } = [];
    public IReadOnlyList<GraphPort> Outputs { get; init; } = [];

    /// <summary>Строки без кружков: методы, которые обещает Implements (нарисован — Done).</summary>
    public IReadOnlyList<(string Text, bool Done)> Notes { get; init; } = [];

    /// <summary>Что делает узел — подсказкой под мышью.</summary>
    public string Tip { get; init; } = "";

    /// <summary>Файл картинки-превью под кружками (Shader Graph); пусто — превью нет.</summary>
    public string Picture { get; init; } = "";

    public float Width { get; init; }
    public float Height { get; init; }
    public string Color { get; init; } = "";

    public bool IsFrame => Look == "frame";
    public bool IsReroute => Look == "reroute";
}

/// <summary>Провод от выхода Out узла From ко входу In узла To.</summary>
public sealed record GraphWire(string Id, string From, string Out, string To, string In, string Color, bool Down);

/// <summary>Всё поле графа: открытый файл, узлы, провода и что выделено.</summary>
public sealed record GraphState(long Version, string File, string Title)
{
    public static readonly GraphState Empty = new(-1, "", "");

    public IReadOnlyList<GraphNode> Nodes { get; init; } = [];
    public IReadOnlyList<GraphWire> Wires { get; init; } = [];
    public IReadOnlySet<string> Selection { get; init; } = new HashSet<string>();

    /// <summary>В этом графе есть рамки-комментарии (клавиша C).</summary>
    public bool Frames { get; init; }

    /// <summary>Галочка «Превью»: null — у графа превью не бывает.</summary>
    public bool? Previews { get; init; }

    /// <summary>В этом графе есть группы узлов — вложенные графы (клавиша G).</summary>
    public bool Groups { get; init; }

    /// <summary>У графа есть свои поля (щелчок по имени файла показывает их в «Свойствах»).</summary>
    public bool Settings { get; init; }

    /// <summary>Слои графа по порядку: (id, имя); пусто — слоёв нет.</summary>
    public IReadOnlyList<(string Id, string Name)> Layers { get; init; } = [];

    /// <summary>Открытый слой; пусто — слоёв нет.</summary>
    public string Layer { get; init; } = "";

    /// <summary>Путь до открытой группы: (id, заголовок) от внешней к открытой; пусто — открыт верх.</summary>
    public IReadOnlyList<(string Id, string Title)> Path { get; init; } = [];

    public GraphNode? Node(string id) => Nodes.FirstOrDefault(n => n.Id == id);

    public static GraphState Read(JsonElement e) => new(e.GetProperty("version").GetInt64(), Text(e, "file"), Text(e, "title"))
    {
        Nodes = [.. e.GetProperty("nodes").EnumerateArray().Select(ReadNode)],
        Wires = [.. e.GetProperty("links").EnumerateArray().Select(ReadWire)],
        Selection = e.GetProperty("selection").EnumerateArray().Select(i => i.GetString() ?? "").ToHashSet(),
        Frames = e.GetProperty("frames").ValueKind == JsonValueKind.True,
        Groups = e.TryGetProperty("groups", out var groups) && groups.ValueKind == JsonValueKind.True,
        Settings = e.TryGetProperty("settings", out var settings) && settings.ValueKind == JsonValueKind.True,
        Layers = e.TryGetProperty("layers", out var layers) ? [.. layers.EnumerateArray().Select(layer => (Text(layer, "id"), Text(layer, "name")))] : [],
        Layer = Text(e, "layer"),
        Path = e.TryGetProperty("path", out var path) ? [.. path.EnumerateArray().Select(step => (Text(step, "id"), Text(step, "title")))] : [],
        Previews = e.GetProperty("previews").ValueKind switch { JsonValueKind.True => true, JsonValueKind.False => false, _ => null },
    };

    private static string Text(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";

    private static float Number(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? (float)v.GetDouble() : 0;

    private static GraphNode ReadNode(JsonElement e) => new(Text(e, "id"), Text(e, "type"), Text(e, "look"), Text(e, "title"), Number(e, "x"), Number(e, "y"))
    {
        Inputs = [.. e.GetProperty("inputs").EnumerateArray().Select(ReadPort)],
        Outputs = [.. e.GetProperty("outputs").EnumerateArray().Select(ReadPort)],
        Notes = [.. e.GetProperty("notes").EnumerateArray().Select(n => (n[0].GetString() ?? "", n[1].ValueKind == JsonValueKind.True))],
        Tip = Text(e, "tip"),
        Picture = Text(e, "picture"),
        Width = Number(e, "width"),
        Height = Number(e, "height"),
        Color = Text(e, "color"),
    };

    private static GraphPort ReadPort(JsonElement p) => new(p[0].GetString() ?? "", p[1].GetString() ?? "", p[2].GetString() ?? "");

    private static GraphWire ReadWire(JsonElement e)
    {
        var (from, to) = (e.GetProperty("from"), e.GetProperty("to"));
        bool down = e.GetProperty("down").ValueKind == JsonValueKind.True;
        return new(Text(e, "id"), from[0].GetString() ?? "", from[1].GetString() ?? "", to[0].GetString() ?? "", to[1].GetString() ?? "", Text(e, "color"), down);
    }
}

/// <summary>
/// Отметки поверх поля, которых нет в файле графа (команда graph_marks): ошибки сборки, точки остановки, значения при
/// остановке игры, узлы, сработавшие в игре, и просьба показать узел. Их ставят сборка и отладчик «Логики».
/// </summary>
public sealed record GraphMarks(long Version)
{
    public static readonly GraphMarks Empty = new(-1);

    public IReadOnlyDictionary<string, string> Problems { get; init; } = new Dictionary<string, string>();
    public IReadOnlySet<string> Breaks { get; init; } = new HashSet<string>();

    /// <summary>Узел → {вход → значение}: игра стоит на этом узле.</summary>
    public IReadOnlyDictionary<string, Dictionary<string, string>> Values { get; init; } = new Dictionary<string, Dictionary<string, string>>();

    /// <summary>Провод → что по нему течёт.</summary>
    public IReadOnlyDictionary<string, string> Wires { get; init; } = new Dictionary<string, string>();

    /// <summary>Узлы, сработавшие в игре, и номер вспышки: вырос — вспыхнуть.</summary>
    public IReadOnlyList<string> Flashed { get; init; } = [];
    public long Flashes { get; init; }

    /// <summary>Узлы, которые горят, пока идёт игра: текущее состояние «Поведения» выделенного объекта.</summary>
    public IReadOnlySet<string> Active { get; init; } = new HashSet<string>();

    /// <summary>Узел, который просили показать посередине, и номер просьбы.</summary>
    public string Centre { get; init; } = "";
    public long Centres { get; init; }

    public static GraphMarks Read(JsonElement e) => new(e.GetProperty("version").GetInt64())
    {
        Problems = Texts(e.GetProperty("problems")),
        Breaks = e.GetProperty("breaks").EnumerateArray().Select(i => i.GetString() ?? "").ToHashSet(),
        Values = e.GetProperty("values").EnumerateObject().ToDictionary(n => n.Name, n => Texts(n.Value)),
        Wires = Texts(e.GetProperty("wires")),
        Flashed = [.. e.GetProperty("flashed").EnumerateArray().Select(i => i.GetString() ?? "")],
        Flashes = e.GetProperty("flashes").GetInt64(),
        Active = e.TryGetProperty("active", out var active) ? active.EnumerateArray().Select(i => i.GetString() ?? "").ToHashSet() : new HashSet<string>(),
        Centre = e.GetProperty("centre").GetString() ?? "",
        Centres = e.GetProperty("centres").GetInt64(),
    };

    private static Dictionary<string, string> Texts(JsonElement e) =>
        e.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString()! : p.Value.GetRawText());
}
