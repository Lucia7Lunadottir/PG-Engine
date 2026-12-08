using PG.Core;
using Stride.Engine;
using Stride.Rendering.Lights;

namespace PG.Rendering.Views;

/// <summary>
/// Тени всех источников лежат в одной карте 4096×4096. Если место кончилось, Stride 4.4.3 падает, поэтому
/// солнце берёт четверть карты (см. <see cref="LightView"/>), а тени бывают только у первых ламп.
/// </summary>
public sealed class LampShadowLimit(Scene scene) : IWorldView
{
    public const int Lamps = 12;       // ещё 4 — лампы внутри светящихся предметов (GlowLamps)

    public string Component => "Light";

    public void Show(ComponentReader? values)
    {
        int count = 0;
        foreach (var entity in scene.Entities) Visit(entity, ref count);
    }

    private static void Visit(Entity entity, ref int count)
    {
        if (entity.Get<LightComponent>()?.Type is IDirectLight { Shadow.Enabled: true } light and (LightPoint or LightSpot) && ++count > Lamps)
            light.Shadow.Enabled = false;
        foreach (var child in entity.GetChildren()) Visit(child, ref count);
    }
}
