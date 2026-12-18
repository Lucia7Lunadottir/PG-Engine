using System.Numerics;
using System.Text.Json;
using PG.Core;
using PG.Core.Terrains;
using PG.Rendering;

namespace PG.EditorHost.SceneTools.Brushes;

/// <summary>
/// Кисть леса (инструмент «Лес»): сажает деревья в круге, Ctrl — рубит. Перенос с editor scene/tools/trees.py (её 16.12:
/// ядро по частям на C#): раньше на каждое движение мыши редактор распаковывал и запаковывал все места деревьев и
/// копировал компонент. Теперь места живут здесь весь мазок, а редактор получает строку Places не чаще SendEvery.
/// </summary>
public sealed class TreeBrushTool(SceneView view) : ISceneBrush
{
    private string anchor = "";
    private float radius = 6, gap = 2.5f;
    private int count = 5;
    private string target = "";
    private bool cutting, dirty;
    private List<TreePlace> places = [];
    private Vector3 origin;
    private Vector2 scales = Vector2.One;
    private List<float> weights = [1];
    private Vector3? last;
    private readonly System.Random random = new();

    public string Name => "trees";

    public void Use(ComponentReader s)
    {
        anchor = s.Text("anchor", "");
        (radius, gap, count) = (s.Float("radius", 6), s.Float("gap", 2.5f), Math.Max(1, (int)s.Float("count", 5)));
    }

    public bool Down(Vector2 at, SceneLens lens, bool additive)
    {
        dirty = false;
        last = null;
        if (!view.Records.All.TryGetValue(anchor, out var record) || !view.Records.IsActive(anchor) || !record.Components.TryGetValue("Trees", out var json)
            || view.Find(anchor) is not { } entity) return false;
        var c = new ComponentReader(json);
        target = anchor;
        cutting = additive;
        places = TreeData.Read(c.Text("Places", ""));
        var at3 = entity.Transform.WorldMatrix.TranslationVector;
        origin = new Vector3(at3.X, at3.Y, at3.Z);
        scales = new Vector2(c.Float("MinScale", 1), c.Float("MaxScale", 1));
        weights = Weights(json);
        if (Ground(at, lens) is null) return false;
        Move(at, lens);
        return true;
    }

    /// <summary>Веса строк Kinds; видов нет — один (editor: trees.weights_of).</summary>
    private static List<float> Weights(JsonElement trees)
    {
        var found = new List<float>();
        if (trees.TryGetProperty("Kinds", out var kinds) && kinds.ValueKind == JsonValueKind.Array)
            foreach (var row in kinds.EnumerateArray())
                found.Add(Math.Max(row.ValueKind == JsonValueKind.Object ? new ComponentReader(row).Float("Weight", 1) : 1, 0));
        return found.Count > 0 ? found : [1];
    }

    /// <summary>Точка земли под курсором: земля сцены, а без земли — плоскость y = 0 (как editor ground.raycast).</summary>
    private Vector3? Ground(Vector2 at, SceneLens lens)
    {
        var lands = new List<LandGrid>();
        foreach (var (id, _) in view.Records.With("Terrain"))
            if (view.Records.IsActive(id) && view.Find(id) is { } e && view.Records.All[id].Components.TryGetValue("Terrain", out var t))
            {
                var p = e.Transform.WorldMatrix.TranslationVector;
                lands.Add(LandGrid.Of(new ComponentReader(t), p.X, p.Y, p.Z));
            }
        var (eye, d) = (lens.Origin(at), Vector3.Normalize(lens.Direction(at)));
        if (lands.Count > 0) return GroundRay.Hit(eye, d, lands);
        float k = Math.Abs(d.Y) > 1e-6f ? -eye.Y / d.Y : -1;
        return k > 0 ? eye + d * k : null;
    }

    public void Move(Vector2 at, SceneLens lens)
    {
        if (target.Length == 0 || Ground(at, lens) is not { } point) return;
        if (last is { } was && Vector3.Distance(point, was) < radius / 3) return;     // почти на месте: туда же не сажаем
        last = point;
        var spot = new Vector2(point.X - origin.X, point.Z - origin.Z);
        int touched = cutting ? TreeData.RemoveNear(places, spot, radius) : TreeData.Plant(places, spot, radius, gap, count, scales, weights, random);
        dirty |= touched > 0;
    }

    /// <summary>{"trees": {лес: строка Places}} — редактор записывает её одной отменой на мазок.</summary>
    public Dictionary<string, object>? Take()
    {
        if (!dirty) return null;
        dirty = false;
        return new Dictionary<string, object> { ["trees"] = new Dictionary<string, string> { [target] = TreeData.Write(places) } };
    }
}
