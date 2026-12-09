using System.Collections.Concurrent;
using System.Numerics;
using System.Text.Json;
using PG.Core;
using PG.Core.Terrains;
using PG.Rendering;
using PG.Rendering.Views;
using PG.Simulation;
using Stride.Engine;

namespace PG.EditorHost;

/// <summary>Земля и лес идущей игры: копать, красить, сажать и рубить из кода. Правки копятся и применяются раз в кадр.</summary>
public sealed class PlayLands : ILands
{
    private readonly SceneDrawing drawing;
    private readonly ScenePhysics physics;
    private readonly Action roadChanged;
    private readonly ConcurrentQueue<LandEdit> edits = new();
    private readonly Dictionary<string, TerrainGrid> touched = [];          // что код игры уже менял
    private readonly HashSet<string> cut = [];                              // лес, который изменили
    private readonly Lock gate = new();
    private bool started;

    /// <summary>roadChanged — врагам нужна новая дорога.</summary>
    public PlayLands(World world, SceneDrawing drawing, ScenePhysics physics, Action roadChanged)
    {
        (this.drawing, this.physics, this.roadChanged) = (drawing, physics, roadChanged);
        world.Lands = this;
    }

    private SceneView View => drawing.View;

    private IEnumerable<(string Id, Entity Entity, TerrainGrid Grid, Vector3 Center)> Lands =>
        View.Records.With("Terrain").Select(r => r.Key).Where(View.Records.IsActive).Select(id => (Id: id, Entity: View.Find(id))).Where(l => l.Entity is not null)
            .Select(l => (l.Id, l.Entity!, drawing.Lands.GridOf(l.Entity!), Center(l.Entity!))).Where(l => l.Item3 is not null).Select(l => (l.Id, l.Item2, l.Item3!, l.Item4));

    private IEnumerable<(string Id, Entity Entity, TreeMark Mark)> Groves
    {
        get
        {
            foreach (var (id, _) in View.Records.With("Trees").Concat(View.Records.With("Scatter")))
                if (View.Records.IsActive(id) && View.Find(id) is { } entity && entity.Get<TreeMark>() is { } mark) yield return (id, entity, mark);
        }
    }

    private static Vector3 Center(Entity entity)
    {
        entity.Transform.UpdateWorldMatrix();
        return entity.Transform.WorldMatrix.TranslationVector.ToNumerics();
    }

    private static Vector2 Local(Vector3 place, Vector3 center) => new(place.X - center.X, place.Z - center.Z);

    /// <summary>Земля, какой она стала; null — код её не трогал.</summary>
    public float[]? HeightsOf(string id) => touched.GetValueOrDefault(id)?.Heights;

    /// <summary>В редакторе поправили сцену: стволы могли сдвинуться.</summary>
    public void Changed() => started = false;

    // --- раз в кадр -------------------------------------------------------------------------------------
    public void Step()
    {
        if (!started)
        {
            started = true;
            foreach (var grove in Groves) cut.Add(grove.Id);
        }
        Apply();
        lock (gate)
        {
            if (cut.Count == 0) return;
            foreach (var (id, entity, mark) in Groves)
                if (cut.Contains(id)) Grow(id, entity, mark);
            cut.Clear();
        }
    }

    private void Apply()
    {
        if (edits.IsEmpty) return;
        var lands = Lands.ToArray();
        var areas = new LandArea[lands.Length];
        Array.Fill(areas, LandArea.None);
        bool shape = false;
        while (edits.TryDequeue(out var edit))
            for (int i = 0; i < lands.Length; i++)
            {
                var changed = Touch(lands[i].Grid, edit, lands[i].Center);
                areas[i] = areas[i].And(changed);
                shape |= edit.Tool != LandTool.Paint && !changed.Empty;
            }
        for (int i = 0; i < lands.Length; i++)
            if (!areas[i].Empty) Show(lands[i].Id, lands[i].Entity, lands[i].Grid, areas[i], shape);
        if (shape) Settle();
    }

    private void Show(string id, Entity entity, TerrainGrid grid, LandArea area, bool shape)
    {
        touched[id] = grid;
        drawing.Lands.Reshape(entity, area);
        if (shape) physics.Reshape(id, grid.Heights, area);
    }

    /// <summary>Земля другая: деревья опускаются вместе с ней, враги ищут новую дорогу, свет — новые стены.</summary>
    private void Settle()
    {
        foreach (var grove in Groves) cut.Add(grove.Id);
        roadChanged();
        drawing.Light.SceneChanged();
    }

    private static LandArea Touch(TerrainGrid grid, in LandEdit edit, Vector3 center)
    {
        var at = Local(edit.Place, center);
        switch (edit.Tool)
        {
            case LandTool.Raise: return LandBrush.Raise(grid.Heights, grid.Side, grid.Size, at, edit.Radius, edit.Amount);
            case LandTool.Flatten: return LandBrush.Flatten(grid.Heights, grid.Side, grid.Size, at, edit.Radius, edit.Place.Y - center.Y, edit.Amount);
            case LandTool.Smooth: return LandBrush.Smooth(grid.Heights, grid.Side, grid.Size, at, edit.Radius, edit.Amount);
            default:
                var paint = System.Runtime.InteropServices.MemoryMarshal.AsBytes(grid.Colors.AsSpan()).ToArray();
                var area = LandBrush.Paint(paint, grid.Side, grid.Size, at, edit.Radius, Math.Clamp(edit.Layer, 1, TerrainData.Layers) - 1, edit.Amount);
                System.Runtime.InteropServices.MemoryMarshal.Cast<byte, Stride.Core.Mathematics.Color>(paint).CopyTo(grid.Colors);
                return area;
        }
    }

    private void Grow(string id, Entity entity, TreeMark mark)
    {
        var parts = View.Records.All[id].Components;
        var c = new ComponentReader(parts.TryGetValue("Trees", out var forest) ? forest : parts["Scatter"]);
        drawing.Trees.Ready(mark);
        bool solid = c.Bool("Collider", forest.ValueKind != System.Text.Json.JsonValueKind.Undefined);
        float radius = Math.Max(.02f, c.Float("TrunkRadius", .25f)), height = Math.Max(.1f, c.Float("TrunkHeight", 3));
        var trunk = new BodySetup { Shape = Shape.Cylinder, Size = new Vector3(radius * 2, height, radius * 2), Center = new Vector3(0, height / 2, 0), Friction = .6f };
        physics.Grow(id, trunk, solid ? [.. mark.Places.Select(t => drawing.Trees.PlaceOf(entity, t, mark.Sink))] : []);
    }

    // --- из кода игры -------------------------------------------------------------------------------------
    public void Edit(LandEdit edit) => edits.Enqueue(edit);

    public float? Height(Vector3 place) => drawing.Lands.HeightAt(place.X, place.Z);

    public Vector3 Normal(Vector3 place)
    {
        const float Near = .5f;
        float middle = Height(place) ?? 0;
        float H(float x, float z) => Height(place + new Vector3(x, 0, z)) ?? middle;
        return Vector3.Normalize(new Vector3(H(-Near, 0) - H(Near, 0), 4 * Near, H(0, -Near) - H(0, Near)));
    }

    public int Layer(Vector3 place)
    {
        foreach (var (_, grid, at) in drawing.Lands.All)
        {
            int x = (int)MathF.Round((place.X - at.X) / grid.Step + (grid.Side - 1) / 2f), z = (int)MathF.Round((place.Z - at.Z) / grid.Step + (grid.Side - 1) / 2f);
            if (x < 0 || z < 0 || x >= grid.Side || z >= grid.Side) continue;
            var c = grid.Colors[z * grid.Side + x];
            byte most = Math.Max(Math.Max(c.R, c.G), Math.Max(c.B, c.A));
            return c.R == most ? 1 : c.G == most ? 2 : c.B == most ? 3 : 4;
        }
        return 0;
    }

    public int RemoveTrees(Vector3 place, float radius)
    {
        lock (gate)
        {
            int count = 0;
            foreach (var (id, entity, mark) in Groves)
            {
                int gone = TreeData.RemoveNear(mark.Places, Local(place, Center(entity)), radius);
                if (gone > 0) Cut(id, mark);
                count += gone;
            }
            return count;
        }
    }

    public void PlantTree(string id, Vector3 place, float scale)
    {
        lock (gate)
            foreach (var grove in Groves)
                if (grove.Id == id && grove.Mark.Places.Count < TreeData.Most)
                {
                    var at = Local(place, Center(grove.Entity));
                    grove.Mark.Places.Add(new TreePlace(at.X, at.Y, (at.X * 12.9898f + at.Y * 78.233f) % MathF.Tau, scale));
                    Cut(id, grove.Mark);
                }
    }

    private void Cut(string id, TreeMark mark)
    {
        cut.Add(id);
        mark.Kept = true;
        mark.Changed();
    }

    public Tree? NearestTree(Vector3 place, float radius)
    {
        lock (gate)
        {
            Tree? best = null;
            float nearest = radius;
            foreach (var (id, entity, mark) in Groves)
            {
                var at = Local(place, Center(entity));
                foreach (var tree in mark.Places)
                    if ((new Vector2(tree.X, tree.Z) - at).Length() is var far && far <= nearest)
                        (nearest, best) = (far, new Tree(new ObjectLink(id), drawing.Trees.PlaceOf(entity, tree, mark.Sink), tree.Scale));
            }
            return best;
        }
    }

    // --- сохранение -------------------------------------------------------------------------------------
    private sealed record Saved(string Heights, string Paint);

    private sealed record SavedAll(Dictionary<string, Saved> Lands, Dictionary<string, string> Trees);

    public string Save()
    {
        Apply();
        var lands = touched.ToDictionary(t => t.Key, t => new Saved(
            TreeData.Pack(System.Runtime.InteropServices.MemoryMarshal.AsBytes(t.Value.Heights.AsSpan())), TreeData.Pack(System.Runtime.InteropServices.MemoryMarshal.AsBytes(t.Value.Colors.AsSpan()))));
        lock (gate) return JsonSerializer.Serialize(new SavedAll(lands, Groves.ToDictionary(g => g.Id, g => TreeData.Write(g.Mark.Places))));
    }

    public void Load(string saved)
    {
        SavedAll? all;
        try
        {
            all = JsonSerializer.Deserialize<SavedAll>(saved);
        }
        catch (JsonException)
        {
            return;
        }
        foreach (var (id, entity, grid, _) in Lands.ToArray())
        {
            // о нетронутой земле в сохранении ни слова: она снова такая, как в сцене
            if (all is null || all.Lands?.GetValueOrDefault(id) is null && !touched.ContainsKey(id)) continue;
            var scene = new ComponentReader(View.Records.All[id].Components["Terrain"]);
            var one = all.Lands?.GetValueOrDefault(id) ?? new Saved(scene.Text("Heights", ""), scene.Text("Paint", ""));
            TerrainData.Heights(one.Heights, grid.Side).CopyTo(grid.Heights, 0);
            // краска из сцены — ещё без правил раскраски; из сохранения — уже с ними
            var paint = TerrainData.Paint(one.Paint, grid.Side);
            if (all.Lands?.GetValueOrDefault(id) is null) paint = PaintRule.Apply(paint, grid.Heights, grid.Side, grid.Size, PaintRule.Read(scene.Json("Rules")));
            System.Runtime.InteropServices.MemoryMarshal.Cast<byte, Stride.Core.Mathematics.Color>(paint).CopyTo(grid.Colors);
            Show(id, entity, grid, new LandArea(0, 0, grid.Side - 1, grid.Side - 1), true);
        }
        lock (gate)
            foreach (var (id, _, mark) in Groves)
            {
                if (all?.Trees?.GetValueOrDefault(id) is not { } trees) continue;
                mark.Places.Clear();
                mark.Places.AddRange(TreeData.Read(trees));
                mark.Kept = true;
                mark.Changed();
            }
        Settle();
    }
}
