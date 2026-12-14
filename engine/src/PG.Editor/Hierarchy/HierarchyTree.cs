using System.Text.Json;

namespace PG.Editor.Hierarchy;

/// <summary>
/// Строка «Иерархии»: объект сцены или кость в ветке «Скелет».
/// Working — объект работает: включён сам и все, в ком он лежит (иначе строка бледная).
/// </summary>
public sealed record HierarchyRow(string Id, string Name, string Parent, bool Working, bool Folder, bool Prefab, string Icon)
{
    /// <summary>Имя кости, если это строка скелета; у объектов пусто.</summary>
    public string Bone { get; init; } = "";

    /// <summary>Заголовок ветки «Скелет»: не выделяется.</summary>
    public bool SkeletonTitle { get; init; }

    /// <summary>Строку можно выделить и переименовать как объект сцены.</summary>
    public bool IsObject => Bone.Length == 0 && !SkeletonTitle;
}

/// <summary>Строка так, как она видна: на какой глубине, есть ли у неё дети и раскрыта ли она.</summary>
public readonly record struct ShownRow(HierarchyRow Row, int Depth, bool HasChildren, bool Open);

/// <summary>
/// «Иерархия» как данные: какие строки есть, кто в ком лежит, что свёрнуто, что подходит под поиск.
/// Ничего не рисует и сцену не трогает: рисует <see cref="HierarchyList"/>, правит окно через команды редактора.
/// </summary>
public sealed class HierarchyTree
{
    private readonly List<HierarchyRow> rows = [];
    private readonly Dictionary<string, HierarchyRow> byId = [];
    private readonly Dictionary<string, List<HierarchyRow>> children = [];
    private readonly HashSet<string> closed = [];
    private string filter = "";

    /// <summary>Строки в порядке сцены.</summary>
    public IReadOnlyList<HierarchyRow> Rows => rows;

    /// <summary>Ключ строки скелета: кости — не объекты сцены, у них своё пространство имён.</summary>
    public static string BoneKey(string entity, string bone) => $"{entity}/bone:{bone}";

    public static string SkeletonKey(string entity) => $"{entity}/skeleton";

    /// <summary>Показать эти строки. Свёрнутые папки остаются свёрнутыми.</summary>
    public void Show(IEnumerable<HierarchyRow> all)
    {
        rows.Clear();
        rows.AddRange(all);
        byId.Clear();
        children.Clear();
        foreach (var row in rows) byId[row.Id] = row;
        foreach (var row in rows)
        {
            string parent = byId.ContainsKey(row.Parent) ? row.Parent : "";
            if (!children.TryGetValue(parent, out var list)) children[parent] = list = [];
            list.Add(row);
        }
    }

    /// <summary>Строки из ответа редактора (команда hierarchy): объекты и, под выделенной моделью, ветка «Скелет».</summary>
    public static List<HierarchyRow> Read(JsonElement answer, string skeletonTitle)
    {
        static string Text(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
        static bool Flag(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
        var all = new List<HierarchyRow>();
        foreach (var e in answer.GetProperty("rows").EnumerateArray())
            all.Add(new HierarchyRow(Text(e, "id"), Text(e, "name"), Text(e, "parent"), Flag(e, "working"), Flag(e, "folder"), Flag(e, "prefab"), Text(e, "icon")));
        if (!answer.TryGetProperty("bones", out var bones) || bones.ValueKind != JsonValueKind.Object) return all;
        string owner = Text(bones, "entity");
        var names = bones.GetProperty("names").EnumerateArray().ToList();
        if (owner.Length == 0 || names.Count == 0 || all.All(r => r.Id != owner)) return all;
        // кости — последними детьми своей модели: «Скелет», под ним кости по родителям
        all.Add(new HierarchyRow(SkeletonKey(owner), skeletonTitle, owner, true, false, false, "") { SkeletonTitle = true });
        foreach (var bone in names)
        {
            int parent = bone.TryGetProperty("parent", out var p) && p.ValueKind == JsonValueKind.Number ? p.GetInt32() : -1;
            string above = parent >= 0 && parent < names.Count ? BoneKey(owner, Text(names[parent], "name")) : SkeletonKey(owner);
            all.Add(new HierarchyRow(BoneKey(owner, Text(bone, "name")), Text(bone, "name"), above, true, false, false, "") { Bone = Text(bone, "name") });
        }
        return all;
    }

    public HierarchyRow? Find(string id) => byId.GetValueOrDefault(id);

    private IReadOnlyList<HierarchyRow> ChildrenOf(string id) => children.TryGetValue(id, out var list) ? list : [];

    /// <summary>Свёрнута ли строка. Ветка «Скелет» сначала свёрнута: костей бывает сотня.</summary>
    public bool IsOpen(string id) => !closed.Contains(id) == !(byId.GetValueOrDefault(id)?.SkeletonTitle ?? false);

    /// <summary>Свернуть или раскрыть.</summary>
    public void Toggle(string id)
    {
        if (!closed.Remove(id)) closed.Add(id);
    }

    public void SetOpen(string id, bool open)
    {
        if (IsOpen(id) != open) Toggle(id);
    }

    /// <summary>Поиск: остаются подходящие по имени и все их родители. Пусто — видно всё.</summary>
    public string Filter
    {
        get => filter;
        set => filter = value.Trim();
    }

    /// <summary>Строки, которые сейчас видно, сверху вниз: свёрнутое спрятано, под поиском — только подходящее.</summary>
    public List<ShownRow> Shown()
    {
        HashSet<string>? fits = filter.Length == 0 ? null : Fitting();
        var shown = new List<ShownRow>();
        void Walk(string parent, int depth)
        {
            foreach (var row in ChildrenOf(parent))
            {
                if (fits is not null && !fits.Contains(row.Id)) continue;
                bool has = ChildrenOf(row.Id).Any(c => fits is null || fits.Contains(c.Id));
                bool open = fits is not null || IsOpen(row.Id);       // под поиском всё раскрыто
                shown.Add(new ShownRow(row, depth, has, open));
                if (has && open) Walk(row.Id, depth + 1);
            }
        }
        Walk("", 0);
        return shown;
    }

    /// <summary>Подходящие под поиск объекты и все, в ком они лежат. Кости в поиске не участвуют.</summary>
    private HashSet<string> Fitting()
    {
        var fits = new HashSet<string>();
        foreach (var row in rows.Where(r => r.IsObject && r.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)))
            for (var at = row; at is not null && fits.Add(at.Id); at = byId.GetValueOrDefault(at.Parent)) { }
        return fits;
    }

    /// <summary>Раскрыть всё над строкой: так объект, выделенный в сцене, становится виден.</summary>
    public void Reveal(string id)
    {
        for (var at = byId.GetValueOrDefault(byId.GetValueOrDefault(id)?.Parent ?? ""); at is not null; at = byId.GetValueOrDefault(at.Parent))
            SetOpen(at.Id, true);
    }

    /// <summary>Объекты от одной видимой строки до другой включительно (выделение с Shift).</summary>
    public List<string> Between(string from, string to)
    {
        var shown = Shown().Where(s => s.Row.IsObject).Select(s => s.Row.Id).ToList();
        int a = shown.IndexOf(from);
        int b = shown.IndexOf(to);
        if (a < 0 || b < 0) return b >= 0 ? [to] : [];
        return shown.GetRange(Math.Min(a, b), Math.Abs(a - b) + 1);
    }

    /// <summary>Лежит ли объект inner внутри outer (или это он сам): в себя и в своих детей объект не перенести.</summary>
    public bool Inside(string inner, string outer)
    {
        for (var at = byId.GetValueOrDefault(inner); at is not null; at = byId.GetValueOrDefault(at.Parent))
            if (at.Id == outer) return true;
        return false;
    }
}
