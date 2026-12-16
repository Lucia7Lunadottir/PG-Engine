using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using Stride.Core.Mathematics;
using Stride.Graphics;
using Stride.Rendering;
using Stride.Rendering.Lights;
using Stride.Rendering.Shadows;
using Datas = System.Collections.Generic.Dictionary<Stride.Rendering.RenderView, Stride.Rendering.Lights.ForwardLightingRenderFeature.RenderViewLightData>;

namespace PG.Rendering.Shadows;

/// <summary>
/// Её идея: тень пересчитывается не каждый кадр, а с промежутком. Стоит между Stride и его картами теней: рисует их раз в Every миллисекунд,
/// остальные кадры берёт готовые. Взглядам из отражений тоже отдаёт готовые: свои стоили бы ещё четырёх проходов по сцене каждому.
/// </summary>
public sealed class CalmShadows(ShadowMapRenderer inner) : IShadowMapRenderer
{
    private readonly Dictionary<RenderLight, LightShadowMapTexture> kept = [];
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private RenderView? main;
    private bool fresh, drawn;

    /// <summary>Взгляды из отражений.</summary>
    public HashSet<RenderView> Borrowers { get; } = [];

    /// <summary>Не чаще, миллисекунд; 0 — каждый кадр.</summary>
    public double Every { get; set; }

    public RenderSystem RenderSystem
    {
        get => inner.RenderSystem;
        set => inner.RenderSystem = value;
    }

    public HashSet<RenderView> RenderViewsWithShadows => inner.RenderViewsWithShadows;

    public List<ILightShadowMapRenderer> Renderers => inner.Renderers;

    public LightShadowMapTexture FindShadowMap(RenderView renderView, RenderLight light) =>
        kept.GetValueOrDefault(light) is { } ready && (Borrowers.Contains(renderView) || renderView == main) ? ready : inner.FindShadowMap(renderView, light);

    /// <summary>Вид «без теней» в «Сцене»: в этом кадре теней нет совсем.</summary>
    public bool Off { get; set; }

    public void Collect(RenderContext context, Datas datas)
    {
        if (Off)
        {
            foreach (var data in datas.Values) data.RenderLightsWithShadows.Clear();
            return;
        }
        RenderViewsWithShadows.ExceptWith(Borrowers);
        main = RenderViewsWithShadows.FirstOrDefault() ?? main;
        drawn = false;
        fresh = main is null || clock.Elapsed.TotalMilliseconds >= Every || !datas.TryGetValue(main, out var now) || now.VisibleLightsWithShadows.Exists(l => !kept.ContainsKey(l)) || kept.Count == 0;
        if (fresh)
        {
            clock.Restart();
            CollectFull(context, datas);
            kept.Clear();
            if (main is not null && datas.TryGetValue(main, out var found))
                foreach (var (light, map) in found.RenderLightsWithShadows)
                {
                    kept[light] = map;
                    TellCenters(map);
                }
        }
        foreach (var (view, data) in datas)
        {
            if (view != main && !Borrowers.Contains(view)) continue;
            data.RenderLightsWithShadows.Clear();
            foreach (var light in view == main ? data.VisibleLightsWithShadows : [.. data.VisibleLights])
                if (kept.TryGetValue(light, out var map)) data.RenderLightsWithShadows[light] = map;
        }
    }

    /// <summary>Размер карты теней Stride берёт от размера картинки. Маленькой картинке (FSR, маленькое окно) досталась бы грубая карта, и по полу пошла бы рябь.</summary>
    private void CollectFull(RenderContext context, Datas datas)
    {
        var size = main?.ViewSize ?? Vector2.One;
        float far = 0;
        if (main is not null)
        {
            using (context.PushRenderViewAndRestore(main)) context.VisibilityGroup.TryCollect(main);      // до этого Stride не знает, как далеко видно
            far = Seen(main);
            main.ViewSize = size * Math.Max(1 / Scale, LeastView / Math.Max(size.X, size.Y));
            Seen(main) = Math.Min(far, Distance);
        }
        inner.Collect(context, datas);
        if (main is not null) (main.ViewSize, Seen(main)) = (size, far);
    }

    /// <summary>
    /// Дальше этого, метров, солнце теней не бросает. Без границы карта теней делится на всё, что видно (в лесу — полкилометра):
    /// и дорого, и вблизи тени грубые. У края тень плавно исчезает (шейдер ShadowMapReceiverDirectional).
    /// </summary>
    public float Distance { get; set; } = float.MaxValue;

    /// <summary>До какого расстояния взгляду что-то видно: по нему Stride делит карту теней на каскады. Поле закрытое.</summary>
    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "MaximumDistance")]
    private static extern ref float Seen(RenderView view);

    private const float LeastView = 1000;

    /// <summary>Какую часть экрана рисует игра.</summary>
    public float Scale { get; set; } = 1;

    /// <summary>
    /// Наш шейдер ShadowMapReceiverDirectional выбирает каскад по месту в мире, а не по глубине: она у отражений своя. Для этого ему нужны середины каскадов на карте.
    /// Передаём их в DepthRange: он нужен Stride только для просвечивающей кожи, которой у нас нет.
    /// </summary>
    private static void TellCenters(LightShadowMapTexture map)
    {
        if (map.ShaderData is not { } data || map.Light is not LightDirectional) return;
        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        if (data.GetType().GetField("DepthRange", Any)?.GetValue(data) is not Vector2[] range || data.GetType().GetField("TextureCoords", Any)?.GetValue(data) is not Vector4[] coords)
            return;
        for (int i = 0; i < Math.Min(range.Length, coords.Length); i++)
            range[i] = new((coords[i].X + coords[i].Z) / 2, (coords[i].Y + coords[i].W) / 2);
    }

    /// <summary>Зовёт каждый, кто рисует; сама карта одна на кадр.</summary>
    /// <summary>Для профайлера: сколько кадров перерисовали карту теней и была ли она в последнем.</summary>
    public int Redrawn { get; set; }

    public bool LastRedrawn { get; private set; }

    public void Draw(RenderDrawContext drawContext)
    {
        LastRedrawn = fresh && main is not null;
        if (!fresh || drawn || main is null) return;
        drawn = true;
        Redrawn++;
        using (drawContext.RenderContext.PushRenderViewAndRestore(main)) inner.Draw(drawContext);
    }

    public void PrepareAtlasAsRenderTargets(CommandList commandList) => inner.PrepareAtlasAsRenderTargets(commandList);

    public void PrepareAtlasAsShaderResourceViews(CommandList commandList) => inner.PrepareAtlasAsShaderResourceViews(commandList);

    public void Flush(RenderDrawContext context) => inner.Flush(context);
}
