using PG.UIElements;

namespace PG.Editor.Inspector;

/// <summary>
/// Карточка Trees: над полями — кнопка «Кисть», которая берёт кисть леса в «Сцене» (её 16.12: про кисть на вкладке
/// «Лес» у Terrain легко забыть). Размер и густота кисти — на той вкладке.
/// </summary>
public sealed class TreesCard : ICustomCard
{
    public string Component => "Trees";

    public bool Replaces(string field) => false;

    public VisualElement Top(SceneObject target)
    {
        EditorWords.Load(["terrain.brush", "trees.brush_tip"]);
        var brush = new Button(TerrainCard.UseTrees) { text = "🖌 " + EditorWords.Of("terrain.brush"), tooltip = EditorWords.Of("trees.brush_tip") };
        brush.AddToClassList("pg-terrain-brush");
        return brush;
    }
}
