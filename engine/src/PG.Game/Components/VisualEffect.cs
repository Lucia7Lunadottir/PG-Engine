using System.Numerics;

namespace PG.Components;

/// <summary>
/// Компонент VisualEffect в «Свойствах»: поля, их значения по умолчанию и когда они видны.
/// Движок читает этот компонент из сцены по именам полей (своей struct с [AddComponentMenu] у него пока нет).
/// </summary>
[AddComponentMenu]
public struct VisualEffect
{
    [Asset("pgvfx")]
    public string Graph;

    [Default(true)]
    public bool PlayOnAwake;

    [Kind("hidden")]
    public Dictionary<string, string> Values;
}
