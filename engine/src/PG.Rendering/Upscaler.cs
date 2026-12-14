using Stride.Core.Mathematics;
using Stride.Graphics;
using Stride.Rendering;
using Stride.Rendering.Compositing;
using Stride.Rendering.Images;

namespace PG.Rendering;

/// <summary>Поля шейдера PgFsrSharp.</summary>
public static class PgFsrSharpKeys
{
    public static readonly ValueParameterKey<float> PgSharp = ParameterKeys.NewValue<float>();
}

/// <summary>
/// FSR 1: игра рисуется меньше, чем экран, и увеличивается с сохранением чётких краёв. Работает на любой видеокарте.
/// Интерфейс рисуется позже, сразу в полном размере.
/// </summary>
public sealed class Upscaler : SceneRendererBase
{
    private const float Sharpness = .6f;
    private const int Least = 64;
    private const PixelFormat Fine = PixelFormat.R16G16B16A16_Float;         // в обычных восьми битах резкость проявила бы ступеньки на ровном цвете

    private readonly ISceneRenderer child = null!;
    private Texture? color, depth, wide;
    private ImageEffectShader? up, sharp;

    /// <summary>Пустой конструктор требует Stride.</summary>
    public Upscaler() { }

    public Upscaler(ISceneRenderer scene) => child = scene;

    /// <summary>Во сколько раз картинка меньше экрана по каждой стороне: 1 — не меньше.</summary>
    public float Scale { get; set; } = 1;

    private bool On => Scale < .999f;

    private int Part(float side) => Math.Max(Least, (int)MathF.Round(side * Scale));

    protected override void CollectCore(RenderContext context)
    {
        using (context.SaveViewportAndRestore())
        {
            var full = context.ViewportState.Viewport0;
            if (On)
                context.ViewportState = new ViewportState { Viewport0 = new Viewport(0, 0, Part(full.Width), Part(full.Height)) };
            child.Collect(context);
        }
    }

    protected override void DrawCore(RenderContext context, RenderDrawContext drawContext)
    {
        var commands = drawContext.CommandList;
        if (!On || commands.RenderTargets[0] is not { } screen)
        {
            child.Draw(drawContext);
            return;
        }
        Prepare(drawContext.GraphicsDevice, screen);
        using (drawContext.PushRenderTargetsAndRestore())
        {
            commands.ResourceBarrierTransition(color!, BarrierLayout.RenderTarget);
            commands.SetRenderTargetAndViewport(depth, color);
            child.Draw(drawContext);
        }
        up ??= new ImageEffectShader("PgFsrUp") { DepthStencilState = DepthStencilStates.None };
        sharp ??= new ImageEffectShader("PgFsrSharp") { DepthStencilState = DepthStencilStates.None };
        sharp.Parameters.Set(PgFsrSharpKeys.PgSharp, Sharpness);
        Run(drawContext, up, color!, wide!);
        Run(drawContext, sharp, wide!, screen);
    }

    private static void Run(RenderDrawContext context, ImageEffectShader effect, Texture from, Texture to)
    {
        using var _ = context.PushRenderTargetsAndRestore();
        context.CommandList.ResourceBarrierTransition(from, BarrierLayout.ShaderResource);
        context.CommandList.ResourceBarrierTransition(to, BarrierLayout.RenderTarget);
        effect.SetInput(0, from);
        effect.SetOutput(to);
        using (GpuParts.Measure(context, GpuParts.Upscale)) effect.Draw(context);
    }

    private void Prepare(GraphicsDevice device, Texture screen)
    {
        int width = Part(screen.ViewWidth), height = Part(screen.ViewHeight);
        if (color is null || color.Width != width || color.Height != height)
        {
            Freed.Swap(ref color, Texture.New2D(device, width, height, Fine, TextureFlags.RenderTarget | TextureFlags.ShaderResource));
            Freed.Swap(ref depth, Texture.New2D(device, width, height, PixelFormat.D24_UNorm_S8_UInt, TextureFlags.DepthStencil | TextureFlags.ShaderResource));
        }
        if (wide is null || wide.Width != screen.ViewWidth || wide.Height != screen.ViewHeight)
            Freed.Swap(ref wide, Texture.New2D(device, screen.ViewWidth, screen.ViewHeight, Fine, TextureFlags.RenderTarget | TextureFlags.ShaderResource));
    }
}
