using System.Runtime.CompilerServices;
using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Rendering;

namespace PG.Rendering.Animation;

/// <summary>Отдаёт видеокарте позы и номера кадров. Кости считает шейдер TransformationSkinning.</summary>
public sealed class GpuAnimationFeature : SubRenderFeature
{
    private static readonly ConditionalWeakTable<ModelComponent, SkinPose> Poses = [];
    private ConstantBufferOffsetReference frames, mix;
    private LogicalGroupReference group;

    public static void Attach(ModelComponent model, SkinPose pose) => Poses.AddOrUpdate(model, pose);

    public static SkinPose? Of(ModelComponent model) => Poses.TryGetValue(model, out var pose) ? pose : null;

    /// <summary>Подключить к рисованию моделей.</summary>
    public static void AddTo(Stride.Rendering.Compositing.GraphicsCompositor compositor)
    {
        foreach (var feature in compositor.RenderFeatures.OfType<MeshRenderFeature>())
        {
            foreach (var skinning in feature.RenderFeatures.OfType<SkinningRenderFeature>()) skinning.MaxBones = 1;
            feature.RenderFeatures.Add(new GpuAnimationFeature());
        }
    }

    protected override void InitializeCore()
    {
        var root = (RootEffectRenderFeature)RootRenderFeature;
        frames = root.CreateDrawCBufferOffsetSlot("TransformationSkinning.PgFrames");
        mix = root.CreateDrawCBufferOffsetSlot("TransformationSkinning.PgMix");
        group = root.CreateDrawLogicalGroup("PgAnimation");
    }

    public override unsafe void Prepare(RenderDrawContext context)
    {
        foreach (var node in ((RootEffectRenderFeature)RootRenderFeature).RenderNodes)
        {
            if (node.RenderEffect.Reflection?.PerDrawLayout is not { } layout) continue;
            var place = layout.GetLogicalGroup(group);
            if (place.DescriptorEntryStart == -1 || node.RenderObject.Source is not ModelComponent model || Of(model) is not { } pose) continue;
            node.Resources.DescriptorSet.SetShaderResourceView(place.DescriptorEntryStart, pose.Bank.Buffer);

            float now = MathF.Floor(pose.Now), before = MathF.Floor(pose.Before);
            var data = (byte*)node.Resources.ConstantBuffer.Data;
            int at = layout.GetConstantBufferOffset(frames);
            if (at != -1) *(Vector4*)(data + at) = new Vector4(now, Math.Min(now + 1, pose.NowLast), before, Math.Min(before + 1, pose.BeforeLast));
            at = layout.GetConstantBufferOffset(mix);
            if (at != -1) *(Vector4*)(data + at) = new Vector4(pose.Now - now, pose.Before - before, pose.Fade, pose.Bank.Bones);
        }
    }
}
