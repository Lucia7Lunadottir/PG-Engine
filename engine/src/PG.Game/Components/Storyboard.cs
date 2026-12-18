using System.Numerics;

namespace PG.Components;

/// <summary>
/// Раскадровка: картинка поверх кадра виртуальной камеры, пока камера живая. При переходе между камерами картинка
/// тает вместе со своей камерой. Так ролик собирают из рисунков раньше, чем готова сцена, и сверяют кадр с рисунком.
/// </summary>
[AddComponentMenu("cameras")]
[RequireComponent("VirtualCamera")]
public struct Storyboard
{
    [Default(true)]
    public bool ShowImage;

    public TextureLink Image;

    /// <summary>Как картинка ложится на экран: Fit — целиком, Fill — на весь экран с обрезкой, Stretch — растянуть.</summary>
    [Choice("Fit", "Fill", "Stretch")]
    public string Aspect;

    [Default(1f)]
    [Min(0f)]
    [Max(1f)]
    public float Alpha;

    /// <summary>Размер от вписанного: 1 — как легло по Aspect.</summary>
    [Default(1f)]
    [Min(0.05f)]
    [Max(10f)]
    public float Scale;

    /// <summary>Сдвиг середины картинки: доли полуэкрана, (1, 0) — середина у правого края.</summary>
    public Vector2 Center;

    /// <summary>Поворот, градусы по часовой.</summary>
    public float Rotation;

    /// <summary>Чёрный экран вместо кадра камеры: видно только картинку.</summary>
    public bool MuteCamera;

    /// <summary>Шторка: картинка только левее этой линии; −1 — нигде, 0 — на левой половине, 1 — везде.</summary>
    [Default(1f)]
    [Min(-1f)]
    [Max(1f)]
    public float SplitView;
}
