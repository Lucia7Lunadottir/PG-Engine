using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Graphics;
using Stride.Rendering;
using Stride.Rendering.Compositing;
using Stride.Rendering.Images;

namespace PG.Rendering.Mirrors;

/// <summary>Взгляд на сцену с места объекта в свою картинку (RenderTexture кода игры). Тем же путём, что зеркала.</summary>
public sealed class CameraPicturePass(GraphicsDevice device, Scene scene, GraphicsCompositor compositor, ForwardRenderer main) : SidePass(device, scene, compositor, main)
{
    private readonly ImageScaler copy = new();

    /// <summary>Картинка, которую видят материалы. Пока снимка нет — та, что дали в <see cref="Use"/>.</summary>
    public Texture? Picture { get; private set; }

    /// <summary>Рисовать в эту картинку, с места world, с таким обзором.</summary>
    public void Use(Texture picture, Matrix world, float fieldOfView, float near, float far)
    {
        Picture = picture;
        (Width, Height) = (picture.Width, picture.Height);
        Camera.NearClipPlane = near;
        Camera.FarClipPlane = far;
        Camera.VerticalFieldOfView = fieldOfView;
        world.Decompose(out _, out Quaternion turn, out var place);
        Camera.ViewMatrix = Matrix.Invert(Matrix.RotationQuaternion(turn) * Matrix.Translation(place));      // смотрит туда же, куда transform.Forward (−Z), размер объекта не важен
        Camera.ProjectionMatrix = Matrix.PerspectiveFovRH(MathUtil.DegreesToRadians(fieldOfView), (float)Width / Height, near, far);
    }

    protected override void Ready(RenderDrawContext context, Texture screen, Texture? depth)
    {
        if (Picture is null) return;
        using (context.PushRenderTargetsAndRestore())
        {
            copy.SetInput(screen);
            copy.SetOutput(Picture);
            copy.Draw(context);
        }
        context.CommandList.ResourceBarrierTransition(Picture, BarrierLayout.ShaderResource);
    }
}
