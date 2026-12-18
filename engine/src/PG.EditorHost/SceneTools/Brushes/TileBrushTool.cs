using System.Numerics;
using PG.Core;
using PG.Core.Tiles;
using PG.Rendering;

namespace PG.EditorHost.SceneTools.Brushes;

/// <summary>
/// Кисть плиток (инструмент «Плитки»): кладёт выбранную плитку в клетку Tilemap под курсором, Ctrl — стирает. Клетку
/// ищет на плоскости XY самого поля (с его местом, поворотом и масштабом). Весь мазок — одна отмена у редактора.
/// </summary>
public sealed class TileBrushTool(SceneView view) : ISceneBrush
{
    private string anchor = "", target = "";
    private int tile;
    private bool erasing, dirty;
    private TileGrid grid = new();
    private Vector2 cell = Vector2.One;
    private Matrix4x4 place = Matrix4x4.Identity, back = Matrix4x4.Identity;

    public string Name => "tiles";

    public void Use(ComponentReader settings)
    {
        anchor = settings.Text("anchor", "");
        tile = Math.Max(0, (int)settings.Float("tile", 0));
    }

    public bool Down(Vector2 at, SceneLens lens, bool additive)
    {
        dirty = false;
        if (!view.Records.All.TryGetValue(anchor, out var record) || !view.Records.IsActive(anchor) || !record.Components.TryGetValue("Tilemap", out var json)
            || view.Find(anchor) is not { } entity) return false;
        var tilemap = new ComponentReader(json);
        target = anchor;
        erasing = additive;
        grid = TileGrid.Read(tilemap.Text("Tiles", ""));
        cell = tilemap.Vector2("CellSize", Vector2.One);
        if (cell.X <= 0 || cell.Y <= 0) cell = Vector2.One;
        entity.Transform.UpdateWorldMatrix();
        place = entity.Transform.WorldMatrix.ToNumerics();
        Matrix4x4.Invert(place, out back);
        if (Cell(at, lens) is null) return false;
        Move(at, lens);
        return true;
    }

    /// <summary>Клетка поля под курсором; null — луч не пересекает плоскость поля.</summary>
    public (int X, int Y)? Cell(Vector2 at, SceneLens lens)
    {
        var center = place.Translation;
        var normal = Vector3.Normalize(Vector3.TransformNormal(Vector3.UnitZ, place));
        if (lens.OnPlane(at, center, normal) is not { } point) return null;
        var local = Vector3.Transform(point, back);
        return ((int)MathF.Floor(local.X / cell.X), (int)MathF.Floor(local.Y / cell.Y));
    }

    public void Move(Vector2 at, SceneLens lens)
    {
        if (target.Length == 0 || Cell(at, lens) is not { } found) return;
        dirty |= erasing ? grid.Clear(found.X, found.Y) : grid.Set(found.X, found.Y, tile);
    }

    /// <summary>{"tiles": {поле: строка Tiles}} — редактор записывает её одной отменой на мазок.</summary>
    public Dictionary<string, object>? Take()
    {
        if (!dirty) return null;
        dirty = false;
        return new Dictionary<string, object> { ["tiles"] = new Dictionary<string, string> { [target] = grid.Write() } };
    }
}
