using PG.Core;

namespace PG.Rendering;

/// <summary>То, что в мире одно на всех: туман, постобработка. Берётся с первого включённого объекта.</summary>
public interface IWorldView
{
    string Component { get; }

    /// <summary>values — null, если такого компонента в сцене нет.</summary>
    void Show(ComponentReader? values);
}
