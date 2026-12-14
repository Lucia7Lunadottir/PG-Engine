using System.Numerics;

namespace PG.Components;

/// <summary>
/// Компонент CameraPath в «Свойствах»: поля, их значения по умолчанию и когда они видны.
/// Движок читает этот компонент из сцены по именам полей (своей struct с [AddComponentMenu] у него пока нет).
/// </summary>
[AddComponentMenu("render")]
public struct CameraPath
{
    public bool Closed;
}
