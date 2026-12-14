using Stride.Graphics;
using Stride.Rendering;

namespace PG.Rendering;

/// <summary>Как рисовать «Сцену» в редакторе: обычно, каркасом (только рёбра), без теней.</summary>
public enum SceneDraw { Shaded, Wireframe, ShadedWireframe, NoShadows }

/// <summary>
/// Каркас: те же модели, только рёбрами. Слой гизмо (сетка, стрелки) рисуется как всегда, тени — тоже: их считают отдельно.
/// Каркас поверх обычного: обычные модели ещё раз, в слое гизмо (<see cref="GizmoLayer.ShowWires"/>), — чёрными рёбрами.
/// </summary>
public sealed class SceneLook : PipelineProcessor
{
    /// <summary>Что сейчас: ставит EditorView для кадра «Сцены»; кадр Game — всегда обычный.</summary>
    public static SceneDraw Now { get; set; }

    public RenderStage? Gizmos { get; init; }

    public override void Process(RenderNodeReference reference, ref RenderNode node, RenderObject item, PipelineStateDescription state)
    {
        if (node.RenderStage == Gizmos && item.RenderGroup != GizmoLayer.Group)
        {
            Overlay(state);
            return;
        }
        if (Now != SceneDraw.Wireframe || node.RenderStage == Gizmos || node.RenderStage.Name.Contains("Shadow"))
            return;
        state.RasterizerState.FillMode = FillMode.Wireframe;
        state.RasterizerState.CullMode = CullMode.None;
    }

    private static readonly BlendStateDescription Black = Blacken();

    /// <summary>
    /// Рёбра поверх готовой картинки: чёрные, не пишут глубину, чуть ближе поверхности — не тонут в ней.
    /// Слой гизмо рисуется в свою картинку и ложится на кадр по альфе: рёбрам — цвет 0, альфа 1.
    /// </summary>
    private static void Overlay(PipelineStateDescription state)
    {
        state.RasterizerState.FillMode = FillMode.Wireframe;
        state.RasterizerState.CullMode = CullMode.Back;
        state.RasterizerState.DepthBias = -20;
        state.RasterizerState.SlopeScaleDepthBias = -1;
        state.DepthStencilState.DepthBufferWriteEnable = false;
        state.BlendState = Black;
    }

    private static BlendStateDescription Blacken()
    {
        var black = new BlendStateDescription(Blend.Zero, Blend.Zero);
        black.RenderTargets[0].AlphaSourceBlend = Blend.One;
        black.RenderTargets[0].AlphaDestinationBlend = Blend.Zero;
        return black;
    }
}
