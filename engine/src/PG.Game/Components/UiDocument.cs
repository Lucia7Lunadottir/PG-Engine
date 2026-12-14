using System.Numerics;

namespace PG.Components;

/// <summary>
/// Компонент UiDocument в «Свойствах»: поля, их значения по умолчанию и когда они видны.
/// Движок читает этот компонент из сцены по именам полей (своей struct с [AddComponentMenu] у него пока нет).
/// </summary>
[AddComponentMenu("interface")]
public struct UiDocument
{
    public UiPageLink Page;

    public int Order;
}
