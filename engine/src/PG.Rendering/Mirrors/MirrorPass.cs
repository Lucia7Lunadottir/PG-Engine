using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Graphics;
using Stride.Rendering;
using Stride.Rendering.Compositing;
using Stride.Rendering.Images;

namespace PG.Rendering.Mirrors;

/// <summary>Сцена с той стороны гладкой плоскости: в ней есть и то, чего нет на экране.</summary>
public sealed class MirrorPass(GraphicsDevice device, Scene scene, GraphicsCompositor compositor, ForwardRenderer main, SideStore store) : SidePass(device, scene, compositor, main)
{
    private const float Skin = .01f;        // самой плоскости в снимке быть не должно

    private Texture? picture, soft, half;
    private readonly ImageScaler shrink = new();
    private Matrix cut;

    public Texture Picture => picture ?? Device.GetSharedWhiteTexture();

    public Texture Blank => Device.GetSharedWhiteTexture();

    /// <summary>Плоскость матовая: снимку нужны расстояния и уменьшенная копия для размытия.</summary>
    public bool Matte { get; set; }

    /// <summary>Снимок вчетверо меньше; null — ещё не нужен.</summary>
    public Texture? Soft => Matte ? soft : null;

    /// <summary>Хоть раз нарисовано.</summary>
    public bool Drawn => picture is not null;

    protected override void Ready(RenderDrawContext context, Texture screen, Texture? depth)
    {
        sight.Keep(context, depth, View.View * cut);
        var commands = context.CommandList;
        if (picture is null || picture.Width != screen.Width || picture.Height != screen.Height || picture.Format != screen.Format)
            Freed.Swap(ref picture, Texture.New2D(Device, screen.Width, screen.Height, screen.Format, TextureFlags.ShaderResource | TextureFlags.RenderTarget));
        if (store.Foggy || Matte)
        {
            store.Run(context, screen, depth, picture, new Viewport(0, 0, picture.Width, picture.Height), Camera.ViewMatrix, cut, Matrix.Invert(Camera.ViewMatrix).TranslationVector, mirror: true);
            if (Matte) Shrink(context);
            return;
        }
        using (context.PushRenderTargetsAndRestore())
        {
            commands.SetRenderTarget(null, null);
            commands.Copy(screen, picture);
        }
        commands.ResourceBarrierTransition(picture, BarrierLayout.ShaderResource);
    }

    private void Shrink(RenderDrawContext context)
    {
        using (context.PushRenderTargetsAndRestore())
        {
            Freed.Swap(ref half, Fit(half, 2));
            Freed.Swap(ref soft, Fit(soft, 4));
            Scale(context, picture!, half!);
            Scale(context, half!, soft!);
        }
    }

    private Texture Fit(Texture? now, int times)
    {
        int width = Math.Max(1, picture!.Width / times), height = Math.Max(1, picture.Height / times);
        return now is not null && now.Width == width && now.Height == height && now.Format == picture.Format ? now
            : Texture.New2D(Device, width, height, picture.Format, TextureFlags.ShaderResource | TextureFlags.RenderTarget);
    }

    private void Scale(RenderDrawContext context, Texture from, Texture to)
    {
        shrink.SetInput(from);
        shrink.SetOutput(to);
        shrink.Draw(context);
        context.CommandList.ResourceBarrierTransition(to, BarrierLayout.ShaderResource);
    }

    /// <summary>Посмотреть на сцену из-за плоскости. Изображение получается перевёрнутым слева направо: иначе у моделей пропали бы лица и остались изнанки.</summary>
    /// <remarks>scale — какую часть экрана рисует игра.</remarks>
    /// <summary>
    /// window — где на экране главной камеры видна сама грань (NDC: левый, нижний, правый, верхний); null — весь экран.
    /// Отражение видно только сквозь грань (её 16.12: «разве оно существует, если не видно?»): что вне этого окна,
    /// отсекается — и обычные предметы (Stride, по Camera.ProjectionMatrix), и трава с деревьями (ResidentCulling.Windows).
    /// Рисуется прежней проекцией (Bend), так что картинка в окне та же.
    /// </summary>
    public void Look(CameraComponent from, Vector3 point, Vector3 normal, float scale, Vector4? window = null)
    {
        var back = Device.Presenter.BackBuffer;
        (Width, Height) = (Math.Max(1, (int)(back.Width * scale)), Math.Max(1, (int)(back.Height * scale)));
        var view = Reflection(point, normal) * from.ViewMatrix * Matrix.Scaling(-1, 1, 1);
        Camera.NearClipPlane = from.NearClipPlane;
        Camera.FarClipPlane = from.FarClipPlane;
        Camera.VerticalFieldOfView = from.VerticalFieldOfView;
        Camera.ViewMatrix = view;
        var full = Matrix.PerspectiveFovRH(MathUtil.DegreesToRadians(from.VerticalFieldOfView), (float)Width / Height, from.NearClipPlane, from.FarClipPlane);
        // зеркало переворачивает x (Scaling(-1, 1, 1)): окно на экране — то же, только отражённое слева направо
        crop = window is { } w ? Crop(-w.Z, w.Y, -w.X, w.W) : Matrix.Identity;
        Camera.ProjectionMatrix = full * crop;
        cut = Cut(full, view, point + normal * Skin, normal);
    }

    private Matrix crop = Matrix.Identity;

    /// <summary>Своя глубина прошлого кадра: отсечение по перекрытию для отражения (Animation.ResidentCulling.Sights).</summary>
    private readonly Animation.Occlusion sight = new() { Enabled = true };

    public override void Bend()
    {
        View.Projection = cut;
        View.ViewProjection = View.View * cut;
        Animation.ResidentCulling.Windows[View] = View.ViewProjection * crop;      // трава и деревья — тоже только в окне
        Animation.ResidentCulling.Sights[View] = sight;
    }

    /// <summary>Растянуть кусок экрана [left, right] × [bottom, top] (NDC) на весь: его конус уже, а предметы те же.</summary>
    private static Matrix Crop(float left, float bottom, float right, float top)
    {
        var m = Matrix.Identity;
        m.M11 = 2 / Math.Max(right - left, 1e-4f);
        m.M22 = 2 / Math.Max(top - bottom, 1e-4f);
        m.M41 = -(left + right) / Math.Max(right - left, 1e-4f);
        m.M42 = -(bottom + top) / Math.Max(top - bottom, 1e-4f);
        return m;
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
