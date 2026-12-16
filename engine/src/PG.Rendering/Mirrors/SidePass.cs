using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Graphics;
using Stride.Rendering;
using Stride.Rendering.Compositing;
using Stride.Rendering.Images;

namespace PG.Rendering.Mirrors;

/// <summary>
/// Взгляд на сцену со стороны, перед самим кадром: для зеркал и снимков окружения. Рисуется теми же стадиями, что и кадр, поэтому шейдеры собираются один раз.
/// Постобработки нет: она достанется отражению вместе со всем кадром.
/// </summary>
public class SidePass
{
    /// <summary>Эту группу — стёкла зеркал — со стороны не видно: на них картинка для главной камеры.</summary>
    public const RenderGroup Glass = RenderGroup.Group20;

    /// <summary>Вместо постобработки картинка просто отдаётся. Stride должен видеть те же буферы, что у кадра, поэтому про них спрашиваем у настоящей.</summary>
    private sealed class Keeper(IPostProcessingEffects like, SidePass owner) : IPostProcessingEffects
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public bool Enabled { get; set; } = true;
        public bool Initialized { get; private set; }
        public bool RequiresVelocityBuffer => like.RequiresVelocityBuffer;
        public bool RequiresNormalBuffer => like.RequiresNormalBuffer;
        public bool RequiresSpecularRoughnessBuffer => like.RequiresSpecularRoughnessBuffer;
        public string Name => "Side";

        public void Initialize(RenderContext context) => Initialized = true;

        public void Collect(RenderContext context) { }

        public void Draw(RenderDrawContext context) { }

        public void Draw(RenderDrawContext context, RenderOutputValidator output, Span<Texture> inputs, Texture depth, Texture target) => owner.Ready(context, inputs[0], depth);

        public void Dispose() { }
    }

    /// <summary>Рисует в свою картинку своего размера.</summary>
    public sealed class Small : SceneRendererBase
    {
        /// <summary>Пустой конструктор требует Stride.</summary>
        public Small() { }

        private readonly SidePass owner = null!;

        internal Small(SidePass pass) => owner = pass;

        protected override void CollectCore(RenderContext context)
        {
            // Stride зовёт сбор и у выключенного: Enabled он смотрит только при рисовании. Без этой строки 4 вида
            // отражений каждый кадр собирали и готовили все объекты, даже с выключенными отражениями (замер 17.12).
            if (!Enabled) return;
            using (context.SaveViewportAndRestore())
            {
                context.ViewportState = new ViewportState { Viewport0 = new Viewport(0, 0, owner.Width, owner.Height) };
                owner.camera.Collect(context);
            }
        }

        protected override void DrawCore(RenderContext context, RenderDrawContext drawContext)
        {
            using (GpuParts.Measure(drawContext, GpuParts.Mirrors))
            using (drawContext.PushRenderTargetsAndRestore())
            {
                owner.Target();
                drawContext.CommandList.SetRenderTargetAndViewport(owner.depth, owner.color);
                owner.camera.Draw(drawContext);
            }
        }
    }

    private readonly ForwardRenderer main, own;
    private readonly SceneCameraRenderer camera;
    private readonly Small small;
    private Texture? color, depth;

    public SidePass(GraphicsDevice device, Scene scene, GraphicsCompositor compositor, ForwardRenderer main)
    {
        (Device, this.main) = (device, main);
        own = new ForwardRenderer { Clear = main.Clear, OpaqueRenderStage = main.OpaqueRenderStage, TransparentRenderStage = main.TransparentRenderStage, PostEffects = new Keeper(main.PostEffects, this) };
        foreach (var stage in main.ShadowMapRenderStages) own.ShadowMapRenderStages.Add(stage);        // сами тени — готовые: CalmShadows
        var slot = new SceneCameraSlot();
        compositor.Cameras.Add(slot);
        camera = new SceneCameraRenderer { Camera = slot, Child = own, RenderMask = RenderGroupMask.All & ~(RenderGroupMask)(1u << (int)Glass) & ~GizmoLayer.Mask };
        small = new Small(this) { Enabled = false };
        Camera = new CameraComponent { UseCustomViewMatrix = true, UseCustomProjectionMatrix = true, Slot = slot.ToSlotId() };
        scene.Entities.Add(new Entity("Side camera") { Camera });
        compositor.Game = new SceneRendererCollection { small, compositor.Game };
        AllViews.Add(camera.RenderView);
    }

    protected GraphicsDevice Device { get; }

    public CameraComponent Camera { get; }

    public RenderView View => camera.RenderView;

    /// <summary>Для профайлера: виды всех проходов со стороны (отметить их в строке видов).</summary>
    public static readonly HashSet<RenderView> AllViews = [];

    public int Width { get; set; } = 256;
    public int Height { get; set; } = 256;

    public bool Enabled
    {
        get => small.Enabled;
        set
        {
            small.Enabled = value;
            own.MSAALevel = main.MSAALevel;
            if (!value) camera.RenderView?.RenderObjects.Clear(false);     // старый список не готовить заново
        }
    }

    private void Target()
    {
        if (color is not null && color.Width == Width && color.Height == Height) return;
        color?.Dispose();
        depth?.Dispose();
        color = Texture.New2D(Device, Width, Height, PixelFormat.R8G8B8A8_UNorm_SRgb, TextureFlags.RenderTarget | TextureFlags.ShaderResource);
        depth = Texture.New2D(Device, Width, Height, PixelFormat.D24_UNorm_S8_UInt, TextureFlags.DepthStencil | TextureFlags.ShaderResource);
    }

    /// <summary>Картинка готова; она общая, после выхода её займут другие.</summary>
    protected virtual void Ready(RenderDrawContext context, Texture screen, Texture? depth) { }

    /// <summary>После того как посчитаны тени, перед рисованием.</summary>
    public virtual void Bend() { }
}

/// <summary>Даёт взглядам со стороны поправить себя, когда тени уже посчитаны: подрезанная проекция тени искажала.</summary>
public sealed class SideFeature : SubRenderFeature
{
    public List<SidePass> Passes { get; } = [];

    public override void Collect()
    {
        foreach (var pass in Passes)
            if (pass.Enabled) pass.Bend();
    }
}
