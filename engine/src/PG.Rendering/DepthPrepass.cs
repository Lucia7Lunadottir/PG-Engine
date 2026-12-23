using Stride.Graphics;
using Stride.Rendering;
using Stride.Rendering.Compositing;
using Stride.Rendering.Materials;
using Stride.Shaders;
using PG.Rendering.Animation;

namespace PG.Rendering;

/// <summary>
/// Проход глубины: сначала лес и трава (осевшие копии) рисуют только глубину (дёшево: без света и картинок), потом основной
/// проход красит лишь ближние точки. В лесу каждая точка экрана — это десяток листьев и травинок друг за другом: без этого
/// прохода свет и тени считались для каждого. Шейдер — «ZPrepass» Stride, только свой набор (<see cref="Caster"/>): модели,
/// которые тают в impostor, в глубине тают так же.
/// </summary>
public sealed class DepthPrepass : ForwardRenderer
{
    public static readonly Stride.Core.Diagnostics.ProfilingKey Part = new("PG.Depth");

    private readonly RenderStage stage = new("DepthPrepass", "DepthPrepass") { SortMode = new FrontToBackSortMode() };

    /// <summary>Заменить обычный рендерер кадра на этот; from — тот, что собрал GraphicsCompositorHelper.</summary>
    public static DepthPrepass Replace(GraphicsCompositor compositor)
    {
        var from = (ForwardRenderer)compositor.SingleView;
        var own = new DepthPrepass
        {
            Clear = from.Clear,
            OpaqueRenderStage = from.OpaqueRenderStage,
            TransparentRenderStage = from.TransparentRenderStage,
            PostEffects = from.PostEffects, MSAALevel = from.MSAALevel,
        };
        foreach (var shadow in from.ShadowMapRenderStages) own.ShadowMapRenderStages.Add(shadow);
        compositor.SingleView = own;
        if (compositor.Game is SceneCameraRenderer camera) camera.Child = own;
        return own;
    }

    /// <summary>Подключить к моделям. После GpuAnimationFeature и GizmoLayer: их группы уже вычтены из непрозрачных.</summary>
    /// <summary>Контактные тени солнца: копия глубины сразу после этого прохода (Shadows/ContactShadows.cs).</summary>
    public Shadows.ContactShadows? Contact { get; set; }

    public void AddTo(GraphicsCompositor compositor)
    {
        ShaderMixinManager.Register("ZPrepass", new Caster());
        compositor.RenderStages.Add(stage);
        foreach (var feature in compositor.RenderFeatures.OfType<MeshRenderFeature>())
        {
            var opaque = feature.RenderStageSelectors.OfType<MeshTransparentRenderStageSelector>().First(s => s.OpaqueRenderStage == OpaqueRenderStage);
            feature.RenderStageSelectors.Add(new Selector { Opaque = opaque, Stage = stage });
            feature.PipelineProcessors.Add(new Look { Depth = stage, Opaque = OpaqueRenderStage! });
            feature.RenderFeatures.Add(new Dissolving(stage));
            if (Contact is not null) feature.RenderFeatures.Add(new Shadows.ContactShadowFeature(Contact));
        }
    }

    protected override void CollectStages(RenderContext context)
    {
        base.CollectStages(context);
        stage.Output = new RenderOutputDescription(PixelFormat.None, OpaqueRenderStage!.Output.DepthStencilFormat, OpaqueRenderStage.Output.MultisampleCount);
    }

    protected override void CollectView(RenderContext context)
    {
        base.CollectView(context);
        context.RenderView.RenderStages.Add(stage);
    }

    protected override void DrawView(RenderContext context, RenderDrawContext drawContext, int eyeIndex, int eyeCount)
    {
        if (SceneLook.Now != SceneDraw.Wireframe)           // в каркасе рёбра не должны прятаться за сплошными моделями
        {
            using var measured = GpuParts.Measure(drawContext, Part);
            using var restore = drawContext.PushRenderTargetsAndRestore();
            drawContext.CommandList.SetRenderTarget(drawContext.CommandList.DepthStencilBuffer, (Texture?)null);
            context.RenderSystem.Draw(drawContext, context.RenderView, stage);
            Contact?.Keep(drawContext, context.RenderView);
        }
        base.DrawView(context, drawContext, eyeIndex, eyeCount);
    }

    /// <summary>
    /// Что рисует глубину: осевшие копии (лес, трава, камни) — листва и трава перекрывают себя десятки раз. Персонажи и всё,
    /// что двигается, — нет: выигрыша там нет, а глубина, чуть ближе настоящей, съедает модель (12.12: синяя пони).
    /// </summary>
    private sealed class Selector : RenderStageSelector
    {
        public MeshTransparentRenderStageSelector Opaque { get; init; } = null!;
        public RenderStage Stage { get; init; } = null!;

        public override void Process(RenderObject item)
        {
            if (((1u << (int)item.RenderGroup) & (uint)Opaque.RenderGroup) == 0) return;
            if (item is RenderMesh { MaterialPass: { HasTransparency: false } pass } && !pass.Parameters.ContainsKey(PgOutlineKeys.PgOutlineWidth)
                && GpuAnimationFeature.ResidentOf(item) is not null)
                item.ActiveRenderStages[Stage.Index] = new ActiveRenderStage("StrideForwardShadingEffect.ZPrepass");
        }
    }

    /// <summary>
    /// Глубина из прохода чуть дальше настоящей (сдвиг): основной проход — другой шейдер, и его точка может отличиться в
    /// последнем знаке. Основной проход рисует точки не дальше этой глубины — поэтому «не дальше» вместо «ближе».
    /// </summary>
    private sealed class Look : PipelineProcessor
    {
        public RenderStage Depth { get; init; } = null!;
        public RenderStage Opaque { get; init; } = null!;

        private const int Bias = 8;
        private const float Slope = 1;

        public override void Process(RenderNodeReference reference, ref RenderNode node, RenderObject item, PipelineStateDescription state)
        {
            if (node.RenderStage == Depth)
                (state.RasterizerState.DepthBias, state.RasterizerState.SlopeScaleDepthBias) = (Bias, Slope);
            else if (node.RenderStage == Opaque && state.DepthStencilState.DepthBufferFunction == CompareFunction.Less)
                state.DepthStencilState.DepthBufferFunction = CompareFunction.LessEqual;
        }
    }

    /// <summary>Осевшие копии могут таять в impostor: в проходе глубины им нужен шейдер точек, даже если материал не вырезан.</summary>
    private sealed class Dissolving(RenderStage stage) : SubRenderFeature
    {
        public override void PrepareEffectPermutations(RenderDrawContext context)
        {
            var root = (RootEffectRenderFeature)RootRenderFeature;
            var effects = root.RenderData.GetData(root.RenderEffectKey);
            int slot = root.GetEffectPermutationSlot(stage).Index, slots = root.EffectPermutationSlotCount;
            foreach (var item in root.RenderObjects)
                if (effects[item.StaticObjectNode * slots + slot] is { } effect && effect.IsUsedDuringThisFrame(RenderSystem))
                    effect.EffectValidator.ValidateParameter(PgDepthKeys.Fades, GpuAnimationFeature.ResidentOf(item) is not null);
        }
    }

    /// <summary>Что считает шейдер прохода глубины: ничего (просто глубина), прозрачность листвы, таяние в impostor или оба.</summary>
    private sealed class Caster : IShaderMixinBuilder
    {
        public void Generate(ShaderMixinSource mixin, ShaderMixinContext context)
        {
            if (context.GetParam(PgDepthKeys.Motion))
            {
                context.Mixin(mixin, "PgMotionOutput");          // проход скоростей (MotionVectors.cs)
                return;
            }
            bool cut = context.GetParam(MaterialKeys.UsePixelShaderWithDepthPass), fades = context.GetParam(PgDepthKeys.Fades);
            context.Mixin(mixin, context.GetParam(MaterialKeys.UseDitheredShadows) ? "ShadowMapCasterAlphaDithered" : (cut, fades) switch
            {
                (true, true) => "PgDepthCutFade",
                (true, false) => "ShadowMapCasterAlphaDiscard",
                (false, true) => "PgDepthFade",
                _ => "ShadowMapCasterNoPixelShader",
            });
        }
    }
}

/// <summary>Параметры шейдера прохода глубины.</summary>
public static class PgDepthKeys
{
    public static readonly PermutationParameterKey<bool> Fades = ParameterKeys.NewPermutation(false);

    /// <summary>Не глубина, а скорости движущихся копий (MotionVectors.cs).</summary>
    public static readonly PermutationParameterKey<bool> Motion = ParameterKeys.NewPermutation(false);
}
