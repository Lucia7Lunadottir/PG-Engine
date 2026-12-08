using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Graphics;
using Stride.Rendering;
using Stride.Rendering.Compositing;

namespace PG.Rendering.Mirrors;

/// <summary>Сцена с той стороны гладкой плоскости: в ней есть и то, чего нет на экране.</summary>
public sealed class MirrorPass(GraphicsDevice device, Scene scene, GraphicsCompositor compositor, ForwardRenderer main, SideStore store) : SidePass(device, scene, compositor, main)
{
    private const float Skin = .01f;        // самой плоскости в снимке быть не должно

    private Texture? picture;
    private Matrix cut;

    public Texture Picture => picture ?? Device.GetSharedWhiteTexture();

    public Texture Blank => Device.GetSharedWhiteTexture();

    /// <summary>Хоть раз нарисовано.</summary>
    public bool Drawn => picture is not null;

    protected override void Ready(RenderDrawContext context, Texture screen, Texture? depth)
    {
        var commands = context.CommandList;
        if (picture is null || picture.Width != screen.Width || picture.Height != screen.Height || picture.Format != screen.Format)
            picture = Texture.New2D(Device, screen.Width, screen.Height, screen.Format, TextureFlags.ShaderResource | TextureFlags.RenderTarget);      // прежнюю уберёт сборщик мусора: она может ещё рисоваться
        if (store.Foggy)
        {
            store.Run(context, screen, depth, picture, new Viewport(0, 0, picture.Width, picture.Height), Camera.ViewMatrix, cut, Matrix.Invert(Camera.ViewMatrix).TranslationVector, mirror: true);
            return;
        }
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
        var back = Device.Presenter.BackBuffer;
        (Width, Height) = (back.Width, back.Height);
        var view = Reflection(point, normal) * from.ViewMatrix * Matrix.Scaling(-1, 1, 1);
        Camera.NearClipPlane = from.NearClipPlane;
        Camera.FarClipPlane = from.FarClipPlane;
        Camera.VerticalFieldOfView = from.VerticalFieldOfView;
        Camera.ViewMatrix = view;
        Camera.ProjectionMatrix = Matrix.PerspectiveFovRH(MathUtil.DegreesToRadians(from.VerticalFieldOfView), (float)Width / Height, from.NearClipPlane, from.FarClipPlane);
        cut = Cut(Camera.ProjectionMatrix, view, point + normal * Skin, normal);
    }

    public override void Bend()
    {
        View.Projection = cut;
        View.ViewProjection = View.View * cut;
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
