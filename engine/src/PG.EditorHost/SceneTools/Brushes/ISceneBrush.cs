using System.Numerics;
using PG.Core;

namespace PG.EditorHost.SceneTools.Brushes;

/// <summary>
/// Кисть окна «Сцена» на стороне движка: инструмент без ручек, который ведут по миру (земля, позже — лес и трава).
/// Новая кисть — класс с этим интерфейсом и строка в <see cref="SceneToolHost"/> (список brushes).
/// </summary>
public interface ISceneBrush
{
    /// <summary>Имя, как у инструмента редактора: terrain.</summary>
    string Name { get; }

    /// <summary>Настройки из scene_tool: кисть, радиус, сила…</summary>
    void Use(ComponentReader settings);

    /// <summary>Нажали в точке экрана at (Ctrl — additive). false — мимо (кисть ничего не взяла).</summary>
    bool Down(Vector2 at, SceneLens lens, bool additive);

    /// <summary>Мышь в at: провести кисть (запомнить, что поменялось).</summary>
    void Move(Vector2 at, SceneLens lens);

    /// <summary>Что поменялось с прошлого раза — редактор запишет одной отменой на мазок; null — ничего.</summary>
    Dictionary<string, object>? Take();
}
