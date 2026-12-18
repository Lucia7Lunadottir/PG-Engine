using System.Text.Json;
using PG.Editor.Inspector;
using PG.UIElements;

namespace PG.Editor.Bones;

/// <summary>
/// «Кости спрайта» на C# (её 19.12: «знаю, есть 2д кости и скиннинг»): кости Bone2D рисуют мышью прямо по картинке
/// спрайта со SpriteSkin, цепочкой — каждая следующая растёт от выбранной. Открывается кнопкой «Кости спрайта…» в
/// SpriteSkin. Правки сцены — в app/sprite_bones.py, каждая отменяется Ctrl+Z; гнёт картинку движок (Skin2D/SpriteSkins.cs).
/// </summary>
public sealed class SpriteBonesWindow : EditorWindow
{
    private readonly BonesStage stage = new();
    private readonly Label title = new();
    private readonly Label hint = new();
    private readonly Label count = new();
    private readonly VisualElement list = new();
    private readonly VisualElement actions = new();
    private SpriteBonesState state = SpriteBonesState.Empty;
    private string shape = "";

    public SpriteBonesState State => state;

    public BonesStage Stage => stage;

    private static JsonElement Call(string command, Dictionary<string, object?>? with = null) => ExtensionHost.Current.Bridge.Call(command, with);

    public override void CreateGUI()
    {
        titleContent = "Sprite Bones";
        EditorWords.Load(["bones.hint", "bones.no_sprite", "bones.list", "bones.from_sprite", "bones.delete", "bones.rebind", "bones.rebind_tip",
            "bones.reset", "bones.count"]);
        rootVisualElement.AddToClassList("se-window");
        var scroll = new ScrollView();
        scroll.AddToClassList("se-left");
        scroll.Add(stage);
        stage.Drawn += (start, end) => Do("bones_add", new() { ["start"] = new[] { start.X, start.Y }, ["end"] = new[] { end.X, end.Y } });
        stage.Clicked += () => Do("bones_choose", new() { ["id"] = "" });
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
        count.AddToClassList("se-hint");
        side.Add(title);
        side.Add(hint);
        actions.Add(Action("bones.delete", () => Do("bones_delete", null)));
        var rebind = Action("bones.rebind", () => Do("bones_rebind", null));
        rebind.tooltip = EditorWords.Of("bones.rebind_tip");
        actions.Add(rebind);
        actions.Add(Action("bones.reset", () => Do("bones_reset", null)));
        actions.AddToClassList("bn-actions");
        side.Add(actions);
        side.Add(count);
        list.AddToClassList("bn-list");
        side.Add(list);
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

    private void Do(string command, Dictionary<string, object?>? with)
    {
        try
        {
            Call(command, with);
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
            answer = Call("bones_state");
        }
        catch (EditorException)
        {
            return;
        }
        string raw = answer.GetRawText();
        if (raw == shape) return;
        shape = raw;
        state = SpriteBonesState.Read(answer);
        Show();
    }

    private void Show()
    {
        bool shown = state.Sprite.Length > 0;
        title.text = state.Name;
        hint.text = EditorWords.Of(shown ? "bones.hint" : "bones.no_sprite");
        count.text = EditorWords.Of("bones.count", state.Bones.Count);
        actions.style.display = shown && state.Bones.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        stage.Show(state);
        list.Clear();
        if (!shown) return;
        list.Add(Row("", EditorWords.Of("bones.from_sprite")));
        foreach (var bone in state.Bones) list.Add(Row(bone.Id, bone.Name));
    }

    private Button Row(string id, string text)
    {
        var row = new Button(() => Do("bones_choose", new() { ["id"] = id })) { text = text };
        row.AddToClassList("bn-row");
        if (id == state.Chosen) row.AddToClassList("bn-chosen-row");
        return row;
    }
}
