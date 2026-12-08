using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Graphics;
using Stride.Rendering;
using Stride.Rendering.Compositing;
using Stride.Rendering.Images;

namespace PG.Rendering.Mirrors;

/// <summary>Поля шейдера PgCapture.</summary>
public static class PgCaptureKeys
{
    public static readonly ValueParameterKey<Vector4> PgSpot0 = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> PgSpot1 = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> PgSpotSize = ParameterKeys.NewValue<Vector4>();
    public static readonly ObjectParameterKey<Texture> PgAround0 = ParameterKeys.NewObject<Texture>();
    public static readonly ObjectParameterKey<Texture> PgAround1 = ParameterKeys.NewObject<Texture>();
}

/// <summary>Поля шейдера PgCaptureStore.</summary>
public static class PgCaptureStoreKeys
{
    public static readonly ValueParameterKey<Matrix> PgBack = ParameterKeys.NewValue<Matrix>();
    public static readonly ValueParameterKey<Vector4> PgFrom = ParameterKeys.NewValue<Vector4>();
}

/// <summary>Один снимок окружения: шесть сторон вокруг точки на одной картинке, 3 на 2.</summary>
public sealed class Spot
{
    public const int Faces = 6, Columns = 3;

    public string Id { get; set; } = "";
    public Vector3 Center { get; set; }

    /// <summary>Насколько велик сам предмет.</summary>
    public float Size { get; set; }
    public Texture? Picture { get; set; }

    /// <summary>Сколько сторон уже снято: пока не все, снимком пользоваться рано.</summary>
    public int Done { get; set; }

    public int Next { get; set; }

    /// <summary>Как стояла сцена, когда начали этот круг.</summary>
    public int Seen { get; set; }

    /// <summary>Сколько сторон снято с тех пор, как сцена не менялась.</summary>
    public int Calm { get; set; }

    public bool Ready => Done >= Faces;
}

/// <summary>Снимает по одной стороне за кадр.</summary>
public sealed class CapturePass(GraphicsDevice device, Scene scene, GraphicsCompositor compositor, ForwardRenderer main) : SidePass(device, scene, compositor, main)
{
    private const float Near = .05f, Far = 1000;

    // куда смотрит сторона и где у неё верх; шейдер PgCapture считает так же
    private static readonly (Vector3 Ahead, Vector3 Up)[] Sides =
        [(Vector3.UnitX, Vector3.UnitY), (-Vector3.UnitX, Vector3.UnitY), (Vector3.UnitY, Vector3.UnitZ), (-Vector3.UnitY, Vector3.UnitZ), (Vector3.UnitZ, Vector3.UnitY), (-Vector3.UnitZ, Vector3.UnitY)];

    private ImageEffectShader? store;
    private Spot? spot;

    public Animation.CameraCone Look(Spot at, int side)
    {
        spot = at;
        (Width, Height) = (side, side);
        if (at.Picture is null || at.Picture.Height != side * 2)
        {
            at.Picture = Texture.New2D(Device, side * Spot.Columns, side * 2, PixelFormat.R16G16B16A16_Float, TextureFlags.RenderTarget | TextureFlags.ShaderResource);
            (at.Done, at.Next, at.Calm) = (0, 0, 0);
        }
        var (ahead, up) = Sides[at.Next];
        Camera.NearClipPlane = Near;
        Camera.FarClipPlane = Far;
        Camera.VerticalFieldOfView = 90;
        Camera.ViewMatrix = Matrix.LookAtRH(at.Center, at.Center + ahead, up);
        Camera.ProjectionMatrix = Matrix.PerspectiveFovRH(MathUtil.PiOverTwo, 1, Near, Far);
        return new Animation.CameraCone(Camera.ViewMatrix, 90, 1, Far);
    }

    protected override void Ready(RenderDrawContext context, Texture screen, Texture? depth)
    {
        if (spot?.Picture is not { } picture) return;
        store ??= new ImageEffectShader("PgCaptureStore") { DepthStencilState = DepthStencilStates.None };
        bool deep = depth is { IsMultiSampled: false, IsShaderResource: true };
        store.Parameters.Set(PgCaptureStoreKeys.PgBack, Matrix.Invert(Camera.ViewMatrix * Camera.ProjectionMatrix));
        store.Parameters.Set(PgCaptureStoreKeys.PgFrom, new Vector4(spot.Center, deep ? 1 : 0));
        store.SetInput(0, screen);
        if (deep) store.SetInput(1, depth);
        int side = picture.Height / 2;
        using (context.PushRenderTargetsAndRestore())
        {
            store.SetViewport(new Viewport(spot.Next % Spot.Columns * side, spot.Next / Spot.Columns * side, side, side));
            store.SetOutput(picture);
            store.Draw(context);
        }
        context.CommandList.ResourceBarrierTransition(picture, BarrierLayout.ShaderResource);
        spot.Next = (spot.Next + 1) % Spot.Faces;
        spot.Done = Math.Min(Spot.Faces, spot.Done + 1);
        spot.Calm++;
    }
}
