using System.Numerics;

namespace PG.Components;

/// <summary>
/// Компонент BlendShapes в «Свойствах»: поля, их значения по умолчанию и когда они видны.
/// Движок читает этот компонент из сцены по именам полей (своей struct с [AddComponentMenu] у него пока нет).
/// </summary>
[AddComponentMenu("hero")]
public struct BlendShapes
{
    [Kind("shapes")]
    public Dictionary<string, string> Weights;
}
