using Stride.Core.Mathematics;
using Stride.Graphics;
using Stride.Rendering;
using Stride.Rendering.Images;

namespace PG.Rendering;

/// <summary>Поля шейдера PgMotionBlur.</summary>
public static class PgMotionBlurKeys
{
    public static readonly ValueParameterKey<Matrix> PgBack = ParameterKeys.NewValue<Matrix>();
    public static readonly ValueParameterKey<Vector4> PgBlur = ParameterKeys.NewValue<Vector4>();
}

/// <summary>
/// Размытие в движении. Как сдвинулась точка за кадр, узнаётся по глубине и двум матрицам камеры (этого и прошлого кадра):
/// так движется всё неподвижное. Движущиеся копии (пони) пишут свою скорость сами (MotionVectors.cs): пони, бегущая
/// вместе с камерой, на экране стоит и остаётся чёткой. Скорости Stride (MeshVelocity) не годятся: пачки рисуются одним
/// вызовом на много копий, а Stride берёт одну матрицу на вызов.
/// </summary>
public sealed class MotionBlur
{
    private const float Longest = .05f;         // самый длинный след — 5 % экрана: дальше смазанное уже не читается

    private ImageEffectShader? shader;
    private Texture? blurred;
    private Matrix plain;
    private Matrix past;
    private bool known;
    private bool remembered;

    /// <summary>Доля кадра, за которую копится след (PostProcessing → MotionBlur); 0 — выключено.</summary>
    public float Strength { get; set; }

    /// <summary>Размытие разрешено: идёт игра, а не окно «Сцена».</summary>
    public bool Allowed { get; set; }

    public bool Enabled => Allowed && Strength > 0;

    /// <summary>Чужие взгляды — зеркала и снимки: их не размывать.</summary>
    public HashSet<RenderView>? Strangers { get; set; }

    /// <summary>Этот кадр — для «Сцены» в идущей игре.</summary>
    public bool Aside { get; set; }

    /// <summary>Перед кадром (до сдвига камеры TAA): запомнить, куда смотрит камера.</summary>
    public void Remember(RenderView view)
    {
        if (!Enabled || Aside || Strangers?.Contains(view) == true)
            return;
        plain = view.View * view.Projection;
        remembered = true;
        MotionVectors.Now = plain;
        MotionVectors.Past = known ? past : plain;
    }

    /// <summary>Кадр нарисован: смазать его. Возвращает смазанный кадр или тот же, если смазывать нечего.</summary>
    public Texture Apply(RenderDrawContext context, Texture color, Texture? depth, Texture? speeds)
    {
        if (!remembered || Aside)
        {
            known = false;
            return color;
        }
        remembered = false;
        bool ready = known;
        known = true;
        var back = Matrix.Invert(plain) * past;
        past = plain;
        if (!ready || depth is null || !depth.IsShaderResource || depth.IsMultiSampled)
            return color;
        if (blurred is null || blurred.Width != color.ViewWidth || blurred.Height != color.ViewHeight || blurred.Format != color.Format)
            Freed.Swap(ref blurred, Texture.New2D(context.GraphicsDevice, color.ViewWidth, color.ViewHeight, color.Format, TextureFlags.RenderTarget | TextureFlags.ShaderResource));
        shader ??= new ImageEffectShader("PgMotionBlur") { DepthStencilState = DepthStencilStates.None };
        shader.Parameters.Set(PgMotionBlurKeys.PgBack, back);
        shader.Parameters.Set(PgMotionBlurKeys.PgBlur, new Vector4(Strength, Longest, speeds is null ? 0 : 1, 0));
        var commands = context.CommandList;
        using (context.PushRenderTargetsAndRestore())
        {
            commands.ResourceBarrierTransition(color, BarrierLayout.ShaderResource);
            commands.ResourceBarrierTransition(depth, BarrierLayout.ShaderResource);
            commands.ResourceBarrierTransition(blurred!, BarrierLayout.RenderTarget);
            shader.SetInput(0, color);
            shader.SetInput(1, depth);
            shader.SetInput(2, speeds ?? depth);
            shader.SetOutput(blurred!);
            using (GpuParts.Measure(context, GpuParts.MotionBlur)) shader.Draw(context);
            commands.ResourceBarrierTransition(blurred!, BarrierLayout.ShaderResource);
        }
        return blurred!;
    }
}
