using System.Numerics;
using System.Text.Json;
using PG.Editor.Inspector;
using PG.UIElements;

namespace PG.Editor.Mixer;

/// <summary>
/// Окно «Микшер» на C#: полоска на каждую группу звука (<see cref="MixerStrip"/>) и «＋ Группа». Всё слышно сразу,
/// пока идёт игра: полоски уровня показывают, насколько громко сейчас.
/// <para>
/// Группы лежат в документе редактора: окно спрашивает их командой mixer_state, а правки просит командами mixer_… —
/// поэтому Ctrl+Z их отменяет.
/// </para>
/// </summary>
public sealed class MixerWindow : EditorWindow, IMixerEdits
{
    private readonly VisualElement row = new();
    private readonly TextField newName = new();
    private readonly List<MixerStrip> strips = [];
    private PopupMenu? menu;
    private string shape = "";

    public IReadOnlyList<MixerStrip> Strips => strips;

    /// <summary>Меню «＋», которое сейчас показано (или показывалось последним).</summary>
    public PopupMenu? Menu => menu;

    private static JsonElement Call(string name, Dictionary<string, object?>? with = null) => ExtensionHost.Current.Bridge.Call(name, with);

    public override void CreateGUI()
    {
        titleContent = "Mixer";
        EditorWords.Load(["mixer.new", "mixer.name", "mixer.effect", "mixer.mute", "mixer.solo", "mixer.zones", "mixer.remove"]);
        var root = rootVisualElement;
        root.AddToClassList("mx-window");
        row.AddToClassList("mx-row");
        var tail = new VisualElement();
        tail.AddToClassList("mx-tail");
        tail.Add(new Button(AskName) { text = EditorWords.Of("mixer.new") });
        newName.placeholder = EditorWords.Of("mixer.name");
        newName.style.display = DisplayStyle.None;
        newName.RegisterCallback<FocusOutEvent>(e =>
        {
            string name = newName.value.Trim();
            newName.style.display = DisplayStyle.None;
            if (!e.cancelled && name.Length > 0) Do("mixer_new", new() { ["name"] = name });
        });
        tail.Add(newName);
        var scroll = new ScrollView();
        scroll.AddToClassList("mx-scroll");
        var line = new Row();
        line.style.alignItems = Align.FlexStart;
        line.AddToClassList("mx-line");
        line.Add(row);
        line.Add(tail);
        scroll.Add(line);
        root.Add(scroll);
        Load();
    }

    public override void OnHierarchyChange() => Load();

    /// <summary>«＋ Группа»: поле имени появляется под кнопкой; Enter — добавить, Escape — передумать.</summary>
    private void AskName()
    {
        newName.SetValueWithoutNotify("");
        newName.style.display = DisplayStyle.Flex;
        newName.Focus();
    }

    /// <summary>Спросить группы и громкость сейчас. Полоски строятся заново, только если сменился их состав.</summary>
    private void Load()
    {
        try
        {
            var state = Call("mixer_state");
            string raw = state.GetRawText();
            if (raw != shape)
            {
                shape = raw;
                Show(MixGroup.Read(state));
            }
            var levels = Call("mixer_levels");
            foreach (var strip in strips)
                strip.ShowLevel(levels.TryGetProperty(strip.Name, out var loud) ? loud.GetDouble() : 0);
        }
        catch (EditorException)
        {
        }
    }

    private void Show(List<MixGroup> groups)
    {
        bool same = groups.Count == strips.Count && groups.Zip(strips).All(p => p.First.Shape == p.Second.Shape);
        if (same)
        {
            for (int i = 0; i < groups.Count; i++) strips[i].Show(groups[i]);
            return;
        }
        row.Clear();
        strips.Clear();
        foreach (var group in groups)
        {
            var strip = new MixerStrip(group, this);
            strips.Add(strip);
            row.Add(strip);
        }
    }

    // --- правки ---------------------------------------------------------------------------------------

    private void Do(string name, Dictionary<string, object?> with)
    {
        try
        {
            Call(name, with);
        }
        catch (EditorException)
        {
        }
        Load();
    }

    public void Change(string group, string field, object value, string merge = "") =>
        Do("mixer_change", new() { ["name"] = group, ["values"] = new Dictionary<string, object> { [field] = value }, ["merge"] = merge });

    public void Effect(string group, string effect, bool on) => Do("mixer_effect", new() { ["name"] = group, ["effect"] = effect, ["on"] = on });

    public void Remove(string group) => Do("mixer_remove", new() { ["name"] = group });

    public void ShowMenu(PopupMenu built, Vector2 at)
    {
        menu?.Close();
        menu = built;
        built.Show(rootVisualElement, at);
    }
}
