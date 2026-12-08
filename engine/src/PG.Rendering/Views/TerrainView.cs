using System.Runtime.CompilerServices;
using PG.Core;
using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Graphics;
using Stride.Rendering;
using Buffer = Stride.Graphics.Buffer;

namespace PG.Rendering.Views;

/// <summary>Земля кусками: дальние проще, а после кисти пересчитываются только задетые.</summary>
public sealed class TerrainView(GraphicsDevice device, Materials materials) : IComponentView
{
    private sealed class Land
    {
        public TerrainGrid? Grid;
        public TerrainChunk[] Chunks = [];
        public ModelComponent? Model;
    }

    private readonly Lazy<Material> material = new(materials.VertexColored);
    private readonly Lazy<Buffer> indices = new(() => TerrainChunk.Indices(device));
    private readonly ConditionalWeakTable<Entity, Land> lands = [];
    private readonly List<(Entity Entity, Land Land)> live = [];

    public string Component => "Terrain";

    public void Show(Entity entity, ComponentReader c)
    {
        if (!lands.TryGetValue(entity, out var land)) lands.Add(entity, land = new Land());
        var (old, grid) = (land.Grid, Read(c));
        land.Grid = grid;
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
        model.Materials.Add(material.Value);
        entity.Add(land.Model = new ModelComponent(model));
        if (!live.Exists(l => l.Land == land)) live.Add((entity, land));
    }

    /// <summary>Перед кадром: какой кусок насколько подробно рисовать.</summary>
    public void Update(Vector3 eye, float fieldOfView, int height)
    {
        float pixels = height / (2 * MathF.Tan(MathUtil.DegreesToRadians(fieldOfView) / 2));
        for (int i = live.Count - 1; i >= 0; i--)
        {
            var (entity, land) = live[i];
            if (land.Model?.Entity is null)
            {
                foreach (var chunk in land.Chunks) chunk.Dispose();     // землю убрали: память видеокарты вернуть сразу
                lands.Remove(entity);
                live.RemoveAt(i);
                continue;
            }
            foreach (var chunk in land.Chunks) chunk.Choose(eye - entity.Transform.WorldMatrix.TranslationVector, pixels, land.Grid!.Step);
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
                || !a.Colors.AsSpan(at, right - left).SequenceEqual(b.Colors.AsSpan(at, right - left))) return true;
        }
        return false;
    }

    private static TerrainGrid Read(ComponentReader c)
    {
        int side = TerrainData.Side(c);
        var paint = TerrainData.Paint(c.Text("Paint", ""), side);
        var layers = new System.Numerics.Vector3[TerrainData.Layers];
        for (int i = 0; i < layers.Length; i++) layers[i] = c.Color($"Layer{i + 1}", new(.4f, .6f, .3f));
        var colors = new Color[side * side];
        Parallel.For(0, side, z =>
        {
            for (int i = z * side; i < (z + 1) * side; i++) colors[i] = Blend(paint.AsSpan(i * TerrainData.Layers, TerrainData.Layers), layers);
        });
        return new TerrainGrid(side, c.Float("Size", 100f), TerrainData.Heights(c.Text("Heights", ""), side), colors);
    }

    private static Color Blend(ReadOnlySpan<byte> weights, System.Numerics.Vector3[] layers)
    {
        System.Numerics.Vector3 sum = default;
        float total = 0;
        for (int i = 0; i < layers.Length; i++) { sum += layers[i] * weights[i]; total += weights[i]; }
        sum /= Math.Max(total, 1f);
        return new Color(sum.X, sum.Y, sum.Z, 1f);
    }
}
