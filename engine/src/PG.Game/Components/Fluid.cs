using System.Numerics;

namespace PG.Components;

/// <summary>
/// Настоящая вода в коробке (её 17.12: «делай реальную воду», образец — Niagara Fluids): сотни тысяч частиц на видеокарте,
/// несжимаемость по плотности (Position Based Fluids, как NVIDIA Flex). Вода падает, разбивается, плещется о стенки и
/// предметы; быстрая — белеет пеной. Коробка — размером Size вокруг объекта; Fill — сколько её налито вначале; Source —
/// водопад: струя сверху; Outlet — у стороны +X нет стенки, вода вытекает и снова льётся из источника.
/// Движок: engine/src/PG.Rendering/Fluid.
/// </summary>
[AddComponentMenu("render")]
public struct Fluid
{
    [Default(4f, 2f, 4f)]
    [Tooltip("размер коробки с водой, метры")]
    public Vector3 Size;

    [Default(0.08f)]
    [Min(0.03f)]
    [Max(0.5f)]
    [Tooltip("расстояние между частицами воды, метры: меньше — подробнее и дороже (частиц в кубе меньше на 8 при вдвое большем)")]
    public float Spacing;

    [Default(0.3f)]
    [Min(0f)]
    [Max(1f)]
    [Tooltip("сколько коробки налито вначале: доля высоты, налито с одного края — волна побежит")]
    public float Fill;

    [Tooltip("водопад: струя сверху у края -X")]
    public bool Source;

    [Default(0.6f)]
    [Min(0.05f)]
    [Max(5f)]
    [Tooltip("ширина струи водопада, метры")]
    public float SourceWidth;

    [Tooltip("у стороны +X нет стенки: вода вытекает (и льётся снова из источника)")]
    public bool Outlet;

    [Default("#2f8fc9")]
    public Color Color;

    [Default("#f4fbff")]
    [Tooltip("цвет пены: так белеет быстрая вода")]
    public Color Foam;

    [Default(60000f)]
    [Min(1000f)]
    [Max(400000f)]
    [Tooltip("больше частиц не будет, сколько бы ни лилось")]
    public float MaxParticles;
}
