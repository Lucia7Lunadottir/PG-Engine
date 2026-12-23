using Stride.Core.Mathematics;
using Stride.Rendering;
using Stride.Rendering.Compositing;
using Stride.Rendering.Lights;
using Stride.Rendering.Shadows;
using Stride.Shaders;

namespace PG.Rendering.AreaLights;

/// <summary>
/// Прямоугольная лампа: окно, экран, световая панель. Светит вперёд (−Z), с одной стороны.
/// Наследник точечной лампы Stride: дальность, рамка и тень из середины (куб из шести сторон) берутся у неё готовые.
/// Как светит — шейдер LightRectGroup.
/// </summary>
public sealed class LightRect : LightPoint
{
    /// <summary>Ширина, метров (вдоль X лампы).</summary>
    public float Width { get; set; } = 1f;

    /// <summary>Высота, метров (вдоль Y лампы).</summary>
    public float Height { get; set; } = 1f;
}

/// <summary>Поля шейдера LightRectGroup сверх полей точечной лампы.</summary>
public static class LightRectGroupKeys
{
    public static readonly ValueParameterKey<Vector4> RectSides = ParameterKeys.NewValue<Vector4>(default, "LightRectGroup.RectSides");
    public static readonly ValueParameterKey<Vector4> RectUps = ParameterKeys.NewValue<Vector4>(default, "LightRectGroup.RectUps");
}

/// <summary>Рендерер прямоугольных ламп: выбирает их для каждого предмета по его рамке, как точечные без ячеек кадра.</summary>
public sealed class RectLightRenderer : LightGroupRendererShadow
{
    public override Type[] LightTypes { get; } = [typeof(LightRect)];

    public override LightShaderGroupDynamic CreateLightShaderGroup(RenderDrawContext context, ILightShadowMapShaderGroupData shadowGroup)
        => new RectShaderGroup(context.RenderContext, shadowGroup);

    /// <summary>
    /// Данные ламп для одного предмета. Порядок ламп тот же, что у теней (currentLights): лампа, которая до предмета
    /// не достаёт, не выбрасывается, а идёт с нулевым цветом — иначе тень взялась бы от соседней лампы.
    /// </summary>
    private sealed class RectShaderGroup(RenderContext context, ILightShadowMapShaderGroupData shadowGroup)
        : LightShaderGroupDynamic(context, shadowGroup)
    {
        private ValueParameterKey<int> countKey = null!;
        private ValueParameterKey<PointLightData> lampsKey = null!;
        private ValueParameterKey<Vector4> sidesKey = null!;
        private ValueParameterKey<Vector4> upsKey = null!;
        private PointLightData[] lamps = new PointLightData[8];
        private Vector4[] sides = new Vector4[8];
        private Vector4[] ups = new Vector4[8];
        private readonly object applyLock = new();

        public override void UpdateLayout(string compositionName)
        {
            base.UpdateLayout(compositionName);
            countKey = DirectLightGroupPerDrawKeys.LightCount.ComposeWith(compositionName);
            lampsKey = LightPointGroupKeys.Lights.ComposeWith(compositionName);
            sidesKey = LightRectGroupKeys.RectSides.ComposeWith(compositionName);
            upsKey = LightRectGroupKeys.RectUps.ComposeWith(compositionName);
        }

        protected override void UpdateLightCount()
        {
            base.UpdateLightCount();
            var mixin = new ShaderMixinSource();
            mixin.Mixins.Add(new ShaderClassSource("LightRectGroup", LightCurrentCount));
            ShadowGroup?.ApplyShader(mixin);
            ShaderSource = mixin;
        }

        public override int AddView(int viewIndex, RenderView renderView, int lightCount)
        {
            base.AddView(viewIndex, renderView, lightCount);
            return lightCount;
        }

        public override void ApplyDrawParameters(RenderDrawContext context, int viewIndex, ParameterCollection parameters, ref BoundingBoxExt boundingBox)
        {
            lock (applyLock)
            {
                currentLights.Clear();
                var range = lightRanges[viewIndex];
                for (int i = range.Start; i < range.End; ++i)
                    currentLights.Add(lights[i]);
                base.ApplyDrawParameters(context, viewIndex, parameters, ref boundingBox);

                int count = Math.Min(currentLights.Count, LightCurrentCount);
                Grow(count);
                var box = (BoundingBox)boundingBox;
                for (int i = 0; i < count; i++)
                    Fill(i, currentLights[i].Light, ref box);

                parameters.Set(countKey, count);
                if (count == 0) return;
                parameters.Set(lampsKey, count, ref lamps[0]);
                parameters.Set(sidesKey, count, ref sides[0]);
                parameters.Set(upsKey, count, ref ups[0]);
            }
        }

        private void Fill(int index, RenderLight light, ref BoundingBox box)
        {
            var rect = (LightRect)light.Type;
            float range = Math.Max(.001f, rect.Radius);
            bool reaches = light.BoundingBox.Intersects(ref box);
            lamps[index] = new PointLightData
            {
                PositionWS = light.Position,
                InvSquareRadius = 1f / (range * range),
                Color = reaches ? light.Color : default,
            };
            var right = Vector3.Normalize(light.WorldMatrix.Right);
            var up = Vector3.Normalize(light.WorldMatrix.Up);
            sides[index] = new Vector4(right * Math.Max(.01f, rect.Width) * .5f, 0);
            ups[index] = new Vector4(up * Math.Max(.01f, rect.Height) * .5f, 0);
        }

        private void Grow(int count)
        {
            if (lamps.Length >= count) return;
            Array.Resize(ref lamps, count);
            Array.Resize(ref sides, count);
            Array.Resize(ref ups, count);
        }
    }
}

public static class RectLights
{
    /// <summary>Научить освещение кадра прямоугольным лампам. До первого кадра: таблицу «тип лампы → рендерер» Stride строит один раз.</summary>
    public static void AddTo(GraphicsCompositor compositor)
    {
        foreach (var lighting in compositor.RenderFeatures.OfType<MeshRenderFeature>().SelectMany(feature => feature.RenderFeatures).OfType<ForwardLightingRenderFeature>())
            lighting.LightRenderers.Add(new RectLightRenderer());
    }
}
