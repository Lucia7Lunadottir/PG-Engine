using System.Numerics;

namespace PG.Components;

/// <summary>
/// Компонент Director в «Свойствах»: поля, их значения по умолчанию и когда они видны.
/// Движок читает этот компонент из сцены по именам полей (своей struct с [AddComponentMenu] у него пока нет).
/// </summary>
[AddComponentMenu("timeline")]
public struct Director
{
    public TimelineLink Timeline;

    [Default(true)]
    public bool PlayOnAwake;

    /// <summary>
    /// Что в конце: None — доиграл и отпустил (объекты остаются, где оказались, и снова слушаются игры), Hold — держит
    /// последний кадр, пока не остановят, Loop — по кругу. None — по умолчанию (её 14.12: Hold не давал персонажу двигаться).
    /// </summary>
    [Choice("None", "Hold", "Loop")]
    [Default("None")]
    public string Wrap;

    [Default(1f)]
    [Min(-10f)]
    [Max(10f)]
    public float Speed;
}
