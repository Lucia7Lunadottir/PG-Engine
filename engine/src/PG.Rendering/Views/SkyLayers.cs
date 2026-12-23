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
    public static readonly ValueParameterKey<Vector4> PgEyeAt = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> PgCloudSize = ParameterKeys.NewValue<Vector4>();
}

/// <summary>
/// Что лежит поверх кадра и требует чёткости каждой точки экрана, а не куба неба: звёзды (её просьба 23.12, только на небе)
/// и облака (SkyClouds, компонент Clouds: и на небе, и перед горами). Рисуется после кадра, до тумана-лучей и TAA. Поля
/// звёзд ставит SkyView, облаков — CloudsView.
/// В зеркалах и снимках камер (Strangers) не рисуется: там небо — куб, а облака стоили бы ещё целый проход.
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

    /// <summary>Объёмные облака (компонент Clouds).</summary>
    public SkyClouds Clouds { get; } = new();

    /// <summary>Виды зеркал и снимков камер: им слоёв неба не нужно.</summary>
    public HashSet<RenderView>? Strangers { get; set; }

    private bool Covered => fog.Sky is not null;                                     // туман закрывает небо (CoverSky)

    private bool StarsShown => Stars > 0 && Night > 0 && !Covered;                   // звёзды за таким туманом не видны

    private bool Visible => StarsShown || Clouds.Wanted;

    public void Draw(RenderDrawContext context, Texture color, Texture? depth)
    {
        var view = context.RenderContext.RenderView;
        if (!Visible || Strangers?.Contains(view) == true || depth is null || !depth.IsShaderResource || depth.IsMultiSampled)
            return;
        var mist = fog.Mist;
        Clouds.Mist = Covered ? new System.Numerics.Vector2(mist.X, mist.Y) : default;     // облака тонут в нём по своему расстоянию
        var clouds = Clouds.Draw(context, color, depth);
        float pixel = 2f / (Math.Max(view.Projection.M22, .0001f) * Math.Max(color.ViewHeight, 1));
        float turn = MathUtil.DegreesToRadians(Rotation);
        shader ??= new ImageEffectShader("PgSkyLayers") { DepthStencilState = DepthStencilStates.None, BlendState = UnderCover };
        shader.Parameters.Set(PgSkyLayersKeys.PgUnview, Matrix.Invert(view.ViewProjection));
        shader.Parameters.Set(PgSkyLayersKeys.PgStars, new Vector4(StarsShown ? Stars : 0, (float)clock.Elapsed.TotalSeconds, pixel, Night));
        shader.Parameters.Set(PgSkyLayersKeys.PgTurn, new Vector4(MathF.Cos(turn), MathF.Sin(turn), clouds is null ? 0 : 1, 0));
        shader.Parameters.Set(PgSkyLayersKeys.PgEyeAt, new Vector4(Matrix.Invert(view.View).TranslationVector, 0));
        shader.Parameters.Set(PgSkyLayersKeys.PgCloudSize, new Vector4(clouds?.Width ?? 1, clouds?.Height ?? 1, depth.ViewWidth, depth.ViewHeight));
        using (context.PushRenderTargetsAndRestore())
        {
            context.CommandList.ResourceBarrierTransition(depth, BarrierLayout.ShaderResource);
            context.CommandList.ResourceBarrierTransition(color, BarrierLayout.RenderTarget);
            shader.SetInput(0, depth);
            shader.SetInput(1, clouds ?? depth);
            shader.SetOutput(color);
            using (GpuParts.Measure(context, GpuParts.Sky)) shader.Draw(context);
        }
    }
}
