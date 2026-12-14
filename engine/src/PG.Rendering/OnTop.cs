using System.Runtime.CompilerServices;
using Stride.Graphics;
using Stride.Rendering;

namespace PG.Rendering;

/// <summary>Рисует отмеченные материалы поверх всего: их видно и сквозь стены. Нужно гизмо.</summary>
public sealed class OnTop : PipelineProcessor
{
    private static readonly ConditionalWeakTable<MaterialPass, object> Marked = [];

    public static void Mark(Material material)
    {
        foreach (var pass in material.Passes)
        {
            Marked.AddOrUpdate(pass, pass);
            pass.BlendState ??= BlendStates.Opaque;
            pass.HasTransparency = true;        // вместе с прозрачными: после всех остальных
        }
    }

    public override void Process(RenderNodeReference reference, ref RenderNode node, RenderObject item, PipelineStateDescription state)
    {
        if (item is RenderMesh { MaterialPass: { } pass } && Marked.TryGetValue(pass, out _))
            state.DepthStencilState = DepthStencilStates.None;
    }
}
