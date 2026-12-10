"""«Логика» (Blueprint, её 10.12): граф собирается в обычный компонент C#."""
from pg_editor.core.logic_code import LogicCompiler, literal, name_of


def node(kind, **values):
    return {"type": kind, "x": 0, "y": 0, "values": values}


def wire(a, out, b, port):
    return {"type": "link", "from": [a, out], "to": [b, port]}


def test_literals_and_names():
    assert (literal("float", 2), literal("bool", True), literal("vec3", [1, 0, -2.5]), literal("color", "#ff8800")) == \
        ("2f", "true", "new Vector3(1f, 0f, -2.5f)", 'Color.Hex("#ff8800")')
    assert literal("str", 'a "b"') == '"a \\"b\\""'
    assert (name_of("Door 2"), name_of("3d")) == ("Door2", "Logic3d")


def test_update_branch_and_variable_become_code():
    graph = {
        "u": node("OnUpdate"), "b": node("Branch"), "m": node("Move", By=[0, 1, 0]), "l": node("Log", Text="вниз"),
        "c": node("Compare", Op="<", B=3), "p": node("Position"), "speed": node("Variable", Name="Speed", Type="float", Float=2.5),
        "1": wire("u", "Do", "b", "Do"), "2": wire("b", "True", "m", "Do"), "3": wire("b", "False", "l", "Do"),
        "4": wire("c", "Result", "b", "If"), "5": wire("speed", "Value", "c", "A"),
    }
    code = LogicCompiler(graph, "Lift").code()
    assert "public partial struct Lift : IComponent" in code
    assert "public float Speed = 2.5f;" in code
    assert "if ((Speed < 3f))" in code
    assert "transform.Position += new Vector3(0f, 1f, 0f) * time.Delta;" in code and 'Debug.Log(("вниз").ToString());' in code
    assert code.index("else") > code.index("transform.Position +=")
    assert "GameInput" not in code                         # без кнопок управление не нужно


def test_start_and_button_events():
    graph = {"s": node("OnStart"), "k": node("OnButton", Action="Jump", When="Pressed"), "a": node("Log", Text="старт"),
             "b": node("SetColor", Color="#00ff00"), "1": wire("s", "Do", "a", "Do"), "2": wire("k", "Do", "b", "Do")}
    code = LogicCompiler(graph, "Lamp").code()
    assert "void Start()" in code and "started" not in code              # OnStart — настоящий Start, не проверка в Update
    assert "void Update(ObjectLink self, in GameInput input)" in code      # только то, что граф трогает
    assert "if (input.Jump.Pressed)" in code and "in GameInput input" in code
    assert 'self.MeshRenderer.Material.Color = Color.Hex("#00ff00");' in code


def test_loops_do_not_hang():
    graph = {"u": node("OnUpdate"), "q": node("Sequence"), "1": wire("u", "Do", "q", "Do"), "2": wire("q", "First", "q", "Do"),
             "a": node("Add"), "3": wire("a", "Result", "a", "A")}
    LogicCompiler(graph, "Loop").code()


def test_object_variable_and_object_nodes():
    """Её 10.12: «объекты вроде нельзя залинковать» — переменная-объект и узлы для другого объекта; пусто — этот же."""
    graph = {"u": node("OnUpdate"), "door": node("Variable", Name="Door", Type="Object"), "hide": node("SetActive", On=False),
             "near": node("Compare", Op="<", B=2), "d": node("Distance"), "me": node("Position"), "there": node("ObjectPosition"),
             "b": node("Branch"), "paint": node("SetObjectColor", Color="#00ff00"),
             "1": wire("u", "Do", "b", "Do"), "2": wire("near", "Result", "b", "If"), "3": wire("d", "Result", "near", "A"),
             "4": wire("me", "Value", "d", "A"), "5": wire("there", "Value", "d", "B"), "6": wire("door", "Value", "there", "Target"),
             "7": wire("b", "True", "hide", "Do"), "8": wire("door", "Value", "hide", "Target"), "9": wire("hide", "Then", "paint", "Do")}
    code = LogicCompiler(graph, "Opener").code()
    assert "public ObjectLink Door;" in code
    assert "if ((Vector3.Distance(transform.Position, Door.Position) < 2f))" in code
    assert "Door.SetActive(false);" in code
    assert 'self.MeshRenderer.Material.Color = Color.Hex("#00ff00");' in code          # Target не подключён — этот же объект


def test_objects_plug_into_places_directly():
    """Её 10.12: «Distance мусор» — объект подключается прямо туда, где нужно место: Distance(Self, Door)."""
    graph = {"u": node("OnUpdate"), "door": node("Variable", Name="Door", Type="Object"), "me": node("Self"), "d": node("Distance"),
             "l": node("Log"), "1": wire("u", "Do", "l", "Do"), "2": wire("me", "Value", "d", "A"), "3": wire("door", "Value", "d", "B"),
             "4": wire("d", "Result", "l", "Text")}
    assert "Debug.Log((Vector3.Distance(self.Position, Door.Position)).ToString());" in LogicCompiler(graph, "Near").code()


def test_triggers_methods_events_and_components():
    """Её 10.12: «триггеры не проверить, методы не создать, события не подключить», «GetComponent, AddComponent, RemoveComponent»."""
    graph = {"t": node("OnTriggerEnter"), "add": node("AddComponent", Component="Burning"), "say": node("Log"),
             "m": node("Method", Name="Open", Takes="float"), "set": node("SetField", Component="Door3D", Field="Angle"),
             "ev": node("Variable", Name="Opened", Type="Event"), "inv": node("Invoke", Name="Opened"),
             "u": node("OnUpdate"), "has": node("HasComponent", Component="Burning"), "b": node("Branch"), "call": node("Call", Name="Open"),
             "rm": node("RemoveComponent", Component="Burning"), "k": node("Float", Value=90),
             "1": wire("t", "Do", "add", "Do"), "2": wire("t", "Other", "add", "Target"), "3": wire("add", "Then", "say", "Do"),
             "4": wire("t", "Other", "say", "Text"), "5": wire("m", "Do", "set", "Do"), "6": wire("m", "Value", "set", "Value"),
             "7": wire("set", "Then", "inv", "Do"), "8": wire("u", "Do", "b", "Do"), "9": wire("has", "Result", "b", "If"),
             "10": wire("b", "True", "call", "Do"), "11": wire("k", "Value", "call", "Value"), "12": wire("call", "Then", "rm", "Do")}
    code = LogicCompiler(graph, "Gate").code()
    assert "void OnTriggerEnter(Contact contact)" in code
    assert "contact.Other.Add<Burning>();" in code and "Debug.Log((contact.Other).ToString());" in code
    assert "public void Open(ObjectLink self, float arg_Value)" in code
    assert "{ var part = self.Get<Door3D>(); part.Angle = arg_Value; self.Set(part); }" in code
    assert "public GameEvent Opened;" in code and "Opened.Invoke();" in code
    assert "if (self.Has<Burning>())" in code and "Open(self, 90f);" in code and "self.Remove<Burning>();" in code


def test_loops_and_arrays():
    """Её 10.12: «А массивы? Циклы?» — ForEach по массиву объектов, for, while с предохранителем, добавить в массив."""
    graph = {"u": node("OnStart"), "list": node("Variable", Name="Targets", Type="Object[]"), "each": node("ForEach"),
             "d": node("Distance"), "log": node("Log"), "for": node("ForLoop", First=1, Last=3), "add": node("ArrayAdd", Name="Seen"),
             "seen": node("Variable", Name="Seen", Type="float[]"), "w": node("While"), "stop": node("Break"),
             "1": wire("u", "Do", "each", "Do"), "2": wire("list", "Value", "each", "Array"), "3": wire("each", "Body", "log", "Do"),
             "4": wire("each", "Item", "d", "A"), "5": wire("d", "Result", "log", "Text"), "6": wire("each", "Completed", "for", "Do"),
             "7": wire("for", "Body", "add", "Do"), "8": wire("for", "Index", "add", "Value"), "9": wire("for", "Completed", "w", "Do"),
             "10": wire("w", "Body", "stop", "Do"), "me": node("Self"), "11": wire("me", "Value", "d", "B")}
    c = LogicCompiler(graph, "Loops")
    code = c.code()
    assert not c.problems, c.problems
    assert "public ObjectLink[] Targets = [];" in code and "public float[] Seen = [];" in code
    assert "int index_each = 0; foreach (var item_each in Targets)" in code
    assert "Vector3.Distance(item_each.Position, self.Position)" in code
    assert "index_each++;" in code
    assert "for (int i_for = (int)1f; i_for <= (int)3f; i_for++)" in code and "Seen = PgArray.With(Seen, i_for);" in code
    assert "for (int guard_w = 0; guard_w < 100000 && (true); guard_w++)" in code and "break;" in code


def test_interface_methods_and_send():
    """Её 10.12: интерфейсы «как C#»: логика обещает IInteractable, вызывающий шлёт Interact любому объекту."""
    from pg_editor.core import logic_interfaces
    faces = {"IInteractable": [{"Name": "Interact", "Takes": "none"}, {"Name": "Hit", "Takes": "float"}]}
    door = {"i": node("Implements", Interface="IInteractable"), "m": node("Method", Name="Interact", Takes="bool"), "l": node("Log"),
            "1": wire("m", "Do", "l", "Do")}
    c = LogicCompiler(door, "Door", faces)
    code = c.code()
    assert not c.problems, c.problems
    assert "public partial struct Door : IComponent, IInteractable" in code
    assert "public void Interact(ObjectLink self)" in code                 # что принимает — решает интерфейс
    assert "public void Hit(ObjectLink self, float value) { }" in code     # не нарисован — пустой
    assert "void Hit(ObjectLink self, float value);" in logic_interfaces.code("IInteractable", faces["IInteractable"])
    caller = {"t": node("OnTriggerEnter"), "s": node("SendMessage", Interface="IInteractable", Method="Hit"), "k": node("Float", Value=5),
              "1": wire("t", "Do", "s", "Do"), "2": wire("t", "Other", "s", "Target"), "3": wire("k", "Value", "s", "Value")}
    assert 'contact.Other.Send("IInteractable", "Hit", 5f);' in LogicCompiler(caller, "Caller", faces).code()
    missing = LogicCompiler({"i": node("Implements", Interface="INope")}, "X", faces)
    missing.code()
    assert missing.problems


def test_method_with_many_params_returns_object():
    """Её 11.12: «метод должен уметь вернуть объект и передать больше чем 2 значения»."""
    params = [{"Name": "From", "Type": "Object"}, {"Name": "Reach", "Type": "float"}, {"Name": "Tag", "Type": "Text"}]
    graph = {"m": node("Method", Name="Nearest", Params=params, Returns="Object"), "found": node("ObjectsWithTag"),
             "each": node("ForEach"), "d": node("Distance"), "cmp": node("Compare", Op="<"), "b": node("Branch"), "ret": node("Return"),
             "end": node("Return"),
             "1": wire("m", "Do", "each", "Do"), "2": wire("m", "Tag", "found", "Tag"), "3": wire("found", "Value", "each", "Array"),
             "4": wire("each", "Body", "b", "Do"), "5": wire("each", "Item", "d", "A"), "6": wire("m", "From", "d", "B"),
             "7": wire("d", "Result", "cmp", "A"), "8": wire("m", "Reach", "cmp", "B"), "9": wire("cmp", "Result", "b", "If"),
             "10": wire("b", "True", "ret", "Do"), "11": wire("each", "Item", "ret", "Value"), "12": wire("each", "Completed", "end", "Do"),
             "u": node("OnStart"), "call": node("Call", Name="Nearest"), "me": node("Self"), "k": node("Float", Value=5),
             "say": node("Log"), "nm": node("ObjectName"),
             "20": wire("u", "Do", "call", "Do"), "21": wire("me", "Value", "call", "From"), "22": wire("k", "Value", "call", "Reach"),
             "23": wire("call", "Then", "say", "Do"), "24": wire("call", "Result", "nm", "Target"), "25": wire("nm", "Value", "say", "Text")}
    c = LogicCompiler(graph, "Finder")
    code = c.code()
    assert not c.problems, c.problems
    assert "public ObjectLink Nearest(ObjectLink self, ObjectLink arg_From, float arg_Reach, string arg_Tag)" in code
    assert "PgArray.Tagged(arg_Tag)" in code and "return item_each;" in code and "return default;" in code
    assert "finally" in code and "self.Set(transform);" in code                       # место объекта сохранится и после return
    assert "var result_call = Nearest(self, self, 5f, default);" in code              # Tag без провода — пусто
    assert "Debug.Log((result_call.Name).ToString());" in code


def test_comment_is_invisible_and_reroute_passes_through():
    """Её 11.12 (пункт 3): рамка сборщику не видна, перегиб — продолжение провода, и порядка, и значения (объект → место)."""
    graph = {"c": node("Comment", Text="Двери"), "u": node("OnUpdate"), "r1": node("Reroute"), "l": node("Log"),
             "me": node("Self"), "r2": node("Reroute"), "door": node("Variable", Name="Door", Type="Object"), "d": node("Distance"),
             "1": wire("u", "Do", "r1", "In"), "2": wire("r1", "Out", "l", "Do"), "3": wire("door", "Value", "r2", "In"),
             "4": wire("r2", "Out", "d", "A"), "5": wire("me", "Value", "d", "B"), "6": wire("d", "Result", "l", "Text")}
    c = LogicCompiler(graph, "Tidy")
    code = c.code()
    assert not c.problems, c.problems
    assert "Debug.Log((Vector3.Distance(Door.Position, self.Position)).ToString());" in code
    assert "Двери" not in code


def test_variable_type_list_has_maps_and_own_types(tmp_path):
    """Поле Type переменной: обычные типы, словари «Text→…» и свои типы проекта; enum — кодом C#, словарь — new()."""
    from pg_editor.core import logic_choices, logic_types

    class Doc:
        data = {"logic": {"v": {"type": "Variable", "file": "A.pglogic", "values": {"Name": "Mode", "Type": "State"}}}}

    logic_types.save(tmp_path / "Logic/State.pgtype", {"kind": "enum", "values": ["Idle", "Run run", "Idle"]})
    logic_types.compile_all(tmp_path)
    listed = logic_choices.options("types", Doc(), "v")
    assert {"float", "Object[]", "Text→float", "State"} <= set(listed)
    assert logic_types.known["State"]["values"] == ["Idle", "Runrun"]           # имена — чистые, без повторов
    assert "public enum State" in (tmp_path / "Scripts/Logic/State.cs").read_text()
    from pg_editor.core.logic_code import LogicCompiler
    code = LogicCompiler({"m": node("Variable", Name="Scores", Type="Text→Object"), "e": node("Variable", Name="Mode", Type="State")}, "T").code()
    assert "public System.Collections.Generic.Dictionary<string, ObjectLink> Scores = new();" in code
    assert "public State Mode;" in code


def test_one_field_per_variable_value_from_changed_node():
    """Переменная в двух узлах — одно поле; значение — у узла, где его поменяли, в каком бы порядке ни шли узлы."""
    from pg_editor.core.logic_code import LogicCompiler
    for first, second in (("a", "b"), ("b", "a")):
        nodes = {first: node("Variable", Name="Coins", Type="float", Float=0), second: node("Variable", Name="Coins", Type="float")}
        code = LogicCompiler(nodes, "T").code()
        assert code.count("public float Coins") == 1 and "public float Coins = 0f;" in code, code


def test_wires_to_not_yet_known_ports_survive_reading():
    """Провода к кружкам, которые станут известны позже (метод чужой логики у CallOn, поля структуры у Make и Split),
    при чтении графа не выбрасываются: иначе бой из test_logic_battle бил с силой 0 и печатал «осталось 0»."""
    from pg_editor.core import logic_ports
    from pg_editor.core.sections import SECTIONS
    logic_ports.foreign.pop("Nobody", None)
    items = {"p": node("Float"), "c": node("CallOn", Logic="Nobody", Method="Hit"), "m": node("Make", Type="Unknown"),
             "s": node("Split", Type="Unknown"), "l": node("Log"),
             "1": wire("p", "Value", "c", "Amount"), "2": wire("c", "Result", "l", "Text"), "3": wire("p", "Value", "m", "Health"),
             "4": wire("s", "Health", "l", "Text"), "5": wire("p", "Value", "l", "Nope")}
    SECTIONS["logic"].repair(items)
    assert {"1", "2", "3", "4"} <= set(items)
    assert "5" not in items                                         # а провод к несуществующему входу Log — выброшен
