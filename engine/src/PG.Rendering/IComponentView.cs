using PG.Core;
using Stride.Engine;

namespace PG.Rendering;

/// <summary>
/// Как компонент выглядит в мире. Новый вид = новый класс + строка в <see cref="SceneView"/>.
/// </summary>
public interface IComponentView
{
    /// <summary>Имя компонента в файле сцены.</summary>
    string Component { get; }

    /// <summary>Добавить объекту Stride то, что его рисует.</summary>
    void Show(Entity entity, ComponentReader values);
}
