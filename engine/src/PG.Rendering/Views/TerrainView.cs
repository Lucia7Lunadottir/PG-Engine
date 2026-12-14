using System.Runtime.CompilerServices;
using PG.Core;
using PG.Core.Terrains;
using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Graphics;
using Stride.Rendering;
using Buffer = Stride.Graphics.Buffer;

namespace PG.Rendering.Views;

/// <summary>Земля кусками: дальние проще, а после кисти пересчитываются только задетые.</summary>
public sealed class TerrainView(GraphicsDevice device, Assets.AssetLibrary assets, GroundMarks marks) : IComponentView
{
    private sealed class Land
    {
        public TerrainGrid? Grid;
        public TerrainChunk[] Chunks = [];
        public ModelComponent? Model;
        public TerrainMaterial? Material;
        public readonly TerrainPatch Patch = new();
    }

    private readonly Lazy<Buffer> indices = new(() => TerrainChunk.Indices(device));
    private readonly ConditionalWeakTable<Entity, Land> lands = [];
    private readonly List<(Entity Entity, Land Land)> live = [];

    public string Component => "Terrain";

    public void Show(Entity entity, ComponentReader c)
    {
        if (!lands.TryGetValue(entity, out var land)) lands.Add(entity, land = new Land());
        if (land is { Grid: { } known, Model: { } shown } && land.Patch.Apply(known, c, (known.Side - 1) / TerrainChunk.Cells) is { } touched)
        {
            Patched(entity, land, known, shown, c, touched);
            return;
        }
        var (old, grid) = (land.Grid, Read(c));
        land.Grid = grid;
        Version++;
        int across = (grid.Side - 1) / TerrainChunk.Cells;
        bool fresh = old is null || old.Side != grid.Side || old.Size != grid.Size;
        if (fresh)
        {
            foreach (var chunk in land.Chunks) chunk.Dispose();
            land.Chunks = [.. Enumerable.Range(0, across * across).Select(i => new TerrainChunk(i % across * TerrainChunk.Cells, i / across * TerrainChunk.Cells))];
        }
        var changed = new bool[land.Chunks.Length];
        Parallel.For(0, land.Chunks.Length, i =>
        {
            if (changed[i] = fresh || Differs(old!, grid, i % across, i / across)) land.Chunks[i].Build(grid);
        });
        var model = new Model();
        for (int i = 0; i < changed.Length; i++)
        {
            if (changed[i]) land.Chunks[i].Upload(device, indices.Value);
            model.Meshes.Add(land.Chunks[i].Mesh!);
        }
        // свой материал из Shader Graph (доли слоёв — узел TerrainLayers) или обычные четыре слоя
        if (c.Text("Material", "") is { Length: > 0 } own && assets.Look(own) is { } look)
            model.Materials.Add(assets.Materials.Create(look));
        else
        {
            land.Material ??= new TerrainMaterial(device);
            land.Material.Show(c, assets.Picture, marks.Picture);
            model.Materials.Add(land.Material.Material);
        }
        entity.Add(land.Model = new ModelComponent(model));
        GpuParts.Name(land.Model, "land");
        if (!live.Exists(l => l.Land == land)) live.Add((entity, land));
        land.Patch.Remember(grid, c);
    }

    /// <summary>Мазок кистью: та же модель и те же массивы, перестраиваются только задетые куски.</summary>
    private void Patched(Entity entity, Land land, TerrainGrid known, ModelComponent shown, ComponentReader c, bool[] touched)
    {
        var grid = land.Grid = known with { Version = known.Version + 1 };
        Version++;
        Parallel.For(0, land.Chunks.Length, i =>
        {
            if (touched[i]) land.Chunks[i].Build(grid);
        });
        for (int i = 0; i < touched.Length; i++)
            if (touched[i]) land.Chunks[i].Refresh(device);
        entity.Add(shown);
    }

    /// <summary>Земля этого объекта; null — её нет.</summary>
    public TerrainGrid? GridOf(Entity entity) => lands.TryGetValue(entity, out var land) && land.Model?.Entity is not null ? land.Grid : null;

    /// <summary>Вся земля сцены и где она стоит.</summary>
    public IEnumerable<(Entity Entity, TerrainGrid Grid, Vector3 Center)> All
    {
        get
        {
            foreach (var (entity, land) in live)
                if (land is { Grid: { } grid, Model.Entity: not null } && entity.InScene())
                    yield return (entity, grid, entity.Transform.WorldMatrix.TranslationVector);
        }
    }

    /// <summary>Меняется, когда земля другая.</summary>
    public int Version { get; private set; }

    /// <summary>Высота земли в этом месте мира; null — её там нет.</summary>
    public float? HeightAt(float x, float z)
    {
        float? best = null;
        foreach (var (_, grid, center) in All)
            if (LandBrush.Height(grid.Heights, grid.Side, grid.Size, new(x - center.X, z - center.Z)) is { } h && !(best >= h + center.Y))
                best = h + center.Y;
        return best;
    }

    /// <summary>Что земля знает о точке мира: высота, крутизна, доли слоёв краски (с правилами раскраски). null — земли тут нет.</summary>
    public LandSample? SampleAt(float x, float z)
    {
        (TerrainGrid Grid, Vector3 Center, float Height)? best = null;
        foreach (var (_, grid, center) in All)
            if (LandBrush.Height(grid.Heights, grid.Side, grid.Size, new(x - center.X, z - center.Z)) is { } h && !(best?.Height >= h + center.Y))
                best = (grid, center, h + center.Y);
        if (best is not { } b) return null;
        int ix = Math.Clamp((int)MathF.Round((x - b.Center.X + b.Grid.Size / 2) / b.Grid.Step), 0, b.Grid.Side - 1);
        int iz = Math.Clamp((int)MathF.Round((z - b.Center.Z + b.Grid.Size / 2) / b.Grid.Step), 0, b.Grid.Side - 1);
        var shares = new float[TerrainData.Layers];
        for (int n = 0; n < shares.Length; n++)
            shares[n] = b.Grid.Weights[(iz * b.Grid.Side + ix) * TerrainData.Layers + n] / 255f;
        return new LandSample(b.Height, PaintRule.SlopeAt(b.Grid.Heights, b.Grid.Side, b.Grid.Step, ix, iz), shares);
    }

    /// <summary>Землю копнули в игре: массивы уже новые, показать.</summary>
    public void Reshape(Entity entity, LandArea area)
    {
        if (!lands.TryGetValue(entity, out var land) || land.Grid is not { } grid) return;
        land.Grid = grid with { Version = grid.Version + 1 };
        Version++;
        var changed = land.Chunks.Where(c => c.Area.Touches(area)).ToArray();
        Parallel.ForEach(changed, c => c.Build(grid));
        foreach (var chunk in changed) chunk.Refresh(device);
    }

    private int linked = -1, shown;

    /// <summary>Земель несколько: на стыках свет считается по высотам соседа. Пересчитываются только куски у края.</summary>
    private void Link()
    {
        if (linked == Version) return;
        linked = Version;
        var all = All.ToArray();
        if (all.Length < 2) return;
        foreach (var (entity, grid, center) in all)
        {
            var others = all.Where(o => o.Entity != entity && o.Grid.Side == grid.Side && o.Grid.Size == grid.Size).ToArray();
            grid.Outside = (x, z) => Beyond(others, grid, center, x, z);
            var edge = lands.GetOrCreateValue(entity).Chunks.Where(c => c.Area is var a && (a.X0 < 0 || a.Z0 < 0 || a.X1 >= grid.Side || a.Z1 >= grid.Side)).ToArray();
            Parallel.ForEach(edge, c => c.Build(grid));
            foreach (var chunk in edge) chunk.Refresh(device);
        }
    }

    private static float? Beyond((Entity Entity, TerrainGrid Grid, Vector3 Center)[] others, TerrainGrid grid, Vector3 center, int x, int z)
    {
        int cells = grid.Side - 1;
        foreach (var (_, other, at) in others)
        {
            int ox = x - (int)MathF.Round((at.X - center.X) / grid.Step), oz = z - (int)MathF.Round((at.Z - center.Z) / grid.Step);
            if (ox >= 0 && oz >= 0 && ox <= cells && oz <= cells)
                return other.Heights[oz * grid.Side + ox] + at.Y - center.Y;
        }
        return null;
    }

    /// <summary>Перед кадром: какой кусок насколько подробно рисовать.</summary>
    public void Update(Vector3 eye, float fieldOfView, int height)
    {
        int seen = live.Count(l => l.Entity.InScene());
        if (seen != shown) (shown, Version) = (seen, Version + 1);        // землю включили или выключили
        Link();
        float pixels = height / (2 * MathF.Tan(MathUtil.DegreesToRadians(fieldOfView) / 2));
        for (int i = live.Count - 1; i >= 0; i--)
        {
            var (entity, land) = live[i];
            if (land.Model?.Entity is null)
            {
                foreach (var chunk in land.Chunks) chunk.Dispose();     // землю убрали: память видеокарты вернуть сразу
                lands.Remove(entity);
                live.RemoveAt(i);
                Version++;
                continue;
            }
            foreach (var chunk in land.Chunks)
                chunk.Choose(eye - entity.Transform.WorldMatrix.TranslationVector, pixels, land.Grid!.Step);
        }
    }

    /// <summary>Край захватывает соседнюю точку: от неё зависит свет на границе.</summary>
    private static bool Differs(TerrainGrid a, TerrainGrid b, int cx, int cz)
    {
        int n = b.Side, left = Math.Max(0, cx * TerrainChunk.Cells - 1), right = Math.Min(n, (cx + 1) * TerrainChunk.Cells + 2);
        for (int z = Math.Max(0, cz * TerrainChunk.Cells - 1); z < Math.Min(n, (cz + 1) * TerrainChunk.Cells + 2); z++)
        {
            int at = z * n + left;
            if (!a.Heights.AsSpan(at, right - left).SequenceEqual(b.Heights.AsSpan(at, right - left))
                || !a.Weights.AsSpan(at * TerrainData.Layers, (right - left) * TerrainData.Layers).SequenceEqual(b.Weights.AsSpan(at * TerrainData.Layers, (right - left) * TerrainData.Layers))) return true;
        }
        return false;
    }

    private static TerrainGrid Read(ComponentReader c)
    {
        int side = TerrainData.Side(c);
        // сплайны и правила раскраски ложатся поверх лепки и краски кистью при каждой сборке: поля в файле не меняются
        var (heights, paint) = LandShape.Read(c);
        float size = c.Float("Size", 100f);
        return new TerrainGrid(side, size, heights, paint);       // сколько какого слоя: красит шейдер
    }
}
