using Stride.Rendering;
using Stride.Rendering.Compositing;
using Stride.Rendering.Lights;

namespace PG.Rendering.Lights2D;

/// <summary>
/// Лампа света 2D. Обычные лампы Stride раскладывает по ячейкам кадра, считая камеру перспективной; у камеры 2D
/// (ортогональной) лампа с небольшой дальностью попадала не в те ячейки и не светила вовсе (19.12). Свои типы ламп
/// отдаются рендерерам Stride без ячеек: те выбирают лампы для каждого предмета по его рамке — с любой камерой верно.
/// </summary>
public sealed class FlatLightPoint : LightPoint;

/// <summary>Фонарик света 2D — см. <see cref="FlatLightPoint"/>.</summary>
public sealed class FlatLightSpot : LightSpot;

/// <summary>Лампы света 2D без ячеек кадра.</summary>
public sealed class FlatPointRenderer : LightPointGroupRenderer
{
    public override Type[] LightTypes { get; } = [typeof(FlatLightPoint)];
}

/// <summary>Фонарики света 2D без ячеек кадра.</summary>
public sealed class FlatSpotRenderer : LightSpotGroupRenderer
{
    public override Type[] LightTypes { get; } = [typeof(FlatLightSpot)];
}

public static class FlatLights
{
    /// <summary>Научить освещение кадра лампам света 2D. До первого кадра: таблицу «тип лампы → рендерер» Stride строит один раз.</summary>
    public static void AddTo(GraphicsCompositor compositor)
    {
        foreach (var lighting in compositor.RenderFeatures.OfType<MeshRenderFeature>().SelectMany(feature => feature.RenderFeatures).OfType<ForwardLightingRenderFeature>())
        {
            lighting.LightRenderers.Add(new FlatPointRenderer());
            lighting.LightRenderers.Add(new FlatSpotRenderer());
        }
    }
}
