"""«Логика» (Blueprint, её 10.12): граф собирается в обычный компонент C#."""
from pg_editor.core.logic.names import name_of
from pg_editor.engine.logic_compiler import LogicCompiler, compile_to


def node(kind, **values):
    return {"type": kind, "x": 0, "y": 0, "values": values}


def wire(source, out, target, port):
    return {"type": "link", "from": [source, out], "to": [target, port]}


def test_literals_and_names():
    """Значения полей в C#: число, галочка, вектор, цвет, текст с кавычками (сборщик на C#, engine/src/PG.LogicGraph)."""
    graph = {"a": node("Variable", Name="Speed", Type="float", Float=2), "b": node("Variable", Name="On", Type="bool", Bool=True),
             "c": node("Variable", Name="Up", Type="Vector3", Vector=[1, 0, -2.5]), "d": node("Variable", Name="Tint", Type="Color", Color="#ff8800"),
             "e": node("Variable", Name="Say", Type="Text", Text='a "b"')}
    code = LogicCompiler(graph, "Values").code()
    assert "public float Speed = 2f;" in code and "public bool On = true;" in code
    assert "public Vector3 Up = new Vector3(1f, 0f, -2.5f);" in code and 'public Color Tint = Color.Hex("#ff8800");' in code
    assert 'public string Say = "a \\"b\\"";' in code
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
    assert 'if (global::PG.Logic.MathNodes.Compare(Speed, "<", 3f))' in code          # узел Compare — метод на C# (её 14.12)
    assert "transform.Position += new Vector3(0f, 1f, 0f) * time.Delta;" in code and 'global::PG.Logic.ActionsNodes.Log("вниз");' in code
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
    assert 'if (global::PG.Logic.MathNodes.Compare(global::PG.Logic.ObjectsNodes.Distance(transform.Position, global::PG.Logic.ObjectsNodes.ObjectPosition(Door)), "<", 2f))' in code
    assert "global::PG.Logic.ObjectsNodes.SetActive(Door, false);" in code
    assert 'global::PG.Logic.ObjectsNodes.SetObjectColor(self, Color.Hex("#00ff00"));' in code          # Target не подключён — этот же объект


def test_objects_plug_into_places_directly():
    """Её 10.12: «Distance мусор» — объект подключается прямо туда, где нужно место: Distance(Self, Door)."""
    graph = {"u": node("OnUpdate"), "door": node("Variable", Name="Door", Type="Object"), "me": node("Self"), "d": node("Distance"),
             "l": node("Log"), "1": wire("u", "Do", "l", "Do"), "2": wire("me", "Value", "d", "A"), "3": wire("door", "Value", "d", "B"),
             "4": wire("d", "Result", "l", "Text")}
    assert "global::PG.Logic.ActionsNodes.Log(global::PG.Logic.ObjectsNodes.Distance(self.Position, Door.Position));" in LogicCompiler(graph, "Near").code()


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
    assert "contact.Other.Add<Burning>();" in code and "global::PG.Logic.ActionsNodes.Log(contact.Other);" in code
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
    logic_compiler = LogicCompiler(graph, "Loops")
    code = logic_compiler.code()
    assert not logic_compiler.problems, logic_compiler.problems
    assert "public ObjectLink[] Targets = [];" in code and "public float[] Seen = [];" in code
    assert "int index_each = 0; foreach (var item_each in Targets)" in code
    assert "global::PG.Logic.ObjectsNodes.Distance(item_each.Position, self.Position)" in code
    assert "index_each++;" in code
    assert "for (int i_for = (int)1f; i_for <= (int)3f; i_for++)" in code and "Seen = PgArray.With(Seen, i_for);" in code
    assert "for (int guard_w = 0; guard_w < 100000 && (true); guard_w++)" in code and "break;" in code


def test_interface_methods_and_send():
    """Её 10.12: интерфейсы «как C#»: логика обещает IInteractable, вызывающий шлёт Interact любому объекту."""
    from pg_editor.core.logic import interfaces as logic_interfaces
    faces = {"IInteractable": [{"Name": "Interact", "Takes": "none"}, {"Name": "Hit", "Takes": "float"}]}
    door = {"i": node("Implements", Interface="IInteractable"), "m": node("Method", Name="Interact", Takes="bool"), "l": node("Log"),
            "1": wire("m", "Do", "l", "Do")}
    logic_compiler = LogicCompiler(door, "Door", faces)
    code = logic_compiler.code()
    assert not logic_compiler.problems, logic_compiler.problems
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
    logic_compiler = LogicCompiler(graph, "Finder")
    code = logic_compiler.code()
    assert not logic_compiler.problems, logic_compiler.problems
    assert "public ObjectLink Nearest(ObjectLink self, ObjectLink arg_From, float arg_Reach, string arg_Tag)" in code
    assert "PgArray.Tagged(arg_Tag)" in code and "return item_each;" in code and "return default;" in code
    assert "finally" in code and "self.Set(transform);" in code                       # место объекта сохранится и после return
    assert "var result_call = Nearest(self, self, 5f, default);" in code              # Tag без провода — пусто
    assert "global::PG.Logic.ActionsNodes.Log(global::PG.Logic.ObjectsNodes.ObjectName(result_call));" in code


def test_comment_is_invisible_and_reroute_passes_through():
    """Её 11.12 (пункт 3): рамка сборщику не видна, перегиб — продолжение провода, и порядка, и значения (объект → место)."""
    graph = {"c": node("Comment", Text="Двери"), "u": node("OnUpdate"), "r1": node("Reroute"), "l": node("Log"),
             "me": node("Self"), "r2": node("Reroute"), "door": node("Variable", Name="Door", Type="Object"), "d": node("Distance"),
             "1": wire("u", "Do", "r1", "In"), "2": wire("r1", "Out", "l", "Do"), "3": wire("door", "Value", "r2", "In"),
             "4": wire("r2", "Out", "d", "A"), "5": wire("me", "Value", "d", "B"), "6": wire("d", "Result", "l", "Text")}
    logic_compiler = LogicCompiler(graph, "Tidy")
    code = logic_compiler.code()
    assert not logic_compiler.problems, logic_compiler.problems
    assert "global::PG.Logic.ActionsNodes.Log(global::PG.Logic.ObjectsNodes.Distance(Door.Position, self.Position));" in code
    assert "Двери" not in code


def test_variable_type_list_has_maps_and_own_types(tmp_path):
    """Поле Type переменной: обычные типы, словари «Text→…» и свои типы проекта; enum — кодом C#, словарь — new()."""
    from pg_editor.core.logic import choices as logic_choices
    from pg_editor.core.logic import types as logic_types

    class Doc:
        data = {"logic": {"v": {"type": "Variable", "file": "A.pglogic", "values": {"Name": "Mode", "Type": "State"}}}}

    logic_types.save(tmp_path / "Logic/State.pgtype", {"kind": "enum", "values": ["Idle", "Run run", "Idle"]})
    logic_types.compile_all(tmp_path)
    listed = logic_choices.options("types", Doc(), "v")
    assert {"float", "Object[]", "Text→float", "State"} <= set(listed)
    assert logic_types.known["State"]["values"] == ["Idle", "Runrun"]           # имена — чистые, без повторов
    assert "public enum State" in (tmp_path / "Scripts/Logic/State.cs").read_text()
    from pg_editor.engine.logic_compiler import LogicCompiler
    code = LogicCompiler({"m": node("Variable", Name="Scores", Type="Text→Object"), "e": node("Variable", Name="Mode", Type="State")}, "T").code()
    assert "public System.Collections.Generic.Dictionary<string, ObjectLink> Scores = new();" in code
    assert "public State Mode;" in code


def test_one_field_per_variable_value_from_changed_node():
    """Переменная в двух узлах — одно поле; значение — у узла, где его поменяли, в каком бы порядке ни шли узлы."""
    from pg_editor.engine.logic_compiler import LogicCompiler
    for first, second in (("a", "b"), ("b", "a")):
        nodes = {first: node("Variable", Name="Coins", Type="float", Float=0), second: node("Variable", Name="Coins", Type="float")}
        code = LogicCompiler(nodes, "T").code()
        assert code.count("public float Coins") == 1 and "public float Coins = 0f;" in code, code


def test_wires_to_not_yet_known_ports_survive_reading():
    """Провода к кружкам, которые станут известны позже (метод чужой логики у CallOn, поля структуры у Make и Split),
    при чтении графа не выбрасываются: иначе бой из test_logic_battle бил с силой 0 и печатал «осталось 0»."""
    from pg_editor.core.logic import ports as logic_ports
    from pg_editor.core.sections import SECTIONS
    logic_ports.foreign.pop("Nobody", None)
    items = {"p": node("Float"), "c": node("CallOn", Logic="Nobody", Method="Hit"), "m": node("Make", Type="Unknown"),
             "s": node("Split", Type="Unknown"), "l": node("Log"),
             "1": wire("p", "Value", "c", "Amount"), "2": wire("c", "Result", "l", "Text"), "3": wire("p", "Value", "m", "Health"),
             "4": wire("s", "Health", "l", "Text"), "5": wire("p", "Value", "l", "Nope")}
    SECTIONS["logic"].repair(items)
    assert {"1", "2", "3", "4"} <= set(items)
    assert "5" not in items                                         # а провод к несуществующему входу Log — выброшен


def test_wires_convert_types_like_blueprint():
    """Её 12.12: «конвертации нет вообще». Число, галочка, вектор, объект — в текст; галочка ↔ число; текст — в число.
    Правила соединения (schema) и перевод в C# (сборщик, conversions) — одни и те же пары; Shader Graph это не задевает."""
    from pg_editor.core import schema
    from pg_editor.engine.logic_compiler import LogicCompiler, conversions
    assert schema.CONVERTIBLE <= conversions()
    assert schema.compatible("float", "string") and schema.compatible("bool", "float") and not schema.compatible("string", "vector3")
    assert not schema.compatible("vec3", "texture") and not schema.compatible("float", "texture")         # шейдеры — как были
    graph = {"s": node("OnStart"), "far": node("Distance"), "num": node("ToNumber"), "flag": node("Bool", Value=True),
             "m": node("Multiply"), "v": node("Variable", Name="Hp", Type="float", Float=3), "map": node("Variable", Name="Scores", Type="Text→float"),
             "get": node("MapGet", Name="Scores"), "split": node("SplitVector"), "pos": node("Position"), "say": node("Log"), "a": node("Add"),
             "1": wire("s", "Do", "say", "Do"), "2": wire("far", "Result", "num", "Text"), "3": wire("flag", "Value", "m", "A"),
             "4": wire("v", "Value", "get", "Key"), "5": wire("pos", "Value", "split", "Vector"), "6": wire("split", "Y", "m", "B"),
             "7": wire("m", "Result", "a", "A"), "8": wire("num", "Value", "a", "B"), "9": wire("a", "Result", "say", "Text"),
             "10": wire("get", "Value", "far", "A")}
    code = LogicCompiler(graph, "T").code()
    assert "global::PG.Logic.ValuesNodes.ToNumber(PgValue.Text(global::PG.Logic.ObjectsNodes.Distance(" in code       # число → текст → число
    assert "PgValue.Get(Scores, PgValue.Text(Hp))" in code                 # переменная-число → текст (ключ словаря)
    assert "((true) ? 1f : 0f)" in code and "(transform.Position).Y" in code     # галочка → число в математике, Y из вектора


def test_names_with_spaces_are_the_same_in_every_place():
    """Её 12.12: переменная «Target Distance» — поле TargetDistance, и читается, и пишется так же; текст в кавычках — как есть."""
    from pg_editor.engine.logic_compiler import LogicCompiler
    graph = {"v": node("Variable", Name="Target Distance", Type="float", Float=2), "c": node("Compare", Op="<"), "b": node("Branch"),
             "u": node("OnUpdate"), "set": node("SetVariable", Name="Target Distance", Value=3), "go": node("LoadScene", Scene="Level 2"),
             "1": wire("v", "Value", "c", "B"), "2": wire("c", "Result", "b", "If"), "3": wire("u", "Do", "b", "Do"), "4": wire("b", "True", "set", "Do"),
             "5": wire("set", "Then", "go", "Do")}
    code = LogicCompiler(graph, "T").code()
    assert "public float TargetDistance = 2f;" in code and ", \"<\", TargetDistance)" in code and "TargetDistance = 3f;" in code
    assert "Target Distance" not in code.replace("// Собрано", "") and 'ScenesNodes.LoadScene(new global::PG.SceneLink("Level 2"))' in code


def test_her_interface_try(tmp_path):
    """Её 12.12: «реализовать интерфейс и вызвать лог при проверке у другого объекта — не сработало». Две причины:
    два графа InterfaceLogic (в корне и в Logic/) писали один C#, пустой затирал полный; у Branch не было провода Do."""
    from pg_editor.core.logic import files as logic_files
    from pg_editor.core.logic import interfaces as logic_interfaces
    logic_interfaces.save(tmp_path / "Logic/IInteractable.pginterface", [{"Name": "Interact", "Takes": "none"}])
    full = {"i": node("Implements", Interface="IInteractable"), "m": node("Method", Name="Interact"), "l": node("Log", Text="Привет"),
            "1": wire("m", "Do", "l", "Do")}
    empty = {"i": node("Implements", Interface="IInteractable")}
    for key, nodes in (("Logic/InterfaceLogic.pglogic", full), ("InterfaceLogic.pglogic", empty)):
        logic_files.save(tmp_path / key, nodes)
    path, problems = compile_to(tmp_path, "Logic/InterfaceLogic.pglogic", full)
    assert any("InterfaceLogic.pglogic" in problem and "переименуй" in problem for problem in problems) and not path.exists()
    (tmp_path / "InterfaceLogic.pglogic").rename(tmp_path / "Other.pglogic")             # переименовала — пишется
    path, problems = compile_to(tmp_path, "Logic/InterfaceLogic.pglogic", full)
    assert not problems and 'global::PG.Logic.ActionsNodes.Log("Привет");' in path.read_text()
    test = {"t": node("OnTriggerEnter"), "d": node("DoesImplementInterface", Interface="IInteractable"), "b": node("Branch"),
            "l": node("Log", Text="Привет!"), "1": wire("t", "Other", "d", "Target"), "2": wire("d", "Result", "b", "If"),
            "3": wire("b", "True", "l", "Do")}
    logic_compiler = LogicCompiler(test, "InterfaceTest")
    assert "ActionsNodes.Log" not in logic_compiler.code() and any(problem.startswith("Branch: к входу Do") for problem in logic_compiler.problems)
    test["4"] = wire("t", "Do", "b", "Do")                                                 # белый провод — и всё есть
    logic_compiler = LogicCompiler(test, "InterfaceTest")
    code = logic_compiler.code()
    assert not logic_compiler.problems and 'if (contact.Other.Implements("IInteractable"))' in code and "ActionsNodes.Log" in code


def test_merge_code():
    """Merge: биты пришедших входов, Reset — забыть, продолжение — один метод на все входы."""
    graph = {"s": node("OnStart"), "u": node("OnUpdate"), "m": node("Merge"), "l": node("Log", Text="оба"), "r": node("OnButton", Action="Jump"),
             "1": wire("s", "Do", "m", "A"), "2": wire("u", "Do", "m", "C"), "3": wire("m", "Completed", "l", "Do"), "4": wire("r", "Do", "m", "Reset")}
    logic_compiler = LogicCompiler(graph, "Both")
    code = logic_compiler.code()
    assert not logic_compiler.problems, logic_compiler.problems
    assert "private int pgMerge_m;" in code and "pgMerge_m |= 1;" in code and "pgMerge_m |= 4;" in code     # A и C
    assert "if ((pgMerge_m & 5) == 5)" in code and "pgMerge_m = 0;" in code
    assert code.count("public void PgLater_m(ObjectLink self)") == 1 and code.count('global::PG.Logic.ActionsNodes.Log("оба")') == 1


def test_variable_of_a_component_type_is_an_object_with_it():
    """Её 14.12: «нужен тип объекта» — переменная типа Director: объект с компонентом Director, провод — как у Object."""
    from pg_editor.core.logic import choices as logic_choices
    from pg_editor.core.logic import ports as logic_ports
    graph = {"s": node("OnStart"), "scene": node("Variable", Name="Cutscene", Type="Director"), "play": node("PlayTimeline"),
             "1": wire("s", "Do", "play", "Do"), "2": wire("scene", "Value", "play", "Target")}
    code = LogicCompiler(graph, "Story").code()
    assert '[OnlyWith("Director")] public ObjectLink Cutscene;' in code
    assert 'PlayTimeline(Cutscene, new global::PG.TimelineLink(""));' in code             # Timeline не выбран — свой у Director
    assert {"Director", "Light", "AudioSource"} <= set(logic_choices.SOURCES["types"]()) and "Transform" not in logic_ports.component_objects()
    plain = LogicCompiler({**graph, "scene": node("Variable", Name="Cutscene", Type="Object")}, "Story").code()
    assert "OnlyWith" not in plain                          # просто Object — любой объект, как раньше


def test_timeline_is_an_asset_link_not_text():
    """Её правило 14.12: «у нас ассеты есть» — Timeline на узле — выбор файла, в коде — TimelineLink, а не строка;
    переменная типа Timeline — поле TimelineLink, провод от неё идёт в узел как есть."""
    graph = {"s": node("OnStart"), "p": node("PlayTimeline", Timeline="Cut.pgtimeline"), "v": node("Variable", Name="Intro", Type="Timeline"),
             "q": node("PlayTimeline"), "1": wire("s", "Do", "p", "Do"), "2": wire("p", "Then", "q", "Do"), "3": wire("v", "Value", "q", "Timeline")}
    code = LogicCompiler(graph, "Story").code()
    assert 'PlayTimeline(self, new global::PG.TimelineLink("Cut.pgtimeline"));' in code
    assert "TimelineLink Intro;" in code and "PlayTimeline(self, Intro);" in code
