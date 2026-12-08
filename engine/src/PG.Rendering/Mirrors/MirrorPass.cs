using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Graphics;
using Stride.Rendering;
using Stride.Rendering.Compositing;
using Stride.Rendering.Images;

namespace PG.Rendering.Mirrors;

/// <summary>
/// Снимок сцены с той стороны гладкой плоскости: в нём есть и то, чего нет на экране. Рисуется перед самим кадром теми же стадиями,
/// поэтому шейдеры собираются один раз. Постобработки у снимка нет: она достанется ему вместе со всем кадром.
/// </summary>
public sealed class MirrorPass
{
    /// <summary>Вместо постобработки снимок просто сохраняется. Stride должен видеть те же буферы, что у кадра, поэтому про них спрашиваем у настоящей.</summary>
    private sealed class Keeper(IPostProcessingEffects like, MirrorPass owner) : IPostProcessingEffects
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public bool Enabled { get; set; } = true;
        public bool Initialized { get; private set; }
        public bool RequiresVelocityBuffer => like.RequiresVelocityBuffer;
        public bool RequiresNormalBuffer => like.RequiresNormalBuffer;
        public bool RequiresSpecularRoughnessBuffer => like.RequiresSpecularRoughnessBuffer;
        public string Name => "Mirror";

        public void Initialize(RenderContext context) => Initialized = true;

        public void Collect(RenderContext context) { }

        public void Draw(RenderDrawContext context) { }

        public void Draw(RenderDrawContext context, RenderOutputValidator output, Span<Texture> inputs, Texture depth, Texture target) => owner.Keep(context, inputs[0]);

        public void Dispose() { }
    }

    private readonly GraphicsDevice device;
    private readonly ForwardRenderer main, own;
    private readonly SceneCameraRenderer pass;
    private Texture? picture;

    public MirrorPass(GraphicsDevice device, Scene scene, GraphicsCompositor compositor, ForwardRenderer main)
    {
        (this.device, this.main) = (device, main);
        own = new ForwardRenderer { Clear = main.Clear, OpaqueRenderStage = main.OpaqueRenderStage, TransparentRenderStage = main.TransparentRenderStage, PostEffects = new Keeper(main.PostEffects, this) };
        foreach (var stage in main.ShadowMapRenderStages) own.ShadowMapRenderStages.Add(stage);
        var slot = new SceneCameraSlot();
        compositor.Cameras.Add(slot);
        pass = new SceneCameraRenderer { Camera = slot, Child = own, Enabled = false };
        Camera = new CameraComponent { UseCustomViewMatrix = true, UseCustomProjectionMatrix = true, Slot = slot.ToSlotId() };
        scene.Entities.Add(new Entity("Mirror camera") { Camera });
        compositor.Game = new SceneRendererCollection { pass, compositor.Game };
    }

    public CameraComponent Camera { get; }

    /// <summary>Чей это взгляд: для него не годятся подсказки от главной камеры.</summary>
    public RenderView View => pass.RenderView;

    public Texture Picture => picture ?? device.GetSharedWhiteTexture();

    public bool Enabled
    {
        get => pass.Enabled;
        set
        {
            pass.Enabled = value;
            own.MSAALevel = main.MSAALevel;
        }
    }

    private void Keep(RenderDrawContext context, Texture screen)
    {
        var commands = context.CommandList;
        if (picture is null || picture.Width != screen.Width || picture.Height != screen.Height || picture.Format != screen.Format)
            picture = Texture.New2D(device, screen.Width, screen.Height, screen.Format, TextureFlags.ShaderResource | TextureFlags.RenderTarget);      // прежнюю уберёт сборщик мусора: она может ещё рисоваться
        using (context.PushRenderTargetsAndRestore())
        {
            commands.SetRenderTarget(null, null);
            commands.Copy(screen, picture);
        }
        commands.ResourceBarrierTransition(picture, BarrierLayout.ShaderResource);
    }

    /// <summary>Посмотреть на сцену из-за плоскости. Изображение получается перевёрнутым слева направо: иначе у моделей пропали бы лица и остались изнанки.</summary>
    public void Look(CameraComponent from, Vector3 point, Vector3 normal)
    {
        const float Skin = .01f;        // самой плоскости в снимке быть не должно
        var view = Reflection(point, normal) * from.ViewMatrix * Matrix.Scaling(-1, 1, 1);
        Camera.NearClipPlane = from.NearClipPlane;
        Camera.FarClipPlane = from.FarClipPlane;
        Camera.VerticalFieldOfView = from.VerticalFieldOfView;
        Camera.ViewMatrix = view;
        var target = device.Presenter.BackBuffer;
        var projection = Matrix.PerspectiveFovRH(MathUtil.DegreesToRadians(from.VerticalFieldOfView), (float)target.Width / target.Height, from.NearClipPlane, from.FarClipPlane);
        Camera.ProjectionMatrix = Cut(projection, view, point + normal * Skin, normal);
    }

    /// <summary>Своё: у Plane в Stride знак расстояния не тот, что ждёт Matrix.Reflection.</summary>
    private static Matrix Reflection(Vector3 point, Vector3 n)
    {
        float shift = 2 * Vector3.Dot(point, n);
        return new Matrix(
            1 - 2 * n.X * n.X, -2 * n.X * n.Y, -2 * n.X * n.Z, 0,
            -2 * n.X * n.Y, 1 - 2 * n.Y * n.Y, -2 * n.Y * n.Z, 0,
            -2 * n.X * n.Z, -2 * n.Y * n.Z, 1 - 2 * n.Z * n.Z, 0,
            shift * n.X, shift * n.Y, shift * n.Z, 1);
    }

    /// <summary>Ближняя граница взгляда ложится на плоскость: то, что за ней, не рисуется (способ Ленгьела).</summary>
    private static Matrix Cut(Matrix projection, in Matrix view, Vector3 point, Vector3 normal)
    {
        var at = Vector3.TransformCoordinate(point, view);
        var up = Vector3.Normalize(Vector3.TransformNormal(normal, view));
        var plane = new Vector4(up, -Vector3.Dot(up, at));
        var corner = Vector4.Transform(new Vector4(MathF.Sign(plane.X), MathF.Sign(plane.Y), 1, 1), Matrix.Invert(projection));
        float share = Vector4.Dot(plane, corner);
        if (MathF.Abs(share) < 1e-6f) return projection;
        plane /= share;
        (projection.M13, projection.M23, projection.M33, projection.M43) = (plane.X, plane.Y, plane.Z, plane.W);
        return projection;
    }
}
