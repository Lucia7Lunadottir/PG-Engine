using System.Runtime.CompilerServices;
using Stride.Graphics;
using Stride.Rendering;

namespace PG.Rendering;

/// <summary>
/// Трафарет: одни материалы оставляют невидимый след, другие рисуются только на нём или только мимо. Следов восемь.
/// Тот, кто смотрит на след, рисуется вместе с прозрачными — после всех, кто его оставляет.
/// </summary>
public sealed class StencilProcessor : PipelineProcessor
{
    private sealed record Rule(string Mode, byte Bit);

    /// <summary>С этим числом сравниваются все следы; какой из них — решает маска.</summary>
    public const int Reference = 255;

    private static readonly ConditionalWeakTable<MaterialPass, Rule> Rules = [];

    public static void Mark(MaterialPass pass, string mode, int bit)
    {
        if (mode is not ("Write" or "Inside" or "Outside")) return;
        Rules.AddOrUpdate(pass, new Rule(mode, (byte)(1 << Math.Clamp(bit, 0, 7))));
        if (mode == "Write") return;
        if (!pass.HasTransparency) pass.BlendState ??= BlendStates.Opaque;
        pass.HasTransparency = true;
    }

    public override void Process(RenderNodeReference reference, ref RenderNode node, RenderObject item, PipelineStateDescription state)
    {
        if (item is not RenderMesh { MaterialPass: { } pass } || !Rules.TryGetValue(pass, out var rule) || node.RenderStage?.Name == "ShadowMapCaster")
            return;
        bool write = rule.Mode == "Write";
        var compare = write ? CompareFunction.Always : rule.Mode == "Inside" ? CompareFunction.Equal : CompareFunction.NotEqual;
        ref var d = ref state.DepthStencilState;
        if (!write) d.DepthBufferWriteEnable = true;
        (d.StencilEnable, d.StencilMask, d.StencilWriteMask) = (true, rule.Bit, rule.Bit);
        d.FrontFace.StencilFunction = d.BackFace.StencilFunction = compare;
        d.FrontFace.StencilPass = d.BackFace.StencilPass = write ? StencilOperation.Replace : StencilOperation.Keep;
        d.FrontFace.StencilFail = d.BackFace.StencilFail = StencilOperation.Keep;
        d.FrontFace.StencilDepthBufferFail = d.BackFace.StencilDepthBufferFail = StencilOperation.Keep;
    }
}
