using System.Numerics;

namespace PG.Components;

/// <summary>
/// Кость 2D (её 19.12: «знаю, есть 2д кости и скиннинг»): объект-потомок спрайта со SpriteSkin. Двигаешь и вращаешь
/// кость — анимацией, Timeline или кодом — и картинка гнётся за ней. Кости рисуют мышью в окне «Кости спрайта».
/// </summary>
[AddComponentMenu("2d")]
public struct Bone2D
{
    /// <summary>Длина кости по её оси X, в метрах: от неё зависит, какие места картинки кость ведёт.</summary>
    [Default(1f)]
    [Min(.01f)]
    public float Length;

    /// <summary>Где кость была, когда её привязали к картинке: в координатах спрайта со SpriteSkin. Пишет окно «Кости спрайта».</summary>
    [HideInInspector]
    public Vector2 RestPosition;

    /// <summary>Поворот кости при привязке, в градусах (вокруг Z, в координатах спрайта).</summary>
    [HideInInspector]
    public float RestAngle;
}
