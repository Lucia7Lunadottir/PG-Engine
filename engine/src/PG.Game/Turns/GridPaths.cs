using System.Numerics;

namespace PG;

/// <summary>
/// Пути по сетке и подсветка клеток. Шаг в клетку стоит 1, в клетку с GridCost — её цену (болото дороже), поэтому
/// поиск — с ценой (Дейкстра): путь обходит болото, если в обход дешевле.
/// </summary>
public static partial class Grid
{
    // слои подсветки: "" — клетки хода (Marker), "fog" — туман войны (FogMaterial); у каждого свой список копий
    private static readonly Dictionary<string, (MeshInstances Shown, string Key)> layers = [];

    /// <summary>
    /// Путь из клетки в клетку в обход занятых, без начальной, с конечной; не дойти — пусто.
    /// who — кто идёт: его собственная клетка не мешает. Конечная клетка должна быть свободна.
    /// </summary>
    public static Cell[] Path(Cell from, Cell to, ObjectLink who = default)
    {
        var taken = Taken(who);
        if (from == to || !Inside(to) || taken.Contains(to)) return [];
        var came = Spread(from, float.MaxValue, taken, Costs(), stopAt: to).Came;
        if (!came.ContainsKey(to)) return [];
        var path = new List<Cell>();
        for (var c = to; c != from; c = came[c]) path.Add(c);
        path.Reverse();
        return [.. path];
    }

    /// <summary>Куда можно дойти не больше чем за steps шагов (с ценой клеток) в обход занятых, без своей клетки — для подсветки хода.</summary>
    public static Cell[] Reachable(Cell from, float steps, ObjectLink who = default) =>
        [.. Spread(from, steps, Taken(who), Costs()).Spent.Keys.Where(c => c != from)];

    /// <summary>Волна с ценой от from: сколько стоит дойти до каждой клетки (не дороже budget) и откуда в неё пришли.</summary>
    private static (Dictionary<Cell, float> Spent, Dictionary<Cell, Cell> Came) Spread(Cell from, float budget, HashSet<Cell> taken,
        Dictionary<Cell, float> costs, Cell? stopAt = null)
    {
        var spent = new Dictionary<Cell, float> { [from] = 0 };
        var came = new Dictionary<Cell, Cell> { [from] = from };
        var wave = new PriorityQueue<Cell, float>();
        wave.Enqueue(from, 0);
        while (wave.TryDequeue(out var c, out float at))
        {
            if (at > spent[c]) continue;                    // эту клетку уже нашли дешевле
            if (c == stopAt) break;
            foreach (var n in Neighbors(c))
            {
                float next = at + costs.GetValueOrDefault(n, 1);
                if (taken.Contains(n) || next > budget + 1e-4f || spent.TryGetValue(n, out float known) && known <= next)
                    continue;
                (spent[n], came[n]) = (next, c);
                wave.Enqueue(n, next);
            }
        }
        return (spent, came);
    }

    // --- то же точками мира: так удобнее «Логике» и тем, кто двигает объекты --------------------------------------

    /// <summary>Середины клеток пути от места до места.</summary>
    public static Vector3[] PathTo(Vector3 from, Vector3 to, ObjectLink who = default) => [.. Path(CellOf(from), CellOf(to), who).Select(Center)];

    /// <summary>Середины клеток, куда можно дойти за steps шагов.</summary>
    public static Vector3[] ReachablePlaces(Vector3 from, float steps, ObjectLink who = default) => [.. Reachable(CellOf(from), steps, who).Select(Center)];

    /// <summary>Середина клетки, в которой точка: поставить ровно в клетку.</summary>
    public static Vector3 Snap(Vector3 place) => Center(CellOf(place));

    /// <summary>Шагов от точки до точки по сетке, если ничего не мешает.</summary>
    public static float StepsBetween(Vector3 a, Vector3 b) => Distance(CellOf(a), CellOf(b));

    /// <summary>
    /// Подсветить клетки моделью Marker из GridMap (одна копия на клетку, тысячи — дёшево); пустой список — убрать подсветку.
    /// Вызов заменяет прежнюю подсветку. Marker не задан — плоский квадрат чуть меньше клетки (встроенная Plane):
    /// подсветка работает сразу, без модели из Blender; цвет — MarkerMaterial.
    /// </summary>
    public static void Show(IEnumerable<Vector3> places)
    {
        var (m, _) = Current();
        Layer("", m.Marker is { Length: > 0 } own ? own : "Plane", m.MarkerMaterial ?? "", places, .09f, .01f);
    }

    /// <summary>
    /// Туман войны: всё поле, кроме видимых клеток (из VisiblePlaces своих), накрыто квадратами FogMaterial из GridMap
    /// (тёмный полупрозрачный — как в Heroes). Вызов заменяет прежний туман; пустой список видимых — туман везде.
    /// </summary>
    public static void ShowFog(IEnumerable<Vector3> visible)
    {
        var (m, _) = Current();
        var seen = visible.Select(CellOf).ToHashSet();
        var hidden = new List<Vector3>();
        for (int y = 0; y < m.Height; y++)
            for (int x = 0; x < m.Width; x++)
                if (!seen.Contains(new Cell(x, y))) hidden.Add(Center(new Cell(x, y)));
        Layer("fog", "Plane", m.FogMaterial ?? "", hidden, .1f, .02f);
    }

    /// <summary>Убрать туман.</summary>
    public static void HideFog()
    {
        if (layers.TryGetValue("fog", out var fog)) fog.Shown.Set([]);
    }

    private static void Layer(string name, string model, string material, IEnumerable<Vector3> places, float part, float lift)
    {
        var (m, _) = Current();
        string key = model + "|" + material;
        if (!layers.TryGetValue(name, out var layer) || layer.Key != key || layer.Shown.Gone)
        {
            if (layers.TryGetValue(name, out var old)) old.Shown.Dispose();
            layers[name] = layer = (new MeshInstances(model, material, shadows: false), key);
        }
        // встроенная Plane — 10 × 10 м: сжать до клетки (у подсветки — с зазором, чтобы соседние клетки различались)
        var size = model == "Plane" ? new Vector3(m.CellSize * part, 1, m.CellSize * part) : Vector3.One;
        layer.Shown.Set([.. places.Select(p => new MeshInstance(p + new Vector3(0, lift, 0)) { Scale = size })]);      // чуть выше земли — не мерцает
    }

    /// <summary>
    /// Пройти по точкам (путь из PathTo) со скоростью speed метров в секунду, поворачиваясь по ходу. then — что позвать,
    /// когда дошёл: "Компонент.Метод", как в событиях (так «Логика» продолжает цепочку после узла Walk); пусто — ничего.
    /// </summary>
    public static void Walk(ObjectLink who, Vector3[] path, float speed = 3, string then = "")
    {
        if (!who.Exists || path.Length == 0)
        {
            if (then.Length > 0) World.Current?.Call(new EventCall(who, then, default));
            return;
        }
        who.StartCoroutine(Walking(who, path, Math.Max(.01f, speed), then));
    }

    private static System.Collections.IEnumerator Walking(ObjectLink who, Vector3[] path, float speed, string then)
    {
        foreach (var target in path)
        {
            while (who.Exists && who.Has<Transform>())
            {
                var t = who.Get<Transform>();
                var to = new Vector3(target.X, t.Position.Y, target.Z);           // по высоте — как стоит
                var way = to - t.Position;
                float step = speed * (World.Current?.Time.Delta ?? 0);
                if (way.Length() <= step)
                {
                    t.Position = to;
                    who.Set(t);
                    break;
                }
                t.Position += Vector3.Normalize(way) * step;
                t.Rotation = Quaternion.CreateFromYawPitchRoll(MathF.Atan2(way.X, way.Z), 0, 0);
                who.Set(t);
                yield return null;
            }
        }
        if (then.Length > 0 && who.Exists) World.Current?.Call(new EventCall(who, then, default));
    }

    /// <summary>Убрать подсветку.</summary>
    public static void Hide()
    {
        if (layers.TryGetValue("", out var shown)) shown.Shown.Set([]);
    }
}
