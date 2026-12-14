using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Graphics;
using Stride.Rendering;
using Stride.Rendering.Compositing;
using Stride.Rendering.Images;
using Stride.Rendering.Materials;
using Stride.Rendering.Materials.ComputeColors;
using Stride.Shaders;

namespace PG.Rendering.Views;

/// <summary>Поле шейдера PgFogRays.</summary>
public static class PgFogRaysKeys
{
    public static readonly ObjectParameterKey<Texture> PgFogDepth = ParameterKeys.NewObject<Texture>();
}

/// <summary>Поле шейдера PgFogUp.</summary>
public static class PgFogUpKeys
{
    public static readonly ValueParameterKey<Vector4> PgLens = ParameterKeys.NewValue<Vector4>();
}

/// <summary>
/// Лучи света в тумане: один раз на экран, в половинном размере, когда кадр уже нарисован и глубина известна, — и складываются с ним.
/// Рисует их купол вокруг камеры: обычный материал, поэтому источники и тени Stride даёт ему сам, а лучи считает PgFogRays.
/// </summary>
public sealed class FogRays
{
    public const RenderGroup Group = RenderGroup.Group22;
    public const RenderGroupMask Mask = (RenderGroupMask)(1u << (int)Group);
    private const PixelFormat Fine = PixelFormat.R16G16B16A16_Float;
    private const int Smaller = 2;

    private static readonly BlendStateDescription Add = new(Blend.One, Blend.One);

    private readonly GraphicsDevice device;
    private readonly Scene scene;
    private readonly Primitives primitives;
    private readonly RenderStage stage = new("FogRays", "FogRays");
    private Entity? dome;
    private Material? material;
    private Texture? rays, depths;
    private ImageEffectShader? up;

    public FogRays(GraphicsDevice device, Scene scene, Primitives primitives) => (this.device, this.scene, this.primitives) = (device, scene, primitives);

    public void AddTo(GraphicsCompositor compositor)
    {
        compositor.RenderStages.Add(stage);
        foreach (var feature in compositor.RenderFeatures.OfType<MeshRenderFeature>())
        {
            foreach (var usual in feature.RenderStageSelectors.OfType<MeshTransparentRenderStageSelector>())
                usual.RenderGroup &= ~Mask;
            feature.RenderStageSelectors.Add(new SimpleGroupToRenderStageSelector { EffectName = "StrideForwardShadingEffect", RenderGroup = Mask, RenderStage = stage });
            feature.PipelineProcessors.Add(new Look { Stage = stage });
            feature.RenderFeatures.Add(new Shader(stage));
        }
    }

    /// <summary>Перед кадром. on — туман с лучами есть.</summary>
    public void Update(Vector3 eye, float far, bool on)
    {
        if (!on)
        {
            if (dome?.Scene is not null) scene.Entities.Remove(dome);
            return;
        }
        dome ??= Make();
        if (dome.Scene is null) scene.Entities.Add(dome);
        dome.Transform.Position = eye;
        dome.Transform.Scale = new Vector3(far * .9f);
    }

    public void Collect(RenderContext context)
    {
        stage.Output = new RenderOutputDescription(Fine, PixelFormat.None, MultisampleCount.None);
        stage.OutputValidator.Validate(ref stage.Output);
        if (!context.RenderView.RenderStages.Any(s => s.Index == stage.Index))
            context.RenderView.RenderStages.Add(stage);
    }

    /// <summary>Кадр нарисован и лежит в color, его глубина — в depth.</summary>
    public void Draw(RenderDrawContext context, Texture color, Texture? depth)
    {
        var view = context.RenderContext.RenderView;
        var mine = view.RenderStages.FirstOrDefault(s => s.Index == stage.Index);
        if (mine.SortedRenderNodes is not { Count: > 0 } || depth is null || depth.IsMultiSampled) return;
        using var measured = GpuParts.Measure(context, GpuParts.FogRays);
        bool ready = Prepare(color, depth);
        var commands = context.CommandList;
        using var _ = context.PushRenderTargetsAndRestore();
        commands.SetRenderTarget(null, null);
        commands.Copy(depth, depths!);
        commands.ResourceBarrierTransition(depths!, BarrierLayout.ShaderResource);
        if (!ready) return;                                 // текстуры новые: материал узнает о них в следующем кадре
        commands.ResourceBarrierTransition(rays!, BarrierLayout.RenderTarget);
        commands.Clear(rays!, new Color4(0, 0, 0, 0));
        commands.SetRenderTargetAndViewport(null, rays);
        context.RenderContext.RenderSystem.Draw(context, view, stage);
        commands.SetRenderTarget(null, null);
        commands.ResourceBarrierTransition(rays!, BarrierLayout.ShaderResource);
        commands.ResourceBarrierTransition(color, BarrierLayout.RenderTarget);
        up ??= new ImageEffectShader("PgFogUp") { DepthStencilState = DepthStencilStates.None, BlendState = Add };
        up.Parameters.Set(PgFogUpKeys.PgLens, new Vector4(view.Projection.M43, view.Projection.M33, 0, 0));
        up.SetInput(0, rays!);
        up.SetInput(1, depths!);
        up.SetOutput(color);
        up.Draw(context);
    }

    private bool Prepare(Texture color, Texture depth)
    {
        int width = Math.Max(1, color.ViewWidth / Smaller), height = Math.Max(1, color.ViewHeight / Smaller);
        if (rays is null || rays.Width != width || rays.Height != height)
            Freed.Swap(ref rays, Texture.New2D(device, width, height, Fine, TextureFlags.RenderTarget | TextureFlags.ShaderResource));
        if (depths is not null && depths.Width == depth.Width && depths.Height == depth.Height && depths.Format == depth.Format)
            return true;
        Freed.Swap(ref depths, Texture.New2D(device, depth.Width, depth.Height, depth.Format, TextureFlags.DepthStencil | TextureFlags.ShaderResource));
        foreach (var pass in material!.Passes) pass.Parameters.Set(PgFogRaysKeys.PgFogDepth, depths);
        return false;
    }

    private Entity Make()
    {
        material = Material.New(device, new MaterialDescriptor
        {
            Attributes = new MaterialAttributes
            {
                Diffuse = new MaterialDiffuseMapFeature(new ComputeColor(Color4.Black)),
                DiffuseModel = new MaterialDiffuseLambertModelFeature(),
                CullMode = CullMode.None,                   // камера внутри
            },
        });
        foreach (var pass in material.Passes)
            pass.Parameters.Set(PgFogRaysKeys.PgFogDepth, depths ?? device.GetSharedWhiteTexture());
        var model = new Model { primitives.Get("Sphere") };
        model.Materials.Add(material);
        return new Entity("FogRays") { new ModelComponent(model) { IsShadowCaster = false, RenderGroup = Group } };
    }

    /// <summary>В нашем проходе цвет материала считает PgFogRays. Из самого материала Stride этого не берёт.</summary>
    private sealed class Shader(RenderStage stage) : SubRenderFeature
    {
        private static readonly ShaderClassSource Rays = new("PgFogRays");

        public override void PrepareEffectPermutations(RenderDrawContext context)
        {
            var root = (RootEffectRenderFeature)RootRenderFeature;
            var effects = root.RenderData.GetData(root.RenderEffectKey);
            int slot = root.GetEffectPermutationSlot(stage).Index, slots = root.EffectPermutationSlotCount;
            foreach (var item in root.RenderObjects)
                if (effects[item.StaticObjectNode * slots + slot] is { } effect && effect.IsUsedDuringThisFrame(RenderSystem))
                    effect.EffectValidator.ValidateParameter(MaterialKeys.PixelStageSurfaceFilter, Rays);
        }
    }

    /// <summary>Купол рисуется на всё: за чем он — решает глубина кадра в шейдере.</summary>
    private sealed class Look : PipelineProcessor
    {
        public RenderStage? Stage { get; init; }

        public override void Process(RenderNodeReference reference, ref RenderNode node, RenderObject item, PipelineStateDescription state)
        {
            if (node.RenderStage != Stage) return;
            state.DepthStencilState = DepthStencilStates.None;
            state.BlendState = BlendStates.Opaque;
        }
    }
}
