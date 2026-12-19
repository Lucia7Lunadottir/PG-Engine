using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using PG.Editor.Animators;
using PG.Editor.Inspector;
using PG.Pages;
using PG.UIElements;
using Xunit;

namespace PG.Editor.Tests;

/// <summary>Окно «Аниматор» на C#: поле состояний мышью, формы справа, маска костей, точки Blend Tree — без редактора.</summary>
public sealed class AnimatorTests
{
    private sealed class Ruler : IUiMeasure
    {
        public float Advance(char letter, float size, bool bold, string font) => size / 2;

        public Vector2 Picture(string name) => default;
    }

    /// <summary>Запоминает, о чём части окна просили редактор.</summary>
    private sealed class Edits : IAnimatorEdits
    {
        public List<(string Command, string With)> Said = [];
        public PopupMenu? Shown;

        public void Do(string command, Dictionary<string, object?> with) => Said.Add((command, JsonSerializer.Serialize(with)));

        public void ShowMenu(PopupMenu menu, Vector2 at) => Shown = menu;

        public IReadOnlyList<(string Value, string Title)> Clips() => [("", ""), ("Run.anim", "Run")];
    }

    private static readonly Vector2 Size = new(900, 600);

    private const string Boxes = """
        [{"id": "a", "name": "Idle", "x": 0, "y": 0, "look": "state", "first": true},
         {"id": "b", "name": "Run", "x": 300, "y": 0, "look": "state", "first": false},
         {"id": "g", "name": "Air", "x": 300, "y": 200, "look": "group", "first": false},
         {"id": "entry:", "name": "Entry", "x": -240, "y": 0, "look": "entry", "first": false},
         {"id": "exit", "name": "Exit", "x": 540, "y": 200, "look": "exit", "first": false}]
        """;

    private const string Parameters = """[{"name": "Speed", "type": "Float", "default": 0}, {"name": "Jump", "type": "Trigger", "default": 0}]""";

    private const string Scripts = """
        {"HitBox": [{"name": "_min", "kind": "float", "default": 0.5, "min": -1e9, "max": 1e9, "options": [], "slider": false, "tip": "", "do": ""},
                    {"name": "_on", "kind": "bool", "default": false, "min": 0, "max": 0, "options": [], "slider": false, "tip": "", "do": ""}]}
        """;

    private static AnimatorState State(string side = """{"kind": ""}""", long version = 1, long view = 1) => AnimatorState.Read(JsonDocument.Parse($$"""
        {"version": {{version}}, "view": {{view}}, "key": "A.pgcontroller", "files": [["A.pgcontroller", "A"]], "open": true, "layer": "L0", "number": 0, "group": "",
         "layers": [{"id": "L0", "name": "Base Layer", "weight": 1, "masked": false}, {"id": "L1", "name": "Arms", "weight": 0.5, "masked": true}],
         "parameters": {{Parameters}}, "nodes": {{Boxes}}, "arrows": [{"from": "a", "to": "b", "ids": ["t1", "t2"]}],
         "path": [["", "Base Layer"]], "side": {{side}}, "scripts": {{Scripts}}}
        """).RootElement);

    private static UiDocument Page(VisualElement shown)
    {
        var page = new UiDocument(HtmlReader.Read($"<style>{EditorStyle.Css}</style>", _ => null), new Ruler());
        VisualElement.Of(page.Root).Add(shown);
        page.Draw(Size);
        return page;
    }

    private static void Click(UiDocument page, Vector2 at)
    {
        page.Mouse(at, false);
        page.Mouse(at, true);
        page.Mouse(at, false);
    }

    [Fact]
    public void State_and_live_are_read_as_the_editor_sent_them()
    {
        var state = State();
        Assert.Equal(["a", "b", "g", "entry:", "exit"], state.Boxes.Select(b => b.Id));
        Assert.True(state.Box("a")!.First && state.Box("g")!.IsGroup && state.Box("exit")!.Fixed && !state.Box("exit")!.Starts);
        Assert.Equal(new[] { "t1", "t2" }, Assert.Single(state.Arrows).Ids);
        Assert.Equal(["Speed"], state.ParametersOf("Float", "Int"));
        var live = AnimatorLive.Read(JsonDocument.Parse("""{"version": 1, "on": true, "bars": {"a": 0.25}, "arrows": [["a", "b"]], "values": [2, 1]}""").RootElement);
        Assert.True(live.On && live.Bars["a"] == .25f && live.Arrows.Contains(("a", "b")) && live.Values[0] == 2);
    }

    [Fact]
    public void Boxes_are_selected_dragged_and_wired_by_mouse()
    {
        var field = new StateField();
        field.style.height = 500;
        var page = Page(field);
        field.Show(State());
        page.Draw(Size);
        Vector2 At(float x, float y) => new Vector2(field.layout.x, field.layout.y) + field.Layout.ToScreen(new Vector2(x, y));
        int picked = 0;
        IReadOnlyDictionary<string, Vector2>? moved = null;
        var wired = new List<string>();
        var entered = new List<string>();
        int removes = 0;
        field.Picked += () => picked++;
        field.Moved += places => moved = places;
        field.Connected += (from, to, _) => wired.Add($"{from}>{to}");
        field.Entered += entered.Add;
        field.RemoveWanted += () => removes++;

        Click(page, At(240, 28));                                   // стрелка идёт на 7 точек сбоку от линии середин
        Assert.Equal([("a", "b")], field.Scene.Arrows);
        Assert.Equal(["t1", "t2"], field.Scene.ChosenTransitions);
        Click(page, At(90, 21));                                    // плашка: стрелка больше не выделена
        Assert.True(field.Scene.Boxes.SetEquals(["a"]) && field.Scene.Arrows.Count == 0 && picked == 2);
        page.Key("Delete");
        Assert.Equal(1, removes);

        page.Mouse(At(390, 21), true);                              // тащим Run
        page.Mouse(At(430, 51), true);
        page.Mouse(At(430, 51), false);
        Assert.Equal(new Vector2(340, 30), Assert.Single(moved!).Value);
        Assert.Equal("b", moved!.Keys.Single());

        moved = null;
        page.Mouse(At(-150, 21), true);                             // Entry — узел графа: его место пишется в файл, как у состояний
        page.Mouse(At(-150, 121), true);
        page.Mouse(At(-150, 121), false);
        Assert.Equal(("entry:", new Vector2(-240, 100)), (moved!.Keys.Single(), moved!.Values.Single()));

        field.StartWire("a");
        Click(page, At(390, 221));                                  // следующий щелчок по плашке заканчивает стрелку
        Assert.Equal(["a>g"], wired);
        Assert.Equal("", field.Wire);
        Click(page, At(390, 221));
        Click(page, At(390, 221));                                  // второй щелчок подряд по группе открывает её
        Assert.Equal(["g"], entered);
    }

    [Fact]
    public void Another_view_forgets_selection_but_an_edit_keeps_it()
    {
        var scene = new StateScene();
        scene.Show(State());
        scene.Boxes.Add("a");
        scene.Arrows.Add(("a", "b"));
        scene.Pin("exit", new Vector2(700, 0));
        scene.Show(State(version: 2));                              // правка: то же поле
        Assert.True(scene.Boxes.Contains("a") && scene.Arrows.Contains(("a", "b")));
        Assert.Equal(new Vector2(700, 0), scene.Place(scene.State.Box("exit")!));
        scene.Show(State(version: 3, view: 2));                     // открыли другую группу
        Assert.True(scene.Boxes.Count == 0 && scene.Arrows.Count == 0);
        Assert.Equal(new Vector2(540, 200), scene.Place(scene.State.Box("exit")!));
        Assert.Equal(new Rect(-240, 0, 960, 242), scene.Bounds());
    }

    [Fact]
    public void Mask_ticks_children_and_keeps_foreign_bones()
    {
        var mask = new BoneMask([("Hip", ""), ("Neck", "Hip"), ("Head", "Neck"), ("Leg", "Hip")], ["Leg", "Other"]);
        Assert.Equal(2, mask.Depth("Head"));
        mask.Tick("Neck", true);
        Assert.Equal(["Head", "Leg", "Neck", "Other"], mask.Result());
        mask.Tick("Hip", false);
        Assert.Equal(["Other"], mask.Result());
        mask.All = true;
        Assert.Null(mask.Result());
        var panel = new MaskPanel();
        List<string>? accepted = ["?"];
        panel.Open(new BoneMask([("Hip", ""), ("Neck", "Hip")], ["Neck"]), result => accepted = result);
        Assert.True(panel.Shown && panel.Boxes["Neck"].value && !panel.Boxes["Hip"].value);
        panel.Boxes["Hip"].value = true;
        panel.Boxes["Neck"].value = false;
        Assert.True(panel.Boxes["Hip"].value);
        panel.Every.value = true;
        Assert.True(panel.Shown);
    }

    [Fact]
    public void Tree_dots_are_dragged()
    {
        var dots = new TreeDots();
        var page = Page(dots);
        dots.Show([new Vector2(0, 0), new Vector2(1, 0)]);
        page.Draw(Size);
        (int Dot, Vector2 At)? moved = null;
        dots.Moved += (n, at) => moved = (n, at);
        var origin = new Vector2(dots.layout.x, dots.layout.y);
        page.Mouse(origin + dots.Spot(new Vector2(1, 0)), true);
        page.Mouse(origin + dots.Spot(new Vector2(0, 1)), true);
        page.Mouse(origin + dots.Spot(new Vector2(0, 1)), false);
        Assert.Equal((1, new Vector2(0, 1)), moved);
    }

    private const string StateSide = """
        {"kind": "state", "id": "a", "name": "Idle", "speed": 1, "speedParameter": "", "tree": "Cartesian", "blend": "", "blendY": "", "group": "",
         "motions": [{"clip": "", "threshold": 0, "speed": 1, "x": 0, "y": 0}, {"clip": "Run.anim", "threshold": 1, "speed": 1, "x": 1, "y": 0}],
         "behaviours": [{"type": "HitBox", "values": {"_on": 1}}, {"type": "Gone", "values": {"_x": 3}}]}
        """;

    [Fact]
    public void State_form_asks_the_editor_and_is_not_rebuilt_for_a_new_value()
    {
        var edits = new Edits();
        var side = new AnimatorSide(edits);
        Page(side);
        side.Show(State(StateSide));
        var form = Assert.IsType<StateForm>(Assert.Single(side.Forms));
        form.Speed.value = 2;
        Assert.Equal("animator_set", edits.Said[^1].Command);
        Assert.Contains("\"values\":{\"speed\":2}", edits.Said[^1].With);
        Assert.Contains("\"kind\":\"state\",\"id\":\"a\"", edits.Said[^1].With);
        Assert.NotNull(form.Motions.Dots);                                   // дерево по двум параметрам — с полем точек
        Assert.Equal(2, form.Motions.Clips.Count);
        form.Motions.Clips[0].value = "Run.anim";
        Assert.Contains("\"motions\":[{\"clip\":\"Run.anim\"", edits.Said[^1].With);
        Assert.True(form.Scripts.Menu().Choose("HitBox"));
        Assert.EndsWith("{\"type\":\"HitBox\",\"values\":{}}]},\"merge\":\"\"}", edits.Said[^1].With);

        side.Show(State(StateSide.Replace("\"speed\": 1, \"speedParameter\"", "\"speed\": 3, \"speedParameter\""), version: 2));
        Assert.Same(form, side.Forms[0]);                                    // то же устройство: форма та же, число новое
        Assert.Equal(3, form.Speed.value);
        side.Show(State(StateSide.Replace("\"Cartesian\"", "\"Line\""), version: 3));
        Assert.NotSame(form, side.Forms[0]);                                 // дерево стало по одному параметру: форма другая
        Assert.Null(((StateForm)side.Forms[0]).Motions.Dots);
    }

    [Fact]
    public void Transition_form_edits_conditions()
    {
        const string side = """
            {"kind": "transition", "items": [{"id": "t1", "title": "Idle  →  Run", "timing": true, "exitTime": 0.9, "duration": 0.2, "fixed": true,
              "conditions": [{"parameter": "Speed", "mode": "Greater", "value": 0.5, "type": "Float", "modes": ["Greater", "Less"]}]},
             {"id": "t2", "title": "Idle  →  Run", "timing": false, "exitTime": null, "duration": 0.2, "fixed": true, "conditions": []},
             {"id": "t3", "title": "Any State  →  Run", "timing": true, "any": true, "exitTime": null, "duration": 0.2, "fixed": true, "toSelf": false, "conditions": []}]}
            """;
        var edits = new Edits();
        var panel = new AnimatorSide(edits);
        panel.style.height = 580;
        var page = Page(panel);
        panel.Show(State(side));
        page.Draw(Size);
        Assert.Equal(3, panel.Forms.Count);
        var first = (TransitionForm)panel.Forms[0];
        var second = (TransitionForm)panel.Forms[1];
        Assert.True(first.HasExit is not null && second.HasExit is null);    // у стрелки от Entry времени нет
        var fromAny = (TransitionForm)panel.Forms[2];
        Assert.True(first.ToSelf is null && fromAny.ToSelf is not null);     // «можно в себя» — только у стрелки из Any State
        fromAny.ToSelf!.value = true;
        Assert.Contains("\"id\":\"t3\",\"values\":{\"toSelf\":true}", edits.Said[^1].With);
        first.HasExit!.value = false;
        Assert.Contains("\"id\":\"t1\",\"values\":{\"exitTime\":null}", edits.Said[^1].With);
        first.Duration!.value = .5f;
        Assert.Contains("\"values\":{\"duration\":0.5}", edits.Said[^1].With);
        Assert.Contains("animator/t1/duration", edits.Said[^1].With);        // число печатают — одна отмена
        var add = second.AddCondition.layout;
        Click(page, new Vector2(add.x + add.width / 2, add.y + add.height / 2));
        Assert.Contains("\"id\":\"t2\",\"values\":{\"conditions\":[{\"parameter\":\"Speed\",\"mode\":\"Greater\",\"value\":0}]}", edits.Said[^1].With);
    }

    [Fact]
    public void Script_values_fit_their_fields()
    {
        var none = new Dictionary<string, JsonElement[]>();
        SchemaField[] fields =
        [
            new("_min", "float", JsonDocument.Parse("0.5").RootElement, -1e9f, 1e9f, [], false, none, none, ""),
            new("_on", "bool", JsonDocument.Parse("false").RootElement, 0, 0, [], false, none, none, ""),
        ];
        Assert.Equal("true", StateScripts.Fitting(JsonValue.Create(1), fields[1]).GetRawText());          // так «да» пишет Unity
        Assert.Equal("0.5", StateScripts.Fitting(null, fields[0]).GetRawText());                          // нет значения — по умолчанию
        Assert.Equal("0.5", StateScripts.Fitting(JsonValue.Create("слово"), fields[0]).GetRawText());     // не того вида — тоже
        Assert.Equal("0.2", StateScripts.Fitting(JsonValue.Create(.2), fields[0]).GetRawText());
    }

    [Fact]
    public void Lists_show_layers_and_parameters_and_ask_the_editor()
    {
        var edits = new Edits();
        var lists = new AnimatorLists(edits);
        Page(lists);
        lists.Show(State());
        Assert.Equal(2, lists.LayerRows.Count);
        Assert.Equal(2, lists.ParameterRows.Count);
        Assert.True(lists.TypesMenu().Choose("Bool"));
        Assert.Equal(("animator_parameter", """{"do":"add","name":"Bool","value":null,"merge":""}"""), edits.Said[^1]);
        var rows = lists.ParameterRows;
        lists.Show(State(version: 2));
        Assert.Same(rows[0], lists.ParameterRows[0]);                        // те же параметры — строки те же
        lists.ShowValues([2.5, 1]);                                          // идёт игра: значения сейчас
        Assert.Equal(2.5f, lists.ParameterRows[0].Query<FloatField>().First().value);
        Assert.True(lists.ParameterRows[1].Query<Toggle>().First().value);
    }
}
