using PG.Core;
using Stride.Core;
using Stride.Engine;
using Matrix4x4 = System.Numerics.Matrix4x4;
using Vector3 = System.Numerics.Vector3;
using Vector4 = Stride.Core.Mathematics.Vector4;

namespace PG.Rendering.Views;

/// <summary>Отметка на объекте: у него зона света или темноты.</summary>
public sealed class LightZoneMark : ActivableEntityComponent
{
    [DataMemberIgnore] internal ComponentReader Values { get; set; }
}

/// <summary>
/// Компонент LightZone (её идея 07.12, LIGHTING.md «Зоны»): коробка, внутри которой свет прибавляется (Light) или гаснет
/// (Darkness) — без лучей и карт теней. Перед кадром до <see cref="ProbeLight.MostZones"/> зон уходят строками в общий буфер
/// света (<see cref="ProbeLight.ShowZones"/>), применяет их шейдер каждой точки (MaterialSurfacePixelStageCompositor).
/// Пересекаются — главнее больший Priority: его зона ложится последней. Зон больше, чем влезает, — берутся главные.
/// </summary>
public sealed class LightZoneView(ProbeLight probes) : IComponentView
{
    private readonly List<LightZoneMark> live = [];
    private readonly List<(int Priority, Vector4[] Rows)> zones = [];

    public string Component => "LightZone";

    public void Show(Entity entity, ComponentReader values)
    {
        entity.Add(new LightZoneMark { Values = values });
        live.Add(entity.Get<LightZoneMark>());
    }

    /// <summary>Перед кадром: собрать зоны и отдать буферу (он пишет видеокарте, только если что-то поменялось).</summary>
    public void Update()
    {
        zones.Clear();
        for (int i = live.Count - 1; i >= 0; i--)
        {
            var mark = live[i];
            if (mark.Entity is not { } entity)
            {
                live.RemoveAt(i);
                continue;
            }
            if (!mark.Enabled || !entity.InScene()) continue;
            entity.Transform.UpdateWorldMatrix();
            zones.Add(((int)mark.Values.Float("Priority", 0), Rows(entity, mark.Values)));
        }
        var chosen = zones.OrderByDescending(zone => zone.Priority).Take(ProbeLight.MostZones).OrderBy(zone => zone.Priority);
        probes.ShowZones([.. chosen.SelectMany(zone => zone.Rows)]);
    }

    /// <summary>
    /// Строки одной зоны (ProbeLight.RowsPerZone): три столбца обратной матрицы коробки (точка мира → куб −0,5…0,5),
    /// размер в метрах и мягкость края, цвет и вид (1 — свет, 2 — темнота), сила.
    /// </summary>
    private static Vector4[] Rows(Entity entity, ComponentReader values)
    {
        var size = Vector3.Max(values.Vector("Size", new Vector3(10, 4, 10)), new Vector3(.01f));
        var box = Matrix4x4.CreateScale(size) * entity.Transform.WorldMatrix.ToNumerics();
        Matrix4x4.Invert(box, out var inverse);
        var scale = entity.Transform.WorldMatrix.ScaleVector;
        var metres = size * new Vector3(Math.Abs(scale.X), Math.Abs(scale.Y), Math.Abs(scale.Z));
        var srgb = values.Color("Color", new Vector3(1, .82f, .48f));
        var linear = new Stride.Core.Mathematics.Color3(srgb.X, srgb.Y, srgb.Z).ToLinear();
        float intensity = Math.Max(0, values.Float("Intensity", 1));
        bool dark = values.Text("Mode", "Light") == "Darkness";
        return
        [
            new(inverse.M11, inverse.M21, inverse.M31, inverse.M41),
            new(inverse.M12, inverse.M22, inverse.M32, inverse.M42),
            new(inverse.M13, inverse.M23, inverse.M33, inverse.M43),
            new(metres.X, metres.Y, metres.Z, Math.Max(0, values.Float("EdgeBlend", 1))),
            new(linear.R, linear.G, linear.B, dark ? 2 : 1),
            new(intensity, 0, 0, 0),
        ];
    }
}
