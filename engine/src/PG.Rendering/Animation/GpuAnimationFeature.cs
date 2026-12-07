using System.Runtime.CompilerServices;
using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Rendering;

namespace PG.Rendering.Animation;

/// <summary>Отдаёт видеокарте позы, копии и мимику. Считает всё шейдер TransformationSkinning.</summary>
public sealed class GpuAnimationFeature : SubRenderFeature
{
    private static readonly ConditionalWeakTable<ModelComponent, ModelBatch> Batches = [];
    private ConstantBufferOffsetReference meshInfo;
    private LogicalGroupReference group;

    public static void Attach(ModelComponent model, ModelBatch batch) => Batches.AddOrUpdate(model, batch);

    /// <summary>Подключить к рисованию моделей.</summary>
    public static void AddTo(Stride.Rendering.Compositing.GraphicsCompositor compositor)
    {
        foreach (var feature in compositor.RenderFeatures.OfType<MeshRenderFeature>())
        {
            foreach (var skinning in feature.RenderFeatures.OfType<SkinningRenderFeature>()) skinning.MaxBones = 1;
            feature.RenderFeatures.Add(new GpuAnimationFeature());
            foreach (var selector in feature.RenderStageSelectors.OfType<MeshTransparentRenderStageSelector>())
                selector.RenderGroup &= ~(RenderGroupMask)(1u << (int)ModelBatch.ShadowOnly);
        }
    }

    protected override void InitializeCore()
    {
        var root = (RootEffectRenderFeature)RootRenderFeature;
        meshInfo = root.CreateDrawCBufferOffsetSlot("TransformationSkinning.PgMesh");
        group = root.CreateDrawLogicalGroup("PgAnimation");
    }

    private static ModelBatch? Of(RenderObject item) => item.Source is ModelComponent model && Batches.TryGetValue(model, out var batch) ? batch : null;

    public override void Extract()
    {
        foreach (var item in RootRenderFeature.RenderObjects)
            if (Of(item) is { } batch) ((RenderMesh)item).InstanceCount = batch.Count;
    }

    public override unsafe void Prepare(RenderDrawContext context)
    {
        foreach (var node in ((RootEffectRenderFeature)RootRenderFeature).RenderNodes)
        {
            if (node.RenderEffect.Reflection?.PerDrawLayout is not { } layout) continue;
            var place = layout.GetLogicalGroup(group);
            if (place.DescriptorEntryStart == -1 || Of(node.RenderObject) is not { } batch) continue;
            var shapes = batch.ShapesOf(((RenderMesh)node.RenderObject).Mesh);
            batch.Upload(context.CommandList);
            batch.Poses.Upload(context.CommandList);
            node.Resources.DescriptorSet.SetShaderResourceView(place.DescriptorEntryStart, batch.Poses.Buffer);
            node.Resources.DescriptorSet.SetShaderResourceView(place.DescriptorEntryStart + 1, batch.Instances);
            node.Resources.DescriptorSet.SetShaderResourceView(place.DescriptorEntryStart + 2, shapes?.Buffer ?? batch.Poses.Buffer);
            node.Resources.DescriptorSet.SetShaderResourceView(place.DescriptorEntryStart + 3, batch.Poses.Mixed);
            int at = layout.GetConstantBufferOffset(meshInfo);
            if (at != -1) *(Vector4*)((byte*)node.Resources.ConstantBuffer.Data + at) =
                new Vector4(batch.Poses.Bones, shapes?.Vertices ?? 0, shapes is null ? 0 : 1, batch.Detailed ? 1 : 0);
        }
    }
}
