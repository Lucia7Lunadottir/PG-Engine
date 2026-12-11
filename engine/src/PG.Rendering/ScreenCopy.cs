using Stride.Core.Mathematics;
using Stride.Graphics;
using Stride.Rendering;

namespace PG.Rendering;

/// <summary>Поля шейдера PgScreen.</summary>
public static class PgScreenKeys
{
    public static readonly ObjectParameterKey<Texture> PgBehindPicture = ParameterKeys.NewObject<Texture>();
    public static readonly ObjectParameterKey<Texture> PgBehindDepth = ParameterKeys.NewObject<Texture>();
    public static readonly ValueParameterKey<Matrix> PgPast = ParameterKeys.NewValue<Matrix>();
    public static readonly ValueParameterKey<Vector4> PgReflectionOn = ParameterKeys.NewValue<Vector4>();
    public static readonly ObjectParameterKey<Texture> PgReflection = ParameterKeys.NewObject<Texture>();
}

/// <summary>
/// Что нарисовано к началу прозрачных: для стекла и воды. Своё, потому что Stride со сглаживанием MSAA отдаёт картинку, которую
/// шейдер прочитать не может. Пока прозрачных с преломлением нет, ничего не копируется.
/// </summary>
public sealed class ScreenCopy(GraphicsDevice device)
{
    private Texture? copy, depths;

    /// <summary>Есть ли материалы, которые смотрят сквозь себя.</summary>
    public bool Needed { get; set; }

    /// <summary>Взгляды из отражений: это ещё не экран.</summary>
    public HashSet<RenderView> Strangers { get; } = [];

    /// <summary>Нужна ли копия в этом кадре.</summary>
    public bool Wanted { get; set; }

    /// <summary>Откуда смотрела камера, когда снимали глубину.</summary>
    public Matrix Past { get; private set; }

    public Texture Depth => depths ?? device.GetSharedWhiteTexture();

    public Texture Picture => copy ?? device.GetSharedWhiteTexture();

    /// <summary>Сейчас начнут рисовать прозрачное.</summary>
    public void Take(RenderDrawContext context, RenderView view)
    {
        if (Strangers.Contains(view)) return;
        var commands = context.CommandList;
        if (!Wanted || commands.RenderTargets[0] is not { } screen) return;
        Wanted = false;         // один раз за кадр
        if (copy is null || copy.Width != screen.Width || copy.Height != screen.Height || copy.Format != screen.Format)
            Freed.Swap(ref copy, Texture.New2D(device, screen.Width, screen.Height, screen.Format, TextureFlags.ShaderResource | TextureFlags.RenderTarget));
        if (screen.IsMultiSampled) commands.CopyMultisample(screen, 0, copy, 0);
        else commands.Copy(screen, copy);
        commands.ResourceBarrierTransition(screen, BarrierLayout.RenderTarget);
        commands.ResourceBarrierTransition(copy, BarrierLayout.ShaderResource);
    }

    /// <summary>
    /// Картинка готова: запомнить её глубину для следующего кадра. Глубину самого кадра при MSAA Stride прочитать не даёт;
    /// шейдер ищет в прошлой ту же точку мира, поэтому движение камеры ей не мешает.
    /// </summary>
    public void Keep(RenderDrawContext context, Texture? depth)
    {
        if (!Needed || depth is null || depth.IsMultiSampled) return;
        if (depths is null || depths.Width != depth.Width || depths.Height != depth.Height || depths.Format != depth.Format)
            Freed.Swap(ref depths, Texture.New2D(device, depth.Width, depth.Height, depth.Format, TextureFlags.DepthStencil | TextureFlags.ShaderResource));
        using (context.PushRenderTargetsAndRestore())
        {
            context.CommandList.SetRenderTarget(null, null);
            context.CommandList.Copy(depth, depths);
        }
        context.CommandList.ResourceBarrierTransition(depths, BarrierLayout.ShaderResource);
        Past = context.RenderContext.RenderView.ViewProjection;
    }
}
