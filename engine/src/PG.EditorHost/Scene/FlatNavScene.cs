using System.Numerics;
using PG.Core;
using PG.Navigation.Flat;
using PG.Rendering;
using PG.Simulation;

namespace PG.EditorHost;

/// <summary>
/// Твёрдое для 2D-навигации: всё неподвижное с Collider2D, Tilemap с Collision и Collider 3D там, где его пересекает
/// плоскость игры (Z = 0). Ещё — где лежат поля плиток: пол без стен тоже должен попасть в сетку.
/// </summary>
public static class FlatNavScene
{
    public static (List<FlatShape> Shapes, Vector2 Low, Vector2 High) Collect(SceneView view)
    {
        var shapes = new List<FlatShape>();
        var (low, high) = (new Vector2(float.MaxValue), new Vector2(float.MinValue));
        foreach (var (id, record) in view.Records.All)
        {
            if (!view.Records.IsActive(id) || record.Components.ContainsKey("Door") || Characters.Bodies.Any(record.Components.ContainsKey)) continue;
            bool tiles = record.Components.ContainsKey("Tilemap"), flat = tiles || record.Components.ContainsKey("Collider2D");
            if (!flat && !record.Components.ContainsKey("Collider")) continue;
            var body = BodyReader.Read(view.Records, id, i => ScenePhysics.BoxOf(view, i));
            if (tiles && body is null && TileArea(view, id) is { } area)
                (low, high) = (Vector2.Min(low, area.Low), Vector2.Max(high, area.High));
            if (body is not { Motion: Motion.Static, Sensor: false } solid) continue;
            int before = shapes.Count;
            Add(shapes, solid, flat);
            for (int index = before; index < shapes.Count; index++)
                (low, high) = (Vector2.Min(low, shapes[index].Low), Vector2.Max(high, shapes[index].High));
        }
        return (shapes, low, high);
    }

    private static void Add(List<FlatShape> to, BodySetup body, bool flat)
    {
        float slice = flat ? body.Position.Z : 0;
        var center = body.Position + Vector3.Transform(body.Center, body.Rotation);
        switch (body.Shape)
        {
            case Shape.Mesh when body.Solid is { } solid && flat:          // поле плиток: коробка на каждый ряд
                for (int first = 0; first + 7 < solid.Points.Length; first += 8)
                {
                    var (cornerLow, cornerHigh) = (solid.Points[first] * body.SolidScale, solid.Points[first + 7] * body.SolidScale);
                    var middle = body.Position + Vector3.Transform((cornerLow + cornerHigh) / 2, body.Rotation);
                    to.Add(new FlatBox(middle, body.Rotation, (cornerHigh - cornerLow) / 2, slice));
                }
                break;
            case Shape.Sphere:
                float radius = body.Size.X / 2, depth = flat ? 0 : center.Z - slice;
                if (radius * radius > depth * depth) to.Add(new FlatCircle(new Vector2(center.X, center.Y), MathF.Sqrt(radius * radius - depth * depth)));
                break;
            case Shape.Capsule when flat || MathF.Abs(center.Z) < body.Size.X / 2:
                var along = Vector3.Transform(Vector3.UnitY, body.Rotation) * Math.Max(0, body.Size.Y / 2 - body.Size.X / 2);
                to.Add(new FlatCapsule(new Vector2(center.X - along.X, center.Y - along.Y), new Vector2(center.X + along.X, center.Y + along.Y), body.Size.X / 2));
                break;
            case Shape.Box or Shape.Cylinder:
                to.Add(new FlatBox(center, body.Rotation, body.Size / 2, slice));
                break;
        }
    }

    /// <summary>Где лежит поле плиток без твёрдого (пол): его углы в мире.</summary>
    private static (Vector2 Low, Vector2 High)? TileArea(SceneView view, string id)
    {
        var reader = new ComponentReader(view.Records.All[id].Components["Tilemap"]);
        var grid = PG.Core.Tiles.TileGrid.Read(reader.Text("Tiles", ""));
        if (grid.Count == 0) return null;
        var place = BodyReader.WorldOf(view.Records, id);
        var cell = reader.Vector2("CellSize", Vector2.One);
        var (low, high) = (new Vector2(float.MaxValue), new Vector2(float.MinValue));
        foreach (var (from, to, y) in grid.Runs())
            foreach (var corner in (ReadOnlySpan<Vector2>)[new(from * cell.X, y * cell.Y), new((to + 1) * cell.X, (y + 1) * cell.Y)])
            {
                var world = place.Position + Vector3.Transform(new Vector3(corner, 0) * place.Scale, place.Rotation);
                (low, high) = (Vector2.Min(low, new Vector2(world.X, world.Y)), Vector2.Max(high, new Vector2(world.X, world.Y)));
            }
        return (low, high);
    }
}
