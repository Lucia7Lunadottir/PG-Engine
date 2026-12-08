using Stride.Core.Mathematics;
using Stride.Graphics;
using Stride.Rendering;
using Stride.Rendering.Images;

namespace PG.Rendering.Mirrors;

/// <summary>Поля шейдера PgCaptureStore.</summary>
public static class PgCaptureStoreKeys
{
    public static readonly ValueParameterKey<Matrix> PgBack = ParameterKeys.NewValue<Matrix>();
    public static readonly ValueParameterKey<Matrix> PgEye = ParameterKeys.NewValue<Matrix>();
    public static readonly ValueParameterKey<Vector4> PgFrom = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> PgFog = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> PgFogMore = ParameterKeys.NewValue<Vector4>();
}

/// <summary>Кладёт нарисованное со стороны туда, откуда его возьмёт отражение, и по дороге добавляет туман.</summary>
public sealed class SideStore(Fog fog)
{
    private ImageEffectShader? shader;

    /// <summary>Есть ли что добавлять.</summary>
    public bool Foggy => fog.Enabled && fog.Density > 0;

    /// <summary>mirror — плоское зеркало; from — откуда снято; projection — с какой проекцией рисовали на самом деле.</summary>
    public void Run(RenderDrawContext context, Texture screen, Texture? depth, Texture to, in Viewport where, in Matrix view, in Matrix projection, Vector3 from, bool mirror)
    {
        shader ??= new ImageEffectShader("PgCaptureStore") { DepthStencilState = DepthStencilStates.None };
        bool deep = depth is { IsMultiSampled: false, IsShaderResource: true };
        shader.Parameters.Set(PgCaptureStoreKeys.PgBack, Matrix.Invert(view * projection));
        shader.Parameters.Set(PgCaptureStoreKeys.PgEye, view);
        shader.Parameters.Set(PgCaptureStoreKeys.PgFrom, new Vector4(from, deep ? 1 : 0));
        shader.Parameters.Set(PgCaptureStoreKeys.PgFog, new Vector4(fog.Color.R, fog.Color.G, fog.Color.B, Foggy ? fog.Density : 0));
        shader.Parameters.Set(PgCaptureStoreKeys.PgFogMore, new Vector4(fog.FogStart, fog.SkipBackground ? 1 : 0, mirror ? 1 : 0, 0));
        shader.SetInput(0, screen);
        if (deep) shader.SetInput(1, depth);
        using (context.PushRenderTargetsAndRestore())
        {
            shader.SetViewport(where);
            shader.SetOutput(to);
            shader.Draw(context);
        }
        context.CommandList.ResourceBarrierTransition(to, BarrierLayout.ShaderResource);
    }
}
