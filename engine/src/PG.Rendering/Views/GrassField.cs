using PG.Core;
using PG.Rendering.Animation;
using PG.Rendering.Assets;
using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Graphics;
using Stride.Rendering;
using Stride.Rendering.ComputeEffect;
using Stride.Rendering.Materials;
using Stride.Rendering.Materials.ComputeColors;
using Buffer = Stride.Graphics.Buffer;

namespace PG.Rendering.Views;

/// <summary>Поля шейдера PgGrass.</summary>
public static class PgGrassKeys
{
    public static readonly ValueParameterKey<Vector4> Eye = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Area = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Land = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Grid = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Look = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Lod = ParameterKeys.NewValue<Vector4>();
    public static readonly ObjectParameterKey<Buffer> Heights = ParameterKeys.NewObject<Buffer>();
    public static readonly ObjectParameterKey<Buffer> Paint = ParameterKeys.NewObject<Buffer>();
    public static readonly ObjectParameterKey<Buffer> Blades = ParameterKeys.NewObject<Buffer>();
    public static readonly ObjectParameterKey<Buffer> Orders = ParameterKeys.NewObject<Buffer>();
}

/// <summary>Какая трава. Значения по умолчанию — те же, что у компонента Grass в PG.Game/Components/Grass.cs.</summary>
public sealed record GrassLook(int Layer, float Density, float Height, float Width, float Distance, float Wind, Color3 Bottom, Color3 Top)
{
    public static GrassLook Read(ComponentReader c) => new(
        (int)Math.Clamp(c.Float("Layer", 1), 0, TerrainData.Layers), Math.Clamp(c.Float("Density", 4) * Quality.Now.Grass, .01f, 50), Math.Clamp(c.Float("Height", .5f), .01f, 10),
        Math.Clamp(c.Float("Width", .05f), .001f, 2), Math.Clamp(c.Float("Distance", 60), 1, 500), Math.Clamp(c.Float("Wind", .5f), 0, 5),
        c.Color("BottomColor", new(.16f, .29f, .12f)).ToColor(), c.Color("TopColor", new(.56f, .76f, .31f)).ToColor());
}

/// <summary>
/// Трава на одной земле. В памяти её нет: каждый кадр видеокарта растит пучки вокруг камеры заново, всегда на тех же местах.
/// Два уровня подробности (GrassMeshes): ближе <see cref="NearShare"/> от дальности — пучок из 5 травинок, дальше — из 2.
/// Шейдер PgGrass кладёт пучки в два списка; ближний рисует этот объект, дальний — <see cref="GrassFarPart"/>.
/// </summary>
public sealed class GrassField : IndirectPart, IDisposable
{
    private const int MostCells = 1024;
    private const int GroupSize = 8;
    // Пучков на кадр в каждом списке: полмиллиона (16 МБ). Было 131 тысяча — у широкого кадра на густую траву (её: Density 30,
    // Distance 100, бег — FOV шире) не хватало, а раскладываются пучки от дальнего угла поля: пропадала трава у камеры (её 11.12).
    private const int MostTufts = 1 << 19;

    /// <summary>Доля дальности, до которой пучки подробные (её 14.12: «у травы нет LOD»).</summary>
    public const float NearShare = .3f;

    /// <summary>С какого пучка в списке начинаются дальние (ближние — с нулевого).</summary>
    public const int FarStart = MostTufts;

    /// <summary>Где в буфере приказов приказ дальнего уровня: сразу за ближним (5 чисел по 4 байта).</summary>
    public const int FarOrder = ResidentView.OrderSize * 4;

    private sealed class Seen(GraphicsDevice device)
    {
        // ближние пучки — с нулевого, дальние — с FarStart; у каждого пучка две строки
        public readonly Buffer Tufts = Buffer.New<System.Numerics.Vector4>(device, MostTufts * 4, BufferFlags.UnorderedAccess | BufferFlags.ShaderResource | BufferFlags.StructuredBuffer, GraphicsResourceUsage.Default);
        // два приказа «нарисуй столько-то пучков»: ближний и дальний
        public readonly Buffer Orders = Buffer.New(device, ResidentView.OrderSize * 4 * 2, 4, BufferFlags.ArgumentBuffer | BufferFlags.UnorderedAccess | BufferFlags.ShaderResource | BufferFlags.StructuredBuffer, GraphicsResourceUsage.Default);
        public long Frame = -1;
    }

    private readonly GraphicsDevice device;
    private readonly GrassLook look;
    private readonly Entity entity;
    private readonly Entity farEntity;
    private readonly ModelComponent component;
    private readonly ModelComponent farComponent;
    private readonly Mesh mesh;
    private readonly Mesh farMesh;
    private readonly Texture gradient;
    private readonly int indices;
    private readonly int farIndices;
    private readonly Dictionary<RenderView, Seen> views = [];
    private ComputeEffectShader? shader;
    private TerrainGrid? grid, uploaded;
    private Vector3 center;
    private Buffer? heights, paint;

    public GrassField(GraphicsDevice device, Scene scene, GrassLook look)
    {
        this.device = device;
        this.look = look;
        (mesh, indices) = GrassMeshes.Near(device);
        (farMesh, farIndices) = GrassMeshes.Far(device);
        gradient = Gradient(device, look);
        var paint = Paintwork(device, gradient);
        component = Component(mesh, paint);
        farComponent = Component(farMesh, paint);
        GpuAnimationFeature.Attach(component, this);
        GpuAnimationFeature.Attach(farComponent, new GrassFarPart(this));
        entity = new Entity("Grass") { component };
        farEntity = new Entity("Grass far") { farComponent };
        scene.Entities.Add(entity);
        scene.Entities.Add(farEntity);
    }

    private static ModelComponent Component(Mesh mesh, Material paint)
    {
        var model = new Model { mesh };
        model.Materials.Add(paint);
        return new ModelComponent(model) { IsShadowCaster = false, Enabled = false };
    }

    /// <summary>Перед кадром: на какой земле растём; null — её нет.</summary>
    public void Place(TerrainGrid? land, Vector3 at)
    {
        bool grows = land is not null;
        if (component.Enabled != grows)
        {
            component.Enabled = grows;
            farComponent.Enabled = grows;
        }
        if (land is null || (land == grid && at == center))
            return;
        grid = land;
        center = at;
        float half = land.Size / 2;
        var low = at + new Vector3(-half, land.Heights.Min() - 1, -half);
        var high = at + new Vector3(half, land.Heights.Max() + look.Height * 2 + 1, half);
        var box = new BoundingBox(low, high);
        foreach (var each in (ReadOnlySpan<Mesh>)[mesh, farMesh])
        {
            each.BoundingBox = box;
            each.BoundingSphere = BoundingSphere.FromBox(box);
        }
    }

    public override (Buffer, int) Order(RenderView view, Mesh _) => (views[view].Orders, 0);

    /// <summary>Буфер приказов этого взгляда — дальнему уровню (GrassFarPart).</summary>
    internal Buffer OrdersOf(RenderView view) => views[view].Orders;

    public override IndirectBinding Prepare(RenderDrawContext context, RenderView view, ResidentCulling culling)
    {
        if (!views.TryGetValue(view, out var seen)) views[view] = seen = new Seen(device);
        if (seen.Frame != culling.Frame && grid is not null) Grow(context, view, culling, seen);
        return new(seen.Tufts, seen.Tufts, seen.Tufts, default, new Vector4(2, 0, 0, 0));
    }

    private void Grow(RenderDrawContext context, RenderView view, ResidentCulling culling, Seen seen)
    {
        seen.Frame = culling.Frame;
        var commands = context.CommandList;
        Upload(grid!);
        seen.Orders.SetData(commands, (ReadOnlySpan<uint>)[(uint)indices, 0, 0, 0, 0, (uint)farIndices, 0, 0, 0, 0]);
        shader ??= new ComputeEffectShader(context.RenderContext) { ShaderSourceName = "PgGrass", ThreadNumbers = new Int3(GroupSize, GroupSize, 1) };
        var eye = Matrix.Invert(view.View).TranslationVector;
        float step = Math.Max(1 / MathF.Sqrt(look.Density), 2 * look.Distance / MostCells);
        int cells = (int)(2 * look.Distance / step) + 1, groups = (cells + GroupSize - 1) / GroupSize;
        var to = shader.Parameters;
        culling.Look(to, view, device);
        to.Set(PgGrassKeys.Eye, new Vector4(eye, look.Distance));
        to.Set(PgGrassKeys.Area, new Vector4(MathF.Floor((eye.X - look.Distance) / step), MathF.Floor((eye.Z - look.Distance) / step), cells, step));
        to.Set(PgGrassKeys.Land, new Vector4(center, grid!.Size));
        to.Set(PgGrassKeys.Grid, new Vector4(grid.Side, look.Layer - 1, MostTufts, culling.HidesFrom(view) ? 1 : 0));
        to.Set(PgGrassKeys.Look, new Vector4(look.Height, look.Width, (float)(context.RenderContext.Time.Total.TotalSeconds % 3600), look.Wind));
        to.Set(PgGrassKeys.Lod, new Vector4(NearShare, FarStart, 0, 0));
        to.Set(PgGrassKeys.Heights, heights!);
        to.Set(PgGrassKeys.Paint, paint!);
        to.Set(PgGrassKeys.Blades, seen.Tufts);
        to.Set(PgGrassKeys.Orders, seen.Orders);
        shader.ThreadGroupCounts = new Int3(groups, groups, 1);
        using (GpuParts.Measure(context, GpuParts.Grass)) shader.Draw(context);
        commands.ResourceBarrierTransition(seen.Orders, BarrierLayout.IndirectArgument);
        commands.ResourceBarrierTransition(seen.Tufts, BarrierLayout.ShaderResource);
    }

    private void Upload(TerrainGrid land)
    {
        if (uploaded == land) return;
        uploaded = land;
        heights?.Dispose();
        paint?.Dispose();
        heights = Buffer.Structured.New(device, land.Heights);
        paint = Buffer.Structured.New(device, System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(land.Weights).ToArray());     // два числа на точку: слои 1–4 и 5–8
    }

    /// <summary>От корня к кончику.</summary>
    private static Texture Gradient(GraphicsDevice device, GrassLook look)
    {
        const int steps = 32;
        var colors = Enumerable.Range(0, steps).Select(i => (Color)new Color4(Color3.Lerp(look.Top, look.Bottom, i / (steps - 1f)), 1)).ToArray();
        return Texture.New2D(device, 1, steps, PixelFormat.R8G8B8A8_UNorm, colors);
    }

    private static Material Paintwork(GraphicsDevice device, Texture gradient)
    {
        var material = Material.New(device, new MaterialDescriptor
        {
            Attributes = new MaterialAttributes
            {
                Diffuse = new MaterialDiffuseMapFeature(new ComputeTextureColor(gradient) { AddressModeU = TextureAddressMode.Clamp, AddressModeV = TextureAddressMode.Clamp }),
                DiffuseModel = new MaterialDiffuseLambertModelFeature(),
                MicroSurface = new MaterialGlossinessMapFeature(new ComputeFloat(.1f)),
                Specular = new MaterialMetalnessMapFeature(new ComputeFloat(0f)),
                SpecularModel = new MaterialSpecularMicrofacetModelFeature(),
            },
        });
        // трава — как листва (PgSolid = 2): свет точек берёт коротким путём, без поиска стен вокруг каждой точки. Её на весь экран,
        // и без этой пометки каждая её точка экрана читала до 12 точек света в каждом из трёх слоёв — там, где свет ещё не досчитан
        // (камера едет), проход травы на видеокарте дорожал в пять раз (замер 15.12: 1,4 → 7,8 мс)
        // Вдобавок трава (PgSolid = 3) читает свет точек раз на вершину, а не на каждую точку экрана: травинки лежат в несколько
        // слоёв, и точек экрана на них в десятки раз больше, чем вершин. Нормаль у травинки везде вверх — вид тот же
        foreach (var pass in material.Passes)
            pass.Parameters.Set(PgMaterialKindKeys.PgSolid, Grass);
        return material;
    }

    private const float Grass = 3;          // PgMaterialKind.PgSolid: трава — как листва, и свет точек считается в вершинах (LightSimpleAmbient.VSMain)

    public void Dispose()
    {
        entity.Scene = null;
        farEntity.Scene = null;
        gradient.Dispose();
        heights?.Dispose();
        paint?.Dispose();
        foreach (var seen in views.Values)
        {
            seen.Tufts.Dispose();
            seen.Orders.Dispose();
        }
    }
}

/// <summary>
/// Дальний уровень травы: рисует дальний список пучков, который вырастил <see cref="GrassField"/>. Своей работы нет —
/// просит поле вырастить траву (если в этом кадре ещё не росла) и читает тот же буфер, начиная с пучка FarStart.
/// </summary>
public sealed class GrassFarPart(GrassField field) : IndirectPart
{
    public override IndirectBinding Prepare(RenderDrawContext context, RenderView view, ResidentCulling culling)
    {
        var near = field.Prepare(context, view, culling);
        return near with { Resident = new Vector4(2, GrassField.FarStart, 0, 0) };      // y — с какого пучка читать
    }

    public override (Buffer, int) Order(RenderView view, Mesh _) => (field.OrdersOf(view), GrassField.FarOrder);
}
