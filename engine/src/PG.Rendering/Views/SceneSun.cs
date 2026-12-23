using Stride.Engine;
using Stride.Rendering;
using Stride.Rendering.Lights;

namespace PG.Rendering.Views;

/// <summary>Солнце сцены — самый сильный Directional Light. По нему считаются небо Atmosphere и облака.</summary>
public static class SceneSun
{
    public static RenderLight? Strongest(RenderContext context)
    {
        // в начале кадра сцена — «текущая»; в постобработке (облака) её уже нет — тогда через систему сцены
        var scene = SceneInstance.GetCurrent(context) ?? context.Services.GetService<SceneSystem>()?.SceneInstance;
        var lights = scene?.GetProcessor<LightProcessor>()?.Lights;
        RenderLight? strongest = null;
        if (lights is null)
            return null;
        foreach (var light in lights)
            if (light.Type is LightDirectional && (strongest is null || light.Intensity > strongest.Intensity))
                strongest = light;
        return strongest;
    }

    /// <summary>Куда смотреть, чтобы увидеть солнце; null — солнца нет.</summary>
    public static System.Numerics.Vector3? Way(RenderLight? light)
    {
        if (light is null)
            return null;
        var way = -light.Direction;
        return System.Numerics.Vector3.Normalize(new System.Numerics.Vector3(way.X, way.Y, way.Z));
    }
}
