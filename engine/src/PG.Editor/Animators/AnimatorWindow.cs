using System.Numerics;
using System.Text.Json;
using PG.Editor.Inspector;
using PG.UIElements;

namespace PG.Editor.Animators;

/// <summary>
/// Окно «Аниматор» на C#: контроллер анимаций, как Animator в Unity. Сверху — выбор контроллера и «Новый контроллер»;
/// слева слои и параметры (<see cref="AnimatorLists"/>), посередине поле состояний (<see cref="StateField"/>) с путём
/// до открытой группы, справа свойства выбранного (<see cref="AnimatorSide"/>).
/// <para>
/// Контроллер — граф «Аниматор» на общем API графов (её 20.12: «разные окна, но внутри общее API»): поле правится
/// общими командами графов (graph_move, graph_select, graph_enter, graph_layer, graph_group, graph_add, graph_delete
/// с section="animator"), а своими animator_… — только то, чего у других графов нет (стрелка по двум плашкам, начальное
/// состояние, свойства справа, параметры, слои, маска). Окно ничего не хранит: что показать — animator_state, что играет
/// сейчас — animator_live; правки записывает редактор в документ, поэтому Ctrl+Z их отменяет.
/// </para>
/// </summary>
public sealed class AnimatorWindow : EditorWindow, IAnimatorEdits
{
    private const string None = "—";

    /// <summary>Раздел документа с графом «Аниматор»: так его зовут общие команды графов.</summary>
    private const string Section = "animator";

    private readonly StateField states = new();
    private readonly MaskPanel mask = new();
    private readonly VisualElement path = new Row();
    private readonly Label note = new();
    private DropdownField chooser = null!;
    private AnimatorLists lists = null!;
    private AnimatorSide side = null!;
    private AnimatorState state = AnimatorState.Empty;
    private PopupMenu? menu;
    private string liveShape = "";
    private string pathShape = "";
    private (long Version, IReadOnlyList<(string, string)> List) clips = (-2, []);

    public StateField States => states;
    public AnimatorLists Lists => lists;
    public AnimatorSide Side => side;
    public MaskPanel Mask => mask;

    /// <summary>Меню, которое сейчас показано (или показывалось последним).</summary>
    public PopupMenu? Menu => menu;

    public override void CreateGUI()
    {
        titleContent = "Animator";
        EditorWords.Load(AnimatorWords.All);
        lists = new AnimatorLists(this);
        side = new AnimatorSide(this);
        var root = rootVisualElement;
        root.AddToClassList("sm-window");
        root.Add(Bar());
        var middle = new VisualElement();
        middle.AddToClassList("sm-middle");
        path.AddToClassList("sm-path");
        middle.Add(path);
        middle.Add(states);
        var body = new VisualElement();                 // не Row: тот ставит детей по середине высоты, а колонки нужны во всю высоту
        body.AddToClassList("sm-body");
        body.Add(lists);
        body.Add(middle);
        body.Add(side);
        root.Add(body);
        root.Add(mask);
        Listen();
        Load();
    }

    private VisualElement Bar()
    {
        var bar = new Row();
        bar.AddToClassList("sm-bar");
        chooser = new DropdownField(null, [None], 0);
        chooser.AddToClassList("sm-chooser");
        chooser.RegisterValueChangedCallback(e => Tell("animator_open", new() { ["key"] = e.newValue == None ? "" : e.newValue }));
        note.AddToClassList("gr-hint");
        note.text = EditorWords.Of("animator.empty");
        bar.Add(chooser);
        bar.Add(new Button(() => Tell("animator_new", [])) { text = EditorWords.Of("animator.new") });
        bar.Add(note);
        return bar;
    }

    private void Listen()
    {
        states.Picked += TellPicked;
        states.Moved += places => Graph("graph_move", new() { ["places"] = places.ToDictionary(p => p.Key, p => new[] { p.Value.X, p.Value.Y }) });
        states.Connected += Connect;
        states.Entered += Enter;
        states.MenuWanted += ShowFieldMenu;
        states.RemoveWanted += RemoveChosen;
        lists.LayerChosen += layer => Graph("graph_layer", new() { ["do"] = "open", ["id"] = layer });
        lists.MaskWanted += AskMask;
    }

    public override void OnHierarchyChange() => Load();

    // --- разговор с редактором ------------------------------------------------------------------------

    private static JsonElement Call(string name, Dictionary<string, object?> with) => ExtensionHost.Current.Bridge.Call(name, with);

    /// <summary>Сказать редактору и показать, что получилось. Отказ (контроллер не открыт) — окно остаётся как было.</summary>
    private void Tell(string name, Dictionary<string, object?> with)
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

    public void Do(string command, Dictionary<string, object?> with) => Tell(command, with);

    /// <summary>Общая команда графов (app/remote_graphs.py): поле «Аниматора» правится так же, как любой граф.</summary>
    private void Graph(string command, Dictionary<string, object?> with)
    {
        with["section"] = Section;
        Tell(command, with);
    }

    /// <summary>Открыть группу; "up" — уровень выше, "" — сам слой.</summary>
    private void Enter(string group) => Graph("graph_enter", new() { ["group"] = group });

    public void ShowMenu(PopupMenu built, Vector2 at)
    {
        menu?.Close();
        menu = built;
        built.Show(rootVisualElement, at);
    }

    /// <summary>Клипы проекта: спрашиваются раз на каждую версию контроллера — и только когда справа открыто состояние.</summary>
    public IReadOnlyList<(string Value, string Title)> Clips()
    {
        if (clips.Version == state.Version) return clips.List;
        try
        {
            var listed = Call("animator_clips", []);
            clips = (state.Version, [.. listed.EnumerateArray().Select(c => (c[0].GetString() ?? "", c[1].GetString() ?? ""))]);
        }
        catch (EditorException)
        {
            clips = (state.Version, [("", "")]);
        }
        return clips.List;
    }

    /// <summary>Перечитать: сначала «что играет» (это дёшево и приходит часто), а всё окно — только если контроллер поменялся.</summary>
    private void Load()
    {
        JsonElement answer;
        try
        {
            answer = Call("animator_live", []);
            var live = AnimatorLive.Read(answer);
            if (live.Version != state.Version) Show(AnimatorState.Read(Call("animator_state", [])));
            string shape = answer.GetRawText();
            if (shape == liveShape) return;
            liveShape = shape;
            states.ShowLive(live);
            lists.ShowValues(live.On ? live.Values : [.. state.Parameters.Select(p => p.Default)]);
        }
        catch (EditorException)
        {
        }
    }

    private void Show(AnimatorState shown)
    {
        state = shown;
        var keys = shown.Files.Select(f => f.Key).Prepend(None).ToList();
        chooser.choices = keys;
        chooser.formatListItemCallback = key => shown.Files.FirstOrDefault(f => f.Key == key).Name ?? key;
        chooser.SetValueWithoutNotify(keys.Contains(shown.Key) ? shown.Key : None);
        note.style.display = shown.Open ? DisplayStyle.None : DisplayStyle.Flex;
        ShowPath();
        lists.Show(shown);
        states.Show(shown);
        side.Show(shown);
    }

    /// <summary>Где мы: «Base Layer › Air › Fall». Щелчок по слову открывает эту группу.</summary>
    private void ShowPath()
    {
        string shape = string.Join('|', state.Path.Select(p => $"{p.Key}:{p.Name}"));
        if (shape == pathShape) return;
        pathShape = shape;
        path.Clear();
        for (int n = 0; n < state.Path.Count; n++)
        {
            var (key, name) = state.Path[n];
            var step = new Button(() => Enter(key)) { text = (n > 0 ? "› " : "") + name };
            step.AddToClassList("sm-step");
            path.Add(step);
        }
    }

    // --- что сделали на поле --------------------------------------------------------------------------

    /// <summary>Выделение на поле → что показать справа: переходы стрелки, если выделены только стрелки, иначе последнюю плашку.</summary>
    private void TellPicked()
    {
        var scene = states.Scene;
        var places = scene.ChosenPlaces;
        List<string> ids = places.Count > 0 ? [.. places] : scene.ChosenTransitions;
        Graph("graph_select", new() { ["ids"] = ids });
    }

    /// <summary>Стрелку довели до плашки. До «наружу» — спросить, куда именно: меню состояний снаружи открытой группы.</summary>
    private void Connect(string start, string end, Vector2 at)
    {
        if (end != "up")
        {
            Do("animator_arrow", new() { ["start"] = start, ["end"] = end });
            return;
        }
        try
        {
            var built = new PopupMenu();
            foreach (var place in Call("animator_outside", []).EnumerateArray())
            {
                string key = place[0].GetString() ?? "";
                built.Add(place[1].GetString() ?? "", () => Do("animator_arrow", new() { ["start"] = start, ["end"] = key }));
            }
            if (built.Texts.Count > 0) ShowMenu(built, at);
        }
        catch (EditorException)
        {
        }
    }

    private void RemoveChosen()
    {
        var scene = states.Scene;
        if (scene.ChosenPlaces.Count + scene.Arrows.Count == 0) return;
        Graph("graph_delete", new() { ["ids"] = scene.ChosenPlaces.Concat(scene.ChosenTransitions).ToList() });
    }

    /// <summary>
    /// Правая кнопка: по пустому месту — новое состояние или группа; по плашке — стрелка, «сделать начальным», у группы —
    /// открыть или разобрать; у выделенного — сложить в группу и удалить.
    /// </summary>
    private void ShowFieldMenu(Vector2 at, Vector2 onField, StateBox? box)
    {
        if (!state.Open) return;
        var built = new PopupMenu();
        var here = new Dictionary<string, object?> { ["x"] = MathF.Round(onField.X), ["y"] = MathF.Round(onField.Y) };
        if (box is null)
        {
            built.Add(EditorWords.Of("animator.new_state"), () => Do("animator_add_state", here));
            built.Add(EditorWords.Of("animator.new_group"), () => Graph("graph_add", new(here) { ["kind"] = "Group" }));
        }
        else if (box.Starts) built.Add(EditorWords.Of("animator.new_transition"), () => states.StartWire(box.Id));
        if (box is { Fixed: false }) built.Add(EditorWords.Of("animator.make_default"), () => Do("animator_default", new() { ["key"] = box.Id }));
        if (box is { IsGroup: true })
        {
            built.Add(EditorWords.Of("animator.open_group"), () => Enter(box.Id));
            built.Add(EditorWords.Of("animator.dissolve"), () => Do("animator_dissolve", new() { ["key"] = box.Id }));
        }
        var chosen = states.Scene.ChosenPlaces;
        if (chosen.Count > 0) built.Add(EditorWords.Of("animator.gather"), () => Graph("graph_group", new() { ["ids"] = chosen }));
        if (chosen.Count + states.Scene.Arrows.Count > 0) built.Add(EditorWords.Of("edit.delete"), RemoveChosen);
        ShowMenu(built, at);
    }

    /// <summary>«Кости…»: окошко с костями модели, у которой этот контроллер; OK — записать маску слою.</summary>
    private void AskMask(string layer)
    {
        try
        {
            var answer = Call("animator_bones", new() { ["layer"] = layer });
            List<(string, string)> bones = [.. answer.GetProperty("bones").EnumerateArray().Select(b => (b[0].GetString() ?? "", b[1].GetString() ?? ""))];
            var now = answer.GetProperty("mask");
            List<string>? ticked = now.ValueKind == JsonValueKind.Array ? [.. now.EnumerateArray().Select(b => b.GetString() ?? "")] : null;
            mask.Open(new BoneMask(bones, ticked), result => Do("animator_layers", new() { ["do"] = "mask", ["layer"] = layer, ["value"] = result }));
        }
        catch (EditorException)
        {
        }
    }
}
