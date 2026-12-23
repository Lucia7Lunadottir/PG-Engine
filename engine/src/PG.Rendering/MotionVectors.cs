using Stride.Core.Mathematics;
using Stride.Graphics;
using Stride.Rendering;
using Stride.Rendering.Compositing;
using PG.Rendering.Animation;

namespace PG.Rendering;

/// <summary>
/// Скорости движущихся копий (персонажи и всё, что рисуют пачки ModelBatch): маленький проход после кадра, без света
/// и материалов, пишет, куда сдвинулась точка по экрану за кадр. Глубина — от самого кадра, поэтому пишут только видимые
/// точки. Остальное (земля, лес, трава) неподвижно: его скорость размытие считает по камере. Шейдер — PgMotionOutput,
/// подключается через свой набор прохода глубины (DepthPrepass.Caster, ключ PgDepthKeys.Motion).
/// </summary>
public sealed class MotionVectors(GraphicsDevice device)
{
    private readonly RenderStage stage = new("PgMotion", "PgMotion");
    private Texture? speeds;
    private PixelFormat depthFormat = PixelFormat.D24_UNorm_S8_UInt;

    /// <summary>Мир → экран этого кадра без сдвига TAA: его кладёт в шейдер GpuAnimationFeature.</summary>
    internal static Matrix Now { get; set; } = Matrix.Identity;

    /// <summary>Мир → экран прошлого кадра.</summary>
    internal static Matrix Past { get; set; } = Matrix.Identity;

    /// <summary>Подключить к моделям: в проход скоростей идут только непрозрачные копии пачек.</summary>
    public void AddTo(GraphicsCompositor compositor)
    {
        compositor.RenderStages.Add(stage);
        foreach (var feature in compositor.RenderFeatures.OfType<MeshRenderFeature>())
        {
            var opaque = feature.RenderStageSelectors.OfType<MeshTransparentRenderStageSelector>().First();
            feature.RenderStageSelectors.Add(new Selector { Opaque = opaque, Stage = stage });
            feature.PipelineProcessors.Add(new Look { Stage = stage });
            feature.RenderFeatures.Add(new Moving(stage));
        }
    }

    /// <summary>Перед кадром: проход нужен (размытие включено) — добавить его во взгляд камеры.</summary>
    public void Collect(RenderContext context, bool wanted)
    {
        if (!wanted)
            return;
        stage.Output = new RenderOutputDescription(PixelFormat.R16G16B16A16_Float, depthFormat, MultisampleCount.None);
        stage.OutputValidator.Validate(ref stage.Output);
        if (!context.RenderView.RenderStages.Any(s => s.Index == stage.Index))
            context.RenderView.RenderStages.Add(stage);
    }

    /// <summary>Нарисовать скорости. Нет движущихся копий или глубина не подошла — null: всё считается по камере.</summary>
    public Texture? Draw(RenderDrawContext context, Texture depth)
    {
        var view = context.RenderContext.RenderView;
        var mine = view.RenderStages.FirstOrDefault(s => s.Index == stage.Index);
        if (mine.SortedRenderNodes is not { Count: > 0 })
            return null;
        if (depth.Format != depthFormat || depth.IsMultiSampled)
        {
            depthFormat = depth.Format;             // пайплайны соберутся под эту глубину со следующего кадра
            return null;
        }
        if (speeds is null || speeds.Width != depth.ViewWidth || speeds.Height != depth.ViewHeight)
            Freed.Swap(ref speeds, Texture.New2D(device, depth.ViewWidth, depth.ViewHeight, PixelFormat.R16G16B16A16_Float, TextureFlags.RenderTarget | TextureFlags.ShaderResource));
        var commands = context.CommandList;
        using (context.PushRenderTargetsAndRestore())
        {
            commands.ResourceBarrierTransition(depth, BarrierLayout.DepthStencilWrite);
            commands.ResourceBarrierTransition(speeds!, BarrierLayout.RenderTarget);
            commands.Clear(speeds!, new Color4(0, 0, 0, 0));
            commands.SetRenderTargetAndViewport(depth, speeds);
            context.RenderContext.RenderSystem.Draw(context, view, stage);
            commands.SetRenderTarget(null, null);
            commands.ResourceBarrierTransition(speeds!, BarrierLayout.ShaderResource);
            commands.ResourceBarrierTransition(depth, BarrierLayout.ShaderResource);
        }
        return speeds;
    }

    /// <summary>Кто пишет скорость: непрозрачные копии пачек (не осевшие — те стоят на месте).</summary>
    private sealed class Selector : RenderStageSelector
    {
        public MeshTransparentRenderStageSelector Opaque { get; init; } = null!;
        public RenderStage Stage { get; init; } = null!;

        public override void Process(RenderObject item)
        {
            if (((1u << (int)item.RenderGroup) & (uint)Opaque.RenderGroup) == 0)
                return;
            if (item is RenderMesh { MaterialPass: { HasTransparency: false } } && GpuAnimationFeature.BatchOf(item) is not null)
                item.ActiveRenderStages[Stage.Index] = new ActiveRenderStage("StrideForwardShadingEffect.ZPrepass");
        }
    }

    /// <summary>Глубину кадра только читать: точка та же, что в кадре, поэтому «не дальше».</summary>
    private sealed class Look : PipelineProcessor
    {
        public RenderStage Stage { get; init; } = null!;

        public override void Process(RenderNodeReference reference, ref RenderNode node, RenderObject item, PipelineStateDescription state)
        {
            if (node.RenderStage != Stage)
                return;
            state.DepthStencilState = new DepthStencilStateDescription(true, false) { DepthBufferFunction = CompareFunction.LessEqual };
            state.BlendState = BlendStates.Opaque;
        }
    }

    /// <summary>В проходе скоростей набор прохода глубины берёт шейдер скоростей.</summary>
    private sealed class Moving(RenderStage stage) : SubRenderFeature
    {
        public override void PrepareEffectPermutations(RenderDrawContext context)
        {
            var root = (RootEffectRenderFeature)RootRenderFeature;
            var effects = root.RenderData.GetData(root.RenderEffectKey);
            int slot = root.GetEffectPermutationSlot(stage).Index;
            int slots = root.EffectPermutationSlotCount;
            foreach (var item in root.RenderObjects)
                if (effects[item.StaticObjectNode * slots + slot] is { } effect && effect.IsUsedDuringThisFrame(RenderSystem))
                    effect.EffectValidator.ValidateParameter(PgDepthKeys.Motion, true);
        }
    }
}
