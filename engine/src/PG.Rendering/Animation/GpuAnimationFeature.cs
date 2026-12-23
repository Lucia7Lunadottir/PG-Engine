using System.Runtime.CompilerServices;
using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Rendering;

namespace PG.Rendering.Animation;

/// <summary>Отдаёт видеокарте позы, копии и мимику. Считает всё шейдер TransformationSkinning.</summary>
public sealed class GpuAnimationFeature : SubRenderFeature
{
    private static readonly ConditionalWeakTable<ModelComponent, ModelBatch> Batches = [];
    private static readonly ConditionalWeakTable<ModelComponent, IndirectPart> Residents = [];
    private readonly ResidentCulling culling = new();
    private ConstantBufferOffsetReference meshInfo, residentInfo, motionNow, motionPast;
    private LogicalGroupReference group;

    public static void Attach(ModelComponent model, ModelBatch batch) => Batches.AddOrUpdate(model, batch);

    public static void Attach(ModelComponent model, IndirectPart part) => Residents.AddOrUpdate(model, part);

    internal static IndirectPart? ResidentOf(RenderObject item) => item.Source is ModelComponent model && Residents.TryGetValue(model, out var part) ? part : null;

    /// <summary>Подключить к рисованию моделей.</summary>
    public static Occlusion AddTo(Stride.Rendering.Compositing.GraphicsCompositor compositor, ProbeLight light, LiveLight live)
    {
        var own = new GpuAnimationFeature();
        for (int i = 0; i < compositor.RenderFeatures.Count; i++)
            if (compositor.RenderFeatures[i] is MeshRenderFeature usual)
                compositor.RenderFeatures[i] = Indirect(usual);
        foreach (var feature in compositor.RenderFeatures.OfType<MeshRenderFeature>())
        {
            foreach (var skinning in feature.RenderFeatures.OfType<SkinningRenderFeature>())
                skinning.MaxBones = 1;
            feature.RenderFeatures.Add(own);
            feature.RenderFeatures.Add(new ProbeLightFeature(light, live));
            foreach (var selector in feature.RenderStageSelectors.OfType<MeshTransparentRenderStageSelector>())
                selector.RenderGroup &= ~(RenderGroupMask)(1u << (int)ModelBatch.ShadowOnly);
        }
        return own.culling.Occlusion;
    }

    private static IndirectMeshFeature Indirect(MeshRenderFeature from)
    {
        var feature = new IndirectMeshFeature();
        foreach (var item in from.RenderFeatures.ToArray())
        {
            from.RenderFeatures.Remove(item);
            feature.RenderFeatures.Add(item);
        }
        foreach (var item in from.RenderStageSelectors) feature.RenderStageSelectors.Add(item);
        foreach (var item in from.PipelineProcessors) feature.PipelineProcessors.Add(item);
        feature.PipelineProcessors.Add(new StencilProcessor());
        feature.PipelineProcessors.Add(new OnTop());
        return feature;
    }

    protected override void InitializeCore()
    {
        var root = (RootEffectRenderFeature)RootRenderFeature;
        meshInfo = root.CreateDrawCBufferOffsetSlot("TransformationSkinning.PgMesh");
        residentInfo = root.CreateDrawCBufferOffsetSlot("TransformationSkinning.PgResident");
        motionNow = root.CreateDrawCBufferOffsetSlot("PgMotionOutput.PgMotionNow");
        motionPast = root.CreateDrawCBufferOffsetSlot("PgMotionOutput.PgMotionPast");
        group = root.CreateDrawLogicalGroup("PgAnimation");
    }

    internal static ModelBatch? BatchOf(RenderObject item) => Of(item);

    private static ModelBatch? Of(RenderObject item) => item.Source is ModelComponent model && Batches.TryGetValue(model, out var batch) ? batch : null;

    public override void Extract()
    {
        foreach (var item in RootRenderFeature.RenderObjects)
            if (Of(item) is { } batch) ((RenderMesh)item).InstanceCount = batch.Count;
    }

    public override unsafe void Prepare(RenderDrawContext context)
    {
        culling.NextFrame();
        foreach (var node in ((RootEffectRenderFeature)RootRenderFeature).RenderNodes)
        {
            if (node.RenderEffect.Reflection?.PerDrawLayout is not { } layout) continue;
            var place = layout.GetLogicalGroup(group);
            if (place.DescriptorEntryStart == -1) continue;
            if (ResidentOf(node.RenderObject) is { } part)
            {
                PrepareResident(context, node, part, layout, place.DescriptorEntryStart);
                continue;
            }
            if (Of(node.RenderObject) is not { } batch) continue;
            var shapes = batch.ShapesOf(((RenderMesh)node.RenderObject).Mesh);
            batch.Upload(context.CommandList);
            batch.Poses.Upload(context.CommandList);
            node.Resources.DescriptorSet.SetShaderResourceView(place.DescriptorEntryStart, batch.Poses.Buffer);
            node.Resources.DescriptorSet.SetShaderResourceView(place.DescriptorEntryStart + 1, batch.Instances);
            node.Resources.DescriptorSet.SetShaderResourceView(place.DescriptorEntryStart + 2, shapes?.Buffer ?? batch.Poses.Buffer);
            node.Resources.DescriptorSet.SetShaderResourceView(place.DescriptorEntryStart + 3, batch.Instances);      // PgVisible: здесь не нужен
            node.Resources.DescriptorSet.SetShaderResourceView(place.DescriptorEntryStart + 4, batch.Poses.Mixed);
            int at = layout.GetConstantBufferOffset(meshInfo), resident = layout.GetConstantBufferOffset(residentInfo);
            if (resident != -1) *(Vector4*)((byte*)node.Resources.ConstantBuffer.Data + resident) = default;
            if (at != -1) *(Vector4*)((byte*)node.Resources.ConstantBuffer.Data + at) =
                new Vector4(batch.Poses.Bones, shapes?.Vertices ?? 0, shapes is null ? 0 : 1, batch.Detailed ? 1 : 0);
            int now = layout.GetConstantBufferOffset(motionNow);
            int past = layout.GetConstantBufferOffset(motionPast);
            if (now != -1) *(Matrix*)((byte*)node.Resources.ConstantBuffer.Data + now) = MotionVectors.Now;      // проход скоростей
            if (past != -1) *(Matrix*)((byte*)node.Resources.ConstantBuffer.Data + past) = MotionVectors.Past;
        }
    }

    private unsafe void PrepareResident(RenderDrawContext context, in RenderNode node, IndirectPart part, RenderSystemResourceGroupLayout layout, int first)
    {
        var given = part.Prepare(context, node.RenderView, culling);
        var set = node.Resources.DescriptorSet;
        set.SetShaderResourceView(first, given.Poses);
        set.SetShaderResourceView(first + 1, given.Instances);
        set.SetShaderResourceView(first + 2, given.Poses);
        set.SetShaderResourceView(first + 3, given.Visible);
        set.SetShaderResourceView(first + 4, given.Poses);
        byte* data = (byte*)node.Resources.ConstantBuffer.Data;
        int mesh = layout.GetConstantBufferOffset(meshInfo), resident = layout.GetConstantBufferOffset(residentInfo);
        if (mesh != -1) *(Vector4*)(data + mesh) = given.Mesh;
        if (resident != -1) *(Vector4*)(data + resident) = given.Resident;
    }
}
