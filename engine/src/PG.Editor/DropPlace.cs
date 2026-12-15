using System.Numerics;

namespace PG.Editor;

/// <summary>Элемент, которому важно, КУДА бросили файл (холст интерфейса): место — в точках окна.</summary>
public interface IDropPlace
{
    /// <summary>files — полные пути. true — элемент взял.</summary>
    bool Drop(Vector2 at, IReadOnlyList<string> files);
}
