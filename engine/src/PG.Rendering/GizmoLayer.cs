using Stride.Core.Mathematics;
using Stride.Graphics;
using Stride.Rendering;
using Stride.Rendering.Compositing;

namespace PG.Rendering;

/// <summary>
/// Отдельный слой для гизмо: сетки, рамок, контуров. Рисуется поверх готового кадра, уже после отражений, свечения и тумана.
/// Поэтому гизмо не отражаются, не светятся и не тратят время зеркал, но за стены по-прежнему прячутся: глубина — от самого кадра.
/// Отправить сюда предмет: ModelComponent.RenderGroup = GizmoLayer.Group.
/// </summary>
public sealed class GizmoLayer(GraphicsDevice device)
{
    public const RenderGroup Group = RenderGroup.Group21;
    public const RenderGroupMask Mask = (RenderGroupMask)(1u << (int)Group);
    private const PixelFormat Colors = PixelFormat.R8G8B8A8_UNorm_SRgb;

    private readonly RenderStage stage = new("Gizmos", "Main");
    private Texture? color, flat, blank, sceneDepth;
    private PixelFormat depthFormat = PixelFormat.D24_UNorm_S8_UInt;
    private MultisampleCount samples = MultisampleCount.None;
    private (PixelFormat Format, MultisampleCount Samples)? next;         // какая глубина у кадра на самом деле

    /// <summary>Взгляды из отражений: там гизмо нет.</summary>
    public HashSet<RenderView> Strangers { get; } = [];

    public void AddTo(GraphicsCompositor compositor)
    {
        compositor.RenderStages.Add(stage);
        foreach (var feature in compositor.RenderFeatures.OfType<MeshRenderFeature>())
        {
            foreach (var usual in feature.RenderStageSelectors.OfType<MeshTransparentRenderStageSelector>())
                usual.RenderGroup &= ~Mask;
            feature.RenderStageSelectors.Add(new SimpleGroupToRenderStageSelector { EffectName = "StrideForwardShadingEffect", RenderGroup = Mask, RenderStage = stage });
            feature.PipelineProcessors.Add(new Look { Stage = stage });
            feature.PipelineProcessors.Add(new SceneLook { Gizmos = stage });    // каркас в «Сцене»: всё, кроме слоя гизмо
            wired.Add((feature, new SimpleGroupToRenderStageSelector { EffectName = "StrideForwardShadingEffect", RenderGroup = RenderGroupMask.Group0, RenderStage = stage }));
            if (feature is Animation.IndirectMeshFeature own) own.Gizmos = this;
        }
    }

    private readonly List<(MeshRenderFeature Feature, RenderStageSelector Wires)> wired = [];
    private bool wires;

    /// <summary>
    /// Каркас поверх обычного: обычные модели (группа 0) попадают ещё и в слой гизмо, а там SceneLook рисует их тёмными рёбрами.
    /// Stride сам заново раскладывает модели по слоям, когда меняется список выборщиков, — поэтому добавляем и убираем.
    /// </summary>
    public void ShowWires(bool on)
    {
        if (on == wires) return;
        wires = on;
        foreach (var (feature, selector) in wired)
            if (on) feature.RenderStageSelectors.Add(selector);
            else feature.RenderStageSelectors.Remove(selector);
    }

    /// <summary>Кадр рисуют: запомнить его глубину.</summary>
    public void Watch(CommandList commands, RenderView view)
    {
        if (!Strangers.Contains(view) && commands.DepthStencilBuffer is { } depth) sceneDepth = depth;
    }

    /// <summary>Перед кадром.</summary>
    public void Collect(RenderContext context)
    {
        sceneDepth = null;
        if (next is { } fresh) (depthFormat, samples, next) = (fresh.Format, fresh.Samples, null);
        stage.Output = new RenderOutputDescription(Colors, depthFormat, samples);
        stage.OutputValidator.Validate(ref stage.Output);
        if (!context.RenderView.RenderStages.Any(s => s.Index == stage.Index))
            context.RenderView.RenderStages.Add(stage);
    }

    /// <summary>Кадр готов и лежит в target.</summary>
    public void Draw(RenderDrawContext context, Texture target)
    {
        var view = context.RenderContext.RenderView;
        var mine = view.RenderStages.FirstOrDefault(s => s.Index == stage.Index);
        if (mine.SortedRenderNodes is not { Count: > 0 }) return;           // показывать нечего — ничего и не стоит
        using var measured = GpuParts.Measure(context, GpuParts.Gizmos);
        var commands = context.CommandList;
        var depth = Depth(commands, target);
        if (color is null || color.Width != target.Width || color.Height != target.Height || color.MultisampleCount != samples)
        {
            if (flat != color) flat?.Dispose();
            color?.Dispose();
            color = New(target, Colors, TextureFlags.RenderTarget | (samples == MultisampleCount.None ? TextureFlags.ShaderResource : 0), samples);
            flat = samples == MultisampleCount.None ? color : New(target, Colors, TextureFlags.RenderTarget | TextureFlags.ShaderResource, MultisampleCount.None);
        }
        using (context.PushRenderTargetsAndRestore())
        {
            commands.ResourceBarrierTransition(depth, BarrierLayout.DepthStencilWrite);
            commands.ResourceBarrierTransition(color, BarrierLayout.RenderTarget);
            commands.Clear(color, new Color4(0, 0, 0, 0));
            commands.SetRenderTargetAndViewport(depth, color);
            context.RenderContext.RenderSystem.Draw(context, view, stage);
            commands.SetRenderTarget(null, null);
            if (flat != color) commands.CopyMultisample(color, 0, flat!, 0);
            commands.ResourceBarrierTransition(flat!, BarrierLayout.ShaderResource);
            commands.ResourceBarrierTransition(target, BarrierLayout.RenderTarget);
            commands.SetRenderTargetAndViewport(null, target);
            context.GraphicsContext.DrawTexture(flat!, BlendStates.AlphaBlend);
        }
    }

    /// <summary>Глубина кадра. Не подошла (сменили сглаживание, в сцене пусто) — чистая: один кадр гизмо видны сквозь стены.</summary>
    private Texture Depth(CommandList commands, Texture target)
    {
        var (format, count) = (depthFormat, samples);
        if (sceneDepth is { } found)
        {
            if (format == found.Format && count == found.MultisampleCount && found.Width == target.Width && found.Height == target.Height)
                return found;
            next = (found.Format, found.MultisampleCount);
        }
        if (blank is null || blank.Width != target.Width || blank.Height != target.Height || blank.Format != format || blank.MultisampleCount != count)
            Freed.Swap(ref blank, New(target, format, TextureFlags.DepthStencil, count));
        commands.Clear(blank, DepthStencilClearOptions.DepthBuffer | DepthStencilClearOptions.Stencil);
        return blank;
    }

    private Texture New(Texture like, PixelFormat format, TextureFlags flags, MultisampleCount count)
    {
        var description = TextureDescription.New2D(like.Width, like.Height, format, flags);
        description.MultisampleCount = count;
        return Texture.New(device, description);
    }

    /// <summary>Прозрачное в слое гизмо — прозрачно.</summary>
    public sealed class Look : PipelineProcessor
    {
        public RenderStage? Stage { get; set; }

        public override void Process(RenderNodeReference reference, ref RenderNode node, RenderObject item, PipelineStateDescription state)
        {
            if (node.RenderStage != Stage || item is not RenderMesh { MaterialPass: { HasTransparency: true } pass })
                return;
            state.BlendState = pass.BlendState ?? BlendStates.AlphaBlend;
            state.DepthStencilState.DepthBufferWriteEnable = false;
        }
    }
}
