using System.Text.Json;
using PG.Editor.Inspector;
using PG.UIElements;

namespace PG.Editor.Sprites;

/// <summary>
/// «Редактор спрайтов» на C# (её 19.12: «можно делить на спрайты»): картинку режут сеткой (столбцы × строки или клетка
/// в пикселях) или по прозрачности; спрайту дают имя и опору и кладут его в сцену. Открывается кнопкой под превью
/// картинки в «Свойствах». Нарезка — в настройках картинки (app/sprite_editor.py), Ctrl+Z её отменяет.
/// </summary>
public sealed class SpriteEditorWindow : EditorWindow
{
    private readonly SpriteStage stage = new();
    private readonly Label title = new();
    private readonly Label hint = new();
    private readonly IntegerField columns = new(EditorWords.Of("sprites.columns")) { value = 4 };
    private readonly IntegerField rows = new(EditorWords.Of("sprites.rows")) { value = 1 };
    private readonly IntegerField cellWidth = new(EditorWords.Of("sprites.cell_width")) { value = 32 };
    private readonly IntegerField cellHeight = new(EditorWords.Of("sprites.cell_height")) { value = 32 };
    private readonly TextField name = new(EditorWords.Of("sprites.name"));
    private readonly DropdownField pivot = new(EditorWords.Of("sprites.pivot"), [], -1);
    private readonly VisualElement chosenPart = new();
    private readonly Label count = new();
    private SpriteEditorState state = SpriteEditorState.Empty;
    private string shape = "";

    public SpriteEditorState State => state;

    /// <summary>Выделенный спрайт: его имя, опора и «В сцену» справа.</summary>
    public string Chosen { get; private set; } = "";

    public SpriteStage Stage => stage;

    private static JsonElement Call(string command, Dictionary<string, object?>? with = null) => ExtensionHost.Current.Bridge.Call(command, with);

    public override void CreateGUI()
    {
        titleContent = "Sprite Editor";
        EditorWords.Load(["sprites.columns", "sprites.rows", "sprites.cell_width", "sprites.cell_height", "sprites.name", "sprites.pivot",
            "sprites.by_grid", "sprites.by_cell", "sprites.by_transparency", "sprites.clear", "sprites.rename", "sprites.create",
            "sprites.hint", "sprites.no_picture", "sprites.count"]);
        foreach (var (field, key) in new[] { (columns, "sprites.columns"), (rows, "sprites.rows"), (cellWidth, "sprites.cell_width"), (cellHeight, "sprites.cell_height") })
            field.label = EditorWords.Of(key);
        name.label = EditorWords.Of("sprites.name");
        pivot.label = EditorWords.Of("sprites.pivot");
        rootVisualElement.AddToClassList("se-window");
        var scroll = new ScrollView();
        scroll.AddToClassList("se-left");
        scroll.Add(stage);
        stage.Picked += Choose;
        rootVisualElement.Add(scroll);
        rootVisualElement.Add(Side());
        Load();
    }

    private VisualElement Side()
    {
        var side = new VisualElement();
        side.AddToClassList("se-side");
        title.AddToClassList("se-title");
        hint.AddToClassList("se-hint");
        side.Add(title);
        side.Add(hint);
        side.Add(columns);
        side.Add(rows);
        side.Add(Action("sprites.by_grid", () => Slice("sprites_slice_grid", new() { ["columns"] = columns.value, ["rows"] = rows.value })));
        side.Add(cellWidth);
        side.Add(cellHeight);
        side.Add(Action("sprites.by_cell", () => Slice("sprites_slice_cell_size", new() { ["width"] = cellWidth.value, ["height"] = cellHeight.value })));
        side.Add(Action("sprites.by_transparency", () => Slice("sprites_slice_by_transparency", null)));
        side.Add(Action("sprites.clear", () => Slice("sprites_clear", null)));
        count.AddToClassList("se-hint");
        side.Add(count);
        chosenPart.AddToClassList("se-chosen-part");
        chosenPart.Add(name);
        chosenPart.Add(Action("sprites.rename", Rename));
        pivot.RegisterValueChangedCallback(change =>
        {
            if (Chosen.Length > 0 && change.newValue.Length > 0) Do("sprites_pivot", new() { ["name"] = Chosen, ["pivot"] = change.newValue });
        });
        chosenPart.Add(pivot);
        chosenPart.Add(Action("sprites.create", () => Do("sprites_create", new() { ["name"] = Chosen })));
        side.Add(chosenPart);
        return side;
    }

    private static Button Action(string key, Action act)
    {
        var button = new Button(act) { text = EditorWords.Of(key) };
        button.AddToClassList("se-action");
        return button;
    }

    public override void OnHierarchyChange() => Load();

    public override void OnSelectionChange() => Load();

    /// <summary>Щёлкнули рамку спрайта: он выделен.</summary>
    public void Choose(string sprite)
    {
        Chosen = sprite;
        Show();
    }

    /// <summary>Нарезать заново: выделение снимается — старых спрайтов больше нет.</summary>
    public void Slice(string command, Dictionary<string, object?>? with)
    {
        Chosen = "";
        Do(command, with);
    }

    private void Rename()
    {
        string wanted = name.value.Trim();
        if (Chosen.Length == 0 || wanted.Length == 0 || wanted == Chosen) return;
        if (Do("sprites_rename", new() { ["name"] = Chosen, ["new_name"] = wanted }) is { ValueKind: JsonValueKind.True })
        {
            Chosen = wanted;
            Load();
        }
    }

    private JsonElement? Do(string command, Dictionary<string, object?>? with)
    {
        JsonElement answer;
        try
        {
            answer = Call(command, with);
        }
        catch (EditorException)
        {
            return null;
        }
        Load();
        return answer;
    }

    private void Load()
    {
        JsonElement answer;
        try
        {
            answer = Call("sprites_state");
        }
        catch (EditorException)
        {
            return;
        }
        string raw = answer.GetRawText();
        if (raw == shape) return;
        shape = raw;
        state = SpriteEditorState.Read(answer);
        if (state.Find(Chosen) is null) Chosen = "";
        Show();
    }

    private void Show()
    {
        title.text = state.Picture;
        hint.text = EditorWords.Of(state.Picture.Length == 0 ? "sprites.no_picture" : "sprites.hint");
        count.text = EditorWords.Of("sprites.count", state.Sprites.Count);
        stage.Show(state, Chosen);
        var chosen = state.Find(Chosen);
        chosenPart.style.display = chosen is null ? DisplayStyle.None : DisplayStyle.Flex;
        if (chosen is null) return;
        name.SetValueWithoutNotify(chosen.Name);
        pivot.choices = [.. state.Pivots];
        pivot.SetValueWithoutNotify(SpriteEditorState.PivotName(chosen.Pivot));
    }
}
