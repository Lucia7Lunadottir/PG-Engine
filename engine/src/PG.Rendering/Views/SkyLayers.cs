using Stride.Core.Mathematics;
using Stride.Graphics;
using Stride.Rendering;
using Stride.Rendering.Images;

namespace PG.Rendering.Views;

/// <summary>Поля шейдера PgSkyLayers.</summary>
public static class PgSkyLayersKeys
{
    public static readonly ValueParameterKey<Matrix> PgUnview = ParameterKeys.NewValue<Matrix>();
    public static readonly ValueParameterKey<Vector4> PgStars = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> PgTurn = ParameterKeys.NewValue<Vector4>();
}

/// <summary>
/// Что лежит поверх неба и требует чёткости каждой точки экрана, а не куба неба: звёзды (её просьба 23.12; потом — облака).
/// Рисуется после кадра, до тумана-лучей и TAA, только там, где за точкой ничего нет. Поля ставит SkyView.
/// </summary>
public sealed class SkyLayers(FogView fog)
{
    private static readonly BlendStateDescription UnderCover = new(Blend.One, Blend.SourceAlpha);      // итог = это + кадр × альфа

    private readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
    private ImageEffectShader? shader;

    /// <summary>Сила звёзд (поле Stars): 0 — звёзд нет.</summary>
    public float Stars { get; set; }

    /// <summary>Насколько звёзды видны сейчас: 0 — день, 1 — ночь. Ставит SkyView по солнцу или по цвету неба.</summary>
    public float Night { get; set; }

    /// <summary>Поворот неба вокруг вертикали, градусов (поле Rotation).</summary>
    public float Rotation { get; set; }

    private bool Visible => Stars > 0 && Night > 0 && fog.Sky is null;       // туман, закрывающий небо, закрывает и звёзды

    public void Draw(RenderDrawContext context, Texture color, Texture? depth)
    {
        if (!Visible || depth is null || !depth.IsShaderResource || depth.IsMultiSampled)
            return;
        var view = context.RenderContext.RenderView;
        float pixel = 2f / (Math.Max(view.Projection.M22, .0001f) * Math.Max(color.ViewHeight, 1));
        float turn = MathUtil.DegreesToRadians(Rotation);
        shader ??= new ImageEffectShader("PgSkyLayers") { DepthStencilState = DepthStencilStates.None, BlendState = UnderCover };
        shader.Parameters.Set(PgSkyLayersKeys.PgUnview, Matrix.Invert(view.ViewProjection));
        shader.Parameters.Set(PgSkyLayersKeys.PgStars, new Vector4(Stars, (float)clock.Elapsed.TotalSeconds, pixel, Night));
        shader.Parameters.Set(PgSkyLayersKeys.PgTurn, new Vector4(MathF.Cos(turn), MathF.Sin(turn), 0, 0));
        using (context.PushRenderTargetsAndRestore())
        {
            context.CommandList.ResourceBarrierTransition(depth, BarrierLayout.ShaderResource);
            context.CommandList.ResourceBarrierTransition(color, BarrierLayout.RenderTarget);
            shader.SetInput(0, depth);
            shader.SetOutput(color);
            using (GpuParts.Measure(context, GpuParts.Sky)) shader.Draw(context);
        }
    }
}
