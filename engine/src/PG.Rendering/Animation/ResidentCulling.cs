using Stride.Core.Mathematics;
using Stride.Graphics;
using Stride.Rendering;
using Stride.Rendering.ComputeEffect;
using Stride.Rendering.Shadows;
using Buffer = Stride.Graphics.Buffer;

namespace PG.Rendering.Animation;

/// <summary>Поля шейдера PgSight.</summary>
public static class PgSightKeys
{
    public static readonly ValueParameterKey<Vector4> Side0 = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Side1 = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Side2 = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Side3 = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Side4 = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Side5 = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Matrix> Past = ParameterKeys.NewValue<Matrix>();
    public static readonly ObjectParameterKey<Buffer> Depths = ParameterKeys.NewObject<Buffer>();
}

/// <summary>Поля шейдера PgCulling. Имена Stride берёт из названий: класс без Keys, точка, поле.</summary>
public static class PgCullingKeys
{
    public static readonly ValueParameterKey<Vector4> Eye = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Ahead = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Shape = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Rules = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Mode = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Near = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Far = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Screens = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> ScreenRule = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Veil = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Wide0 = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Wide1 = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Wide2 = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Wide3 = ParameterKeys.NewValue<Vector4>();
    public static readonly ObjectParameterKey<Buffer> All = ParameterKeys.NewObject<Buffer>();
    public static readonly ObjectParameterKey<Buffer> Visible = ParameterKeys.NewObject<Buffer>();
    public static readonly ObjectParameterKey<Buffer> Orders = ParameterKeys.NewObject<Buffer>();
}

/// <summary>Запускает шейдер PgCulling: видеокарта сама выбирает, кого из осевших копий рисовать и насколько подробно.</summary>
public sealed class ResidentCulling
{
    private const int GroupSize = 64;
    private const float ShadowBehindVeil = 50;

    /// <summary>
    /// Тень — снимками (её 17.12: «запечь тень со всех сторон и блендить»): у кого готов impostor, тот в проходе теней —
    /// один квадрат лицом к свету со смесью трёх ближайших снимков, а не полигоны. Движущееся со скелетом impostor не имеет.
    /// </summary>
    public static bool ShadowCards { get; set; } = Environment.GetEnvironmentVariable("PG_SHADOW_CARDS") == "1";      // выключено, пока тень деревьев не сверена снимком

    private ComputeEffectShader? shader;
    private long frame;

    public Occlusion Occlusion { get; } = new();

    /// <summary>Начался новый кадр.</summary>
    public void NextFrame() => frame++;

    public ResidentView Run(RenderDrawContext context, ResidentSet set, RenderView view)
    {
        var seen = set.ViewOf(view);
        if (seen.Frame == frame) return seen;
        seen.Frame = frame;
        var commands = context.CommandList;
        var all = set.All(commands);
        seen.Clear(commands);
        shader ??= new ComputeEffectShader(context.RenderContext) { ShaderSourceName = "PgCulling", ThreadNumbers = new Int3(GroupSize, 1, 1) };
        shader.ThreadGroupCounts = new Int3((set.Count + GroupSize - 1) / GroupSize, 1, 1);
        Describe(shader.Parameters, set, view, context.GraphicsDevice);
        shader.Parameters.Set(PgCullingKeys.All, all);
        shader.Parameters.Set(PgCullingKeys.Visible, seen.Visible);
        shader.Parameters.Set(PgCullingKeys.Orders, seen.Orders);
        using (GpuParts.Measure(context, GpuParts.Culling)) shader.Draw(context);
        commands.ResourceBarrierTransition(seen.Orders, BarrierLayout.IndirectArgument);
        commands.ResourceBarrierTransition(seen.Visible, BarrierLayout.ShaderResource);
        return seen;
    }

    /// <summary>Видам, которые видны только сквозь окно (зеркало, вода), — конус этого окна вместо всего вида.</summary>
    public static Dictionary<RenderView, Matrix> Windows { get; } = [];

    /// <summary>У отражений своя глубина прошлого кадра: кто за холмом для зеркала, того в нём не рисуем (её 16.12).</summary>
    public static Dictionary<RenderView, Occlusion> Sights { get; } = [];

    private Occlusion SightOf(RenderView view) => Sights.TryGetValue(view, out var own) ? own : Occlusion;

    /// <summary>Есть ли по чему судить, кто за стеной.</summary>
    public bool HidesFrom(RenderView view) =>
        Sights.TryGetValue(view, out var own) ? own.Ready : Occlusion is { Enabled: true, Ready: true, Aside: false } && !Occlusion.Strangers.Contains(view);

    public long Frame => frame;

    private static Vector4 Side(in Plane plane) => new(plane.Normal, plane.D);

    /// <summary>Рассказать шейдеру PgSight, что видит камера.</summary>
    public void Look(ParameterCollection to, RenderView view, GraphicsDevice device, bool shadow = false)
    {
        var matrix = Windows.TryGetValue(view, out var window) ? window : view.ViewProjection;
        var frustum = new BoundingFrustum(in matrix);
        to.Set(PgSightKeys.Side0, Side(frustum.LeftPlane));
        to.Set(PgSightKeys.Side1, Side(frustum.RightPlane));
        to.Set(PgSightKeys.Side2, Side(frustum.TopPlane));
        to.Set(PgSightKeys.Side3, Side(frustum.BottomPlane));
        to.Set(PgSightKeys.Side4, shadow ? Vector4.UnitW : Side(frustum.NearPlane));      // тень бросает и тот, кто между светом и кадром
        to.Set(PgSightKeys.Side5, shadow ? Vector4.UnitW : Side(frustum.FarPlane));
        var sight = SightOf(view);
        to.Set(PgSightKeys.Past, sight.Past);
        to.Set(PgSightKeys.Depths, sight.Depths(device));
    }

    private void Describe(ParameterCollection to, ResidentSet set, RenderView view, GraphicsDevice device)
    {
        bool shadow = view is ShadowMapRenderView;
        var main = (view as ShadowMapRenderView)?.RenderView ?? view;       // подробность тени — по расстоянию до камеры, а не до солнца
        Look(to, view, device, shadow);
        var camera = main.ViewProjection;
        var wide = new BoundingFrustum(in camera);
        to.Set(PgCullingKeys.Wide0, Side(wide.LeftPlane));
        to.Set(PgCullingKeys.Wide1, Side(wide.RightPlane));
        to.Set(PgCullingKeys.Wide2, Side(wide.TopPlane));
        to.Set(PgCullingKeys.Wide3, Side(wide.BottomPlane));
        var home = Matrix.Invert(main.View);
        to.Set(PgCullingKeys.Eye, new Vector4(home.TranslationVector, 1 / main.Projection.M22));
        to.Set(PgCullingKeys.Ahead, new Vector4(-home.M31, -home.M32, -home.M33, shadow ? CameraCone.ShadowRoom : 0));
        // тень — чуть дальше: самого дерева за туманом не видно, а тень его может лежать ближе
        to.Set(PgCullingKeys.Veil, new Vector4(shadow ? Occlusion.Veil + ShadowBehindVeil : Occlusion.Veil, shadow && ShadowCards ? 1 : 0, Math.Min(set.Cull, 1e6f), 0));
        to.Set(PgCullingKeys.Shape, new Vector4(set.Center, set.Radius));
        to.Set(PgCullingKeys.Rules, new Vector4(set.Count, set.File.LevelCount, set.ViewOf(view).Capacity, set.File.Parts.Count));
        to.Set(PgCullingKeys.Mode, new Vector4(shadow ? BatchGroup.ShadowSkip : 0, shadow ? BatchGroup.ShadowFrom : 0, BatchGroup.Detail * 1080 * 1080, !shadow && HidesFrom(view) ? 1 : 0));
        float Triangles(int level) => level < set.File.LevelCount ? set.File.Triangles[level] : 0;
        to.Set(PgCullingKeys.Near, new Vector4(Triangles(0), Triangles(1), Triangles(2), Triangles(3)));
        to.Set(PgCullingKeys.Far, new Vector4(Triangles(4), Triangles(5), Triangles(6), Triangles(7)));
        var edges = set.Screens;                    // пороги LOD модели, как у LOD Group (LodScreens); нет — по треугольникам
        float Edge(int k) => k < edges.Length ? edges[k] : 0;
        to.Set(PgCullingKeys.Screens, new Vector4(Edge(0), Edge(1), Edge(2), Edge(3)));
        to.Set(PgCullingKeys.ScreenRule, new Vector4(edges.Length, set.ImpostorPart, set.Impostor?.Level ?? 0, Impostors.Impostors.Blend));
    }
}

/// <summary>Рисование моделей Stride, которое умеет слушать видеокарту: сколько копий рисовать, решает она.</summary>
public sealed class IndirectMeshFeature : MeshRenderFeature
{
    /// <summary>Копия экрана для стекла и воды.</summary>
    public ScreenCopy? Screen { get; set; }

    /// <summary>Слой гизмо: ему нужна глубина кадра.</summary>
    public GizmoLayer? Gizmos { get; set; }

    public override void Draw(RenderDrawContext context, RenderView view, RenderViewStage stage, int start, int end)
    {
        var name = RenderSystem.RenderStages[stage.Index].Name;
        if (name == "Transparent") Screen?.Take(context, view);
        if (name is "Opaque" or "Transparent" or "Main") Gizmos?.Watch(context.CommandList, view);
        context.CommandList.SetStencilReference(StencilProcessor.Reference);
        var part = !GpuParts.Detailed ? null : name == "Opaque" ? "opaque" : name.StartsWith("ShadowMapCaster", StringComparison.Ordinal) ? "shadows" : null;
        if (part is null)
        {
            Run(context, view, stage, start, end);
            return;
        }
        for (int from = start, to; from < end; from = to)       // профайлер открыт: подряд идущие части одной модели — один замер
        {
            var model = GpuParts.NameOf(GetRenderNode(stage.SortedRenderNodes[from].RenderNode).RenderObject);
            for (to = from + 1; to < end && GpuParts.NameOf(GetRenderNode(stage.SortedRenderNodes[to].RenderNode).RenderObject) == model; to++) { }
            using (GpuParts.Measure(context, GpuParts.Inside(part, model))) Run(context, view, stage, from, to);
        }
    }

    private void Run(RenderDrawContext context, RenderView view, RenderViewStage stage, int start, int end)
    {
        int from = start;
        for (int i = start; i < end; i++)
        {
            var node = GetRenderNode(stage.SortedRenderNodes[i].RenderNode);
            if (GpuAnimationFeature.ResidentOf(node.RenderObject) is not { } part) continue;
            if (from < i) base.Draw(context, view, stage, from, i);
            base.Draw(context, view, stage, i, i + 1);      // материал, свет и сетка готовы, но нарисовано ноль треугольников
            var (orders, offset) = part.Order(view, ((RenderMesh)node.RenderObject).Mesh);
            context.CommandList.DrawIndexedInstanced(orders, offset);
            from = i + 1;
        }
        if (from < end) base.Draw(context, view, stage, from, end);
    }
}
