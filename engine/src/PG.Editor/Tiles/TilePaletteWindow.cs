using System.Text.Json;
using PG.Editor.Inspector;
using PG.UIElements;

namespace PG.Editor.Tiles;

/// <summary>
/// «Палитра плиток» на C#: лист плиток поля, порезанный на клетки так же, как лежит в картинке. Щёлкнула клетку —
/// инструмент «Плитки» рисует ею (tiles_pick). Окно открывается само, когда берут инструмент «Плитки».
/// Что показать, решает редактор (tiles_state, app/tile_palette.py): поле — выделенное, а если не выделено — первое в сцене.
/// </summary>
public sealed class TilePaletteWindow : EditorWindow
{
    private readonly Label title = new();
    private readonly Label hint = new();
    private readonly VisualElement grid = new();
    private readonly List<Button> cells = [];
    private TilePaletteState state = TilePaletteState.Empty;
    private string shape = "";

    public TilePaletteState State => state;

    /// <summary>Клетки палитры по номерам плиток.</summary>
    public IReadOnlyList<Button> Cells => cells;

    private static JsonElement Call(string name, Dictionary<string, object?>? with = null) => ExtensionHost.Current.Bridge.Call(name, with);

    public override void CreateGUI()
    {
        titleContent = "Tile Palette";
        EditorWords.Load(["tiles.palette_hint", "tiles.palette_no_tilemap", "tiles.palette_no_sheet"]);
        var root = rootVisualElement;
        root.AddToClassList("tp-window");
        title.AddToClassList("tp-title");
        hint.AddToClassList("tp-hint");
        grid.AddToClassList("tp-grid");
        var scroll = new ScrollView();
        scroll.AddToClassList("tp-scroll");
        scroll.Add(grid);
        root.Add(title);
        root.Add(hint);
        root.Add(scroll);
        Load();
    }

    public override void OnHierarchyChange() => Load();

    public override void OnSelectionChange() => Load();

    /// <summary>Щёлкнули клетку: ею рисовать.</summary>
    public void Pick(int tile)
    {
        try
        {
            Call("tiles_pick", new() { ["tile"] = tile });
        }
        catch (EditorException)
        {
            return;
        }
        Load();
    }

    private void Load()
    {
        JsonElement answer;
        try
        {
            answer = Call("tiles_state");
        }
        catch (EditorException)
        {
            return;
        }
        string raw = answer.GetRawText();
        if (raw == shape) return;
        shape = raw;
        state = TilePaletteState.Read(answer);
        Show();
    }

    private void Show()
    {
        title.text = state.Tilemap;
        hint.text = EditorWords.Of(state.Hint.Length > 0 ? state.Hint : "tiles.palette_hint");
        grid.Clear();
        cells.Clear();
        for (int row = 0; row * state.Columns < state.Tiles.Count; row++)
        {
            var line = new VisualElement();
            line.AddToClassList("tp-row");
            for (int column = 0; column < state.Columns && row * state.Columns + column < state.Tiles.Count; column++)
                line.Add(Cell(row * state.Columns + column));
            grid.Add(line);
        }
    }

    private Button Cell(int tile)
    {
        var cell = new Button(() => Pick(tile)) { tooltip = tile.ToString() };
        cell.AddToClassList("tp-cell");
        if (tile == state.Tile) cell.AddToClassList("tp-on");
        cell.Add(new Image { source = state.Tiles[tile] });
        cells.Add(cell);
        return cell;
    }
}
