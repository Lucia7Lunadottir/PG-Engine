using System.Runtime.CompilerServices;
using PG.Core;
using PG.Core.Terrains;
using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Graphics;
using Stride.Rendering;
using Buffer = Stride.Graphics.Buffer;

namespace PG.Rendering.Views;

/// <summary>
/// Земля кусками: дальние проще, а после кисти пересчитываются только задетые.
/// <para>
/// Куски — деревом: мелкие (64 клетки) и над ними большие, каждый вчетверо шире — до одного на всю землю. Перед кадром
/// выбираются те, которых хватает с этого расстояния: рядом с камерой мелкие, вдали большие. Так в кадре десятки кусков,
/// какой бы большой ни была земля (замер 14.12: земля 1025×1025 — 256 кусков, 7 мс процессора на рисование).
/// </para>
/// </summary>
public sealed class TerrainView(GraphicsDevice device, Assets.AssetLibrary assets, GroundMarks marks) : IComponentView
{
    private sealed class Land
    {
        public TerrainGrid? Grid;
        /// <summary>Все куски: сначала мелкие (рядами, как клетки земли), за ними большие — уровень за уровнем.</summary>
        public TerrainChunk[] Chunks = [];
        /// <summary>Из каких четырёх кусков помельче состоит кусок; у мелких — null.</summary>
        public int[]?[] Children = [];
        /// <summary>С каких кусков начинается выбор: один на всю землю (или все мелкие, если землю не поделить пополам).</summary>
        public int[] Roots = [];
        /// <summary>Какие куски рисуются сейчас.</summary>
        public int[] Drawn = [];
        public ModelComponent? Model;
        /// <summary>Тень земли — свои куски, проще (<see cref="TerrainChunk.ShadowError"/>); видит её только свет.</summary>
        public ModelComponent? Shadow;
        public int[] ShadowDrawn = [];
        public Material? Look;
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
            Split(land, across);
        }
        var changed = new bool[land.Chunks.Length];
        int small = across * across;
        Parallel.For(0, small, i => changed[i] = fresh || Differs(old!, grid, i % across, i / across));
        for (int i = small; i < changed.Length; i++)                // большой кусок — если поменялся хоть один под ним
            changed[i] = land.Children[i]!.Any(child => changed[child]);
        Parallel.For(0, land.Chunks.Length, i =>
        {
            if (changed[i]) land.Chunks[i].Build(grid);
        });
        for (int i = 0; i < changed.Length; i++)
            if (changed[i]) land.Chunks[i].Upload(device, indices.Value);
        // свой материал из Shader Graph (доли слоёв — узел TerrainLayers) или обычные четыре слоя
        if (c.Text("Material", "") is { Length: > 0 } own && assets.Look(own) is { } look)
            land.Look = assets.Materials.Create(look);
        else
        {
            land.Material ??= new TerrainMaterial(device);
            land.Material.Show(c, assets.Picture, marks.Picture);
            land.Look = land.Material.Material;
        }
        if (fresh) land.Drawn = land.ShadowDrawn = land.Roots;      // какие куски нужны на самом деле — решит Update перед кадром
        entity.Add(land.Model = new ModelComponent(ModelOf(land, land.Drawn, false)) { IsShadowCaster = false });
        ShowShadow(entity, land);
        GpuParts.Name(land.Model, "land");
        GpuParts.Name(land.Shadow!, "land shadow");
        if (!live.Exists(l => l.Land == land)) live.Add((entity, land));
        land.Patch.Remember(grid, c);
    }

    /// <summary>Тень земли — на своём дочернем объекте: двух ModelComponent на одном объекте Stride не допускает.</summary>
    private static void ShowShadow(Entity entity, Land land)
    {
        var model = ModelOf(land, land.ShadowDrawn, true);
        if (land.Shadow?.Entity is { } child && child.GetParent() == entity)
        {
            land.Shadow.Model = model;
            return;
        }
        land.Shadow = new ModelComponent(model) { IsShadowCaster = true, RenderGroup = Animation.ModelBatch.ShadowOnly };
        entity.AddChild(new Entity("Land shadow") { land.Shadow });
    }

    /// <summary>Куски земли деревом: across × across мелких и над ними большие, пока землю можно делить пополам.</summary>
    private static void Split(Land land, int across)
    {
        var chunks = new List<TerrainChunk>();
        var children = new List<int[]?>();
        for (int i = 0; i < across * across; i++)
        {
            chunks.Add(new TerrainChunk(i % across * TerrainChunk.Cells, i / across * TerrainChunk.Cells));
            children.Add(null);
        }
        int below = 0;                                              // где в списке начинается уровень помельче
        bool halves = across > 0 && (across & (across - 1)) == 0;   // 2, 4, 8, 16… — иначе большие куски не сложить
        for (int stride = 2; halves && stride <= across; stride *= 2)
        {
            int side = across / stride, fine = side * 2, start = chunks.Count;
            for (int z = 0; z < side; z++)
            for (int x = 0; x < side; x++)
            {
                chunks.Add(new TerrainChunk(x * stride * TerrainChunk.Cells, z * stride * TerrainChunk.Cells, stride));
                int corner = below + z * 2 * fine + x * 2;
                children.Add([corner, corner + 1, corner + fine, corner + fine + 1]);
            }
            below = start;
        }
        land.Chunks = [.. chunks];
        land.Children = [.. children];
        land.Roots = halves ? [.. Enumerable.Range(below, chunks.Count - below)] : [.. Enumerable.Range(0, chunks.Count)];
    }

    /// <summary>Модель из кусков, которые рисуются сейчас (для глаза или для тени).</summary>
    private static Model ModelOf(Land land, int[] drawn, bool shadow)
    {
        var model = new Model();
        foreach (int i in drawn) model.Meshes.Add(shadow ? land.Chunks[i].Shadow! : land.Chunks[i].Mesh!);
        model.Materials.Add(land.Look!);
        return model;
    }

    /// <summary>Какие куски нужны с этого места: кусок, которого хватает, — сам; иначе — четыре помельче под ним.</summary>
    /// <remarks>
    /// С запасом (Calm), как у деревьев: кусок, который рисуется сейчас, делится, только когда его не хватает и с запасом;
    /// поделённый собирается обратно, только когда его хватает с запасом. Без запаса камера у границы (идёт за героем)
    /// переключала кусок туда-обратно каждый кадр, а каждое переключение — новая модель из сотен кусков: Stride заново
    /// готовит их все (CreateObjectNodes, PrepareEffectPermutations; её профайлер 16.12).
    /// </remarks>
    private static void Pick(Land land, int at, Vector3 eye, float pixels, List<int> into, HashSet<int> drawn)
    {
        var chunk = land.Chunks[at];
        float wanted = drawn.Contains(at) ? pixels / Calm : pixels * Calm;
        if (land.Children[at] is { } smaller && !chunk.Enough(eye, wanted, land.Grid!.Step))
        {
            foreach (int child in smaller) Pick(land, child, eye, pixels, into, drawn);
            return;
        }
        chunk.Choose(eye, pixels, land.Grid!.Step);
        into.Add(at);
    }

    /// <summary>То же для тени: кусок делится, только когда его форма расходится больше <see cref="TerrainChunk.ShadowError"/> точек.</summary>
    private static void PickShadow(Land land, int at, Vector3 eye, float pixels, List<int> into, HashSet<int> drawn)
    {
        var chunk = land.Chunks[at];
        float wanted = drawn.Contains(at) ? pixels / Calm : pixels * Calm;
        if (land.Children[at] is { } smaller && !chunk.EnoughForShadow(eye, wanted))
        {
            foreach (int child in smaller) PickShadow(land, child, eye, pixels, into, drawn);
            return;
        }
        chunk.ChooseShadow(eye, pixels);
        into.Add(at);
    }

    private readonly List<int> picked = [];
    private readonly HashSet<int> drawnNow = [];
    private const float Calm = 1.25f;

    /// <summary>Для профайлера: сколько раз модель земли собрана заново. В покое — 0.</summary>
    public static int Rebuilds;

    /// <summary>Мазок кистью: та же модель и те же массивы, перестраиваются только задетые куски.</summary>
    private void Patched(Entity entity, Land land, TerrainGrid known, ModelComponent shown, ComponentReader c, bool[] touched)
    {
        var grid = land.Grid = known with { Version = known.Version + 1 };
        Version++;
        var changed = new bool[land.Chunks.Length];
        touched.CopyTo(changed, 0);
        for (int i = touched.Length; i < changed.Length; i++)       // большие куски над задетыми — тоже
            changed[i] = land.Children[i]!.Any(child => changed[child]);
        Parallel.For(0, land.Chunks.Length, i =>
        {
            if (changed[i]) land.Chunks[i].Build(grid, measure: false);
        });
        for (int i = 0; i < changed.Length; i++)
            if (changed[i]) land.Chunks[i].Refresh(device);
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
        Parallel.ForEach(changed, c => c.Build(grid, measure: false));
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
                if (land.Shadow?.Entity is { } shadow) shadow.SetParent(null);
                foreach (var chunk in land.Chunks) chunk.Dispose();     // землю убрали: память видеокарты вернуть сразу
                lands.Remove(entity);
                live.RemoveAt(i);
                Version++;
                continue;
            }
            picked.Clear();
            var from = eye - entity.Transform.WorldMatrix.TranslationVector;
            drawnNow.Clear();
            drawnNow.UnionWith(land.Drawn);
            foreach (int root in land.Roots) Pick(land, root, from, pixels, picked, drawnNow);
            if (!System.Runtime.InteropServices.CollectionsMarshal.AsSpan(picked).SequenceEqual(land.Drawn))
            {
                land.Drawn = [.. picked];                           // камера ушла: теперь нужны другие куски
                land.Model.Model = ModelOf(land, land.Drawn, false);
                Interlocked.Increment(ref Rebuilds);
            }
            picked.Clear();
            drawnNow.Clear();
            drawnNow.UnionWith(land.ShadowDrawn);
            foreach (int root in land.Roots) PickShadow(land, root, from, pixels, picked, drawnNow);
            if (land.Shadow is null || System.Runtime.InteropServices.CollectionsMarshal.AsSpan(picked).SequenceEqual(land.ShadowDrawn)) continue;
            land.ShadowDrawn = [.. picked];
            land.Shadow.Model = ModelOf(land, land.ShadowDrawn, true);
            Interlocked.Increment(ref Rebuilds);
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
