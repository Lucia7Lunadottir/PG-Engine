using System.Numerics;

namespace PG.Components;

/// <summary>
/// Вода в коробке (её 17.12: «делай реальную воду»; 3D-частицы оказались слишком тяжёлыми — теперь мелкая вода на сетке):
/// вода течёт к низкому, обтекает предметы, плещется о стенки, срывается с уступов водопадом брызг; быстрая — белеет пеной.
/// Коробка — размером Size вокруг объекта; Fill — сколько налито вначале (у края −X — побежит волна); Source — струя у −X;
/// Outlet — у +X вода уходит. Повернуть объект — повернуть всё. Движок: engine/src/PG.Rendering/Fluid.
/// </summary>
[AddComponentMenu("render")]
public struct Fluid
{
    [Default(4f, 2f, 4f)]
    [Tooltip("размер коробки с водой, метры")]
    public Vector3 Size;

    [Default(0.1f)]
    [Min(0.03f)]
    [Max(1f)]
    [Tooltip("размер клетки воды, метры: меньше — мельче волны и дороже (вдвое меньше — вчетверо больше клеток)")]
    public float Spacing;

    [Default(0.3f)]
    [Min(0f)]
    [Max(1f)]
    [Tooltip("сколько налито вначале: доля высоты коробки, у края −X — волна побежит")]
    public float Fill;

    [Tooltip("источник: вода прибывает у края −X")]
    public bool Source;

    [Default(0.6f)]
    [Min(0.05f)]
    [Max(5f)]
    [Tooltip("ширина источника, метры")]
    public float SourceWidth;

    [Tooltip("у стороны +X вода уходит")]
    public bool Outlet;

    [Default("#2f8fc9")]
    public Color Color;

    [Default("#f4fbff")]
    [Tooltip("цвет пены: так белеет быстрая вода")]
    public Color Foam;

    [Default(4000f)]
    [Min(256f)]
    [Max(50000f)]
    [Tooltip("брызг одновременно, не больше: с уступов (водопад) и с быстрой воды")]
    public float MaxParticles;
}
