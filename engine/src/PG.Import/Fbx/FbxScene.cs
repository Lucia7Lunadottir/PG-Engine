namespace PG.Import.Fbx;

/// <summary>
/// Содержимое FBX как сцена: объекты по номерам (Objects), кто к кому прицеплен (Connections), общие настройки
/// (GlobalSettings: какая ось вверх и вперёд, в чём меряют). Связи в FBX — «ребёнок → родитель»: модель к модели (иерархия),
/// геометрия и материал к модели, текстура к материалу (через свойство, например DiffuseColor), картинка (Video) к текстуре.
/// </summary>
public sealed class FbxScene
{
    private readonly Dictionary<long, List<(long Child, string Property)>> children = [];
    private readonly Dictionary<long, List<(long Parent, string Property)>> parents = [];

    public FbxScene(FbxNode root)
    {
        Root = root;
        foreach (var o in root.Child("Objects")?.Children ?? []) Objects[o.Long(0)] = o;
        foreach (var c in root.Child("Connections")?.All("C") ?? [])
        {
            long child = c.Long(1), parent = c.Long(2);
            var property = c.Text(0) == "OP" ? c.Text(3) : "";
            (children.TryGetValue(parent, out var down) ? down : children[parent] = []).Add((child, property));
            (parents.TryGetValue(child, out var up) ? up : parents[child] = []).Add((parent, property));
        }
        Settings = FbxProperties.Of(root.Child("GlobalSettings"));
    }

    public FbxNode Root { get; }

    /// <summary>Объекты по номеру: Model, Geometry, Material, Texture, Video, Deformer, AnimationCurve…</summary>
    public Dictionary<long, FbxNode> Objects { get; } = [];

    /// <summary>GlobalSettings.Properties70: UpAxis, FrontAxis, CoordAxis (и их знаки), UnitScaleFactor (1 — сантиметр).</summary>
    public FbxProperties Settings { get; }

    /// <summary>Прицепленные к объекту id (вниз) с видом объекта kind (Model, Geometry…), в порядке файла.</summary>
    public IEnumerable<(FbxNode Node, string Property)> Below(long id, string kind) =>
        (children.GetValueOrDefault(id) ?? []).Where(c => Objects.TryGetValue(c.Child, out var o) && o.Name == kind).Select(c => (Objects[c.Child], c.Property));

    /// <summary>К чему прицеплен объект (вверх) и через какое свойство («Lcl Translation» у кривых анимации).</summary>
    public IEnumerable<(long Parent, string Property)> Above(long id) => parents.GetValueOrDefault(id) ?? [];

    /// <summary>Родитель-модель объекта; 0 — корень сцены.</summary>
    public long ParentModel(long id) =>
        (parents.GetValueOrDefault(id) ?? []).Select(p => p.Parent).FirstOrDefault(p => p == 0 || Objects.TryGetValue(p, out var o) && o.Name == "Model");

    /// <summary>Имя объекта без вида: «Model::Ствол» → «Ствол».</summary>
    public static string Title(FbxNode node)
    {
        var name = node.Text(1);
        int at = name.IndexOf("::", StringComparison.Ordinal);
        return at < 0 ? name : name[(at + 2)..];
    }
}

/// <summary>Свойства объекта FBX (Properties70: P "имя", "тип", "", "флаги", значения…).</summary>
public sealed class FbxProperties
{
    private readonly Dictionary<string, FbxNode> all = [];

    public static FbxProperties Of(FbxNode? owner)
    {
        var result = new FbxProperties();
        foreach (var p in owner?.Child("Properties70")?.All("P") ?? []) result.all[p.Text(0)] = p;
        return result;
    }

    public bool Has(string name) => all.ContainsKey(name);

    public double Number(string name, double fallback = 0) => all.TryGetValue(name, out var p) && p.Values.Count > 4 ? p.Double(4) : fallback;

    public System.Numerics.Vector3 Vector(string name, System.Numerics.Vector3 fallback = default) =>
        all.TryGetValue(name, out var p) && p.Values.Count > 6 ? new((float)p.Double(4), (float)p.Double(5), (float)p.Double(6)) : fallback;

    public string Text(string name, string fallback = "") => all.TryGetValue(name, out var p) && p.Values.Count > 4 && p.Values[4] is string s ? s : fallback;
}
