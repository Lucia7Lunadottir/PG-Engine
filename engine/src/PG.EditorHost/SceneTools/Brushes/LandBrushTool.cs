using System.Numerics;
using System.Text.Json;
using PG.Core;
using PG.Core.Terrains;
using PG.Rendering;

namespace PG.EditorHost.SceneTools.Brushes;

/// <summary>
/// Кисть земли («Лепка» и «Рисование» у Terrain): поднять, опустить, сгладить, выровнять, поставить высоту, покрасить слой.
/// У края кисть задевает и соседа; общие края соседей потом сшиваются (<see cref="LandWeld"/>). Счёт — <see cref="TerrainBrush"/>
/// (перенос с Python, сверен на одинаковых мазках). Что вышло — строки полей Terrain, их записывает редактор.
/// </summary>
public sealed class LandBrushTool(SceneView view) : ISceneBrush
{
    private static readonly Dictionary<string, string> Inverse = new() { ["Raise"] = "Lower", ["Lower"] = "Raise" };
    private string anchor = "", picked = "Raise", shape = "Soft";
    private float radius = 8, strength = .3f, height;
    private int layer = 2;
    private Dictionary<string, (LandGrid Land, Dictionary<string, string> Text)> lands = [];
    private string target = "", brush = "Raise";
    private double level;

    public string Name => "terrain";

    /// <summary>Настройки копируются сразу: сообщение, из которого они, после обработки освобождается.</summary>
    public void Use(ComponentReader s)
    {
        (anchor, picked, shape) = (s.Text("anchor", ""), s.Text("brush", "Raise"), s.Text("shape", "Soft"));
        (radius, strength, height, layer) = (s.Float("radius", 8), s.Float("strength", .3f), s.Float("height", 0), (int)s.Float("layer", 2));
    }

    /// <summary>Видимые земли сцены: сетки и их строки сейчас.</summary>
    private Dictionary<string, (LandGrid, Dictionary<string, string>)> Lands()
    {
        var found = new Dictionary<string, (LandGrid, Dictionary<string, string>)>();
        foreach (var (id, _) in view.Records.With("Terrain"))
        {
            if (!view.Records.IsActive(id) || view.Find(id) is not { } entity || !view.Records.All[id].Components.TryGetValue("Terrain", out var json)) continue;
            var at = entity.Transform.WorldMatrix.TranslationVector;
            var c = new ComponentReader(json);
            found[id] = (LandGrid.Of(c, at.X, at.Y, at.Z), new Dictionary<string, string>
            {
                ["Heights"] = c.Text("Heights", ""), ["Paint"] = c.Text("Paint", ""), ["Paint2"] = c.Text("Paint2", ""),
            });
        }
        return found;
    }

    public bool Down(Vector2 at, SceneLens lens, bool additive)
    {
        lands = Lands();
        dirty.Clear();
        if (GroundRay.Hit(lens.Origin(at), lens.Direction(at), [.. lands.Values.Select(l => l.Land)]) is not { } point) return false;
        target = lands.ContainsKey(anchor) ? anchor
            : lands.FirstOrDefault(l => Math.Abs(point.X - l.Value.Land.CenterX) <= l.Value.Land.Size / 2 && Math.Abs(point.Z - l.Value.Land.CenterZ) <= l.Value.Land.Size / 2).Key ?? "";
        if (target.Length == 0) return false;
        brush = additive ? Inverse.GetValueOrDefault(picked, picked) : picked;
        level = picked == "SetHeight" ? lands[target].Land.CenterY + height : point.Y;    // как Set Height: от низа земли
        return true;
    }

    /// <summary>Задетые с прошлой отправки: земля → (ряды с, по; краска ли).</summary>
    private readonly Dictionary<string, (int Row0, int Row1)> dirty = [];

    public void Move(Vector2 at, SceneLens lens)
    {
        if (!lands.ContainsKey(target) || GroundRay.Hit(lens.Origin(at), lens.Direction(at), [.. lands.Values.Select(l => l.Land)]) is not { } point) return;
        var own = lands[target].Land;
        var windows = new Dictionary<string, BrushWindow>();
        foreach (var (id, (land, _)) in lands)
        {
            bool mine = id == target || LandWeld.SideOf(own, land) is not null;          // у края кисть задевает и соседа
            if (!mine || Math.Max(Math.Abs(point.X - land.CenterX), Math.Abs(point.Z - land.CenterZ)) > land.Size / 2 + radius) continue;
            var w = TerrainBrush.Touch(land, brush, point.X, point.Z, radius, strength, level, layer - 1, shape);
            if (!w.IsEmpty) windows[id] = w;
        }
        var welded = brush == "Paint" || windows.Count == 0 ? [] : LandWeld.Weld(lands.ToDictionary(l => l.Key, l => l.Value.Land), windows.Keys);
        foreach (var id in windows.Keys.Union(welded))
        {
            var side = lands[id].Land.Side;
            var w = welded.Contains(id) ? new BrushWindow(0, side, 0, side) : windows[id];      // край сшит — все ряды
            dirty[id] = dirty.TryGetValue(id, out var was) ? (Math.Min(was.Row0, w.Row0), Math.Max(was.Row1, w.Row1)) : (w.Row0, w.Row1);
        }
    }

    /// <summary>
    /// Изменившиеся полосы строк задетых земель: {land: {field: {"count": полос, "bands": {номер: полоса}}}}. Редактор
    /// подставляет их в свою строку поля (scene/engine_brush.py) — целиком строки высот по сети не ходят.
    /// </summary>
    public Dictionary<string, object>? Take()
    {
        if (dirty.Count == 0) return null;
        var result = new Dictionary<string, object>();
        foreach (var (id, (row0, row1)) in dirty)
        {
            var (land, text) = lands[id];
            var w = new BrushWindow(row0, row1, 0, land.Side);
            var fields = brush == "Paint" ? Paint(land, text, w) : new() { ["Heights"] = TerrainBrush.HeightsText(land, text["Heights"], w) };
            var changed = new Dictionary<string, object>();
            foreach (var (field, now) in fields)
            {
                var (was, fresh) = (TerrainData.Bands(text[field]) ?? [], TerrainData.Bands(now)!);
                var bands = new Dictionary<string, string>();
                for (int n = 0; n < fresh.Length; n++)
                    if (n >= was.Length || was[n] != fresh[n]) bands[n.ToString(System.Globalization.CultureInfo.InvariantCulture)] = fresh[n];
                text[field] = now;
                changed[field] = new Dictionary<string, object> { ["count"] = fresh.Length, ["bands"] = bands };
            }
            result[id] = changed;
        }
        dirty.Clear();
        return new Dictionary<string, object> { ["lands"] = result };
    }

    private static Dictionary<string, string> Paint(LandGrid land, Dictionary<string, string> text, BrushWindow w)
    {
        var (paint, paint2) = TerrainBrush.PaintText(land, text["Paint"], text["Paint2"], w);
        var fields = new Dictionary<string, string> { ["Paint"] = paint };
        if (paint2 is not null) fields["Paint2"] = paint2;
        return fields;
    }
}
