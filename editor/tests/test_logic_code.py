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
    assert "if (!started)" in code and "started = true;" in code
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
    assert "void OnTriggerEnter(Contact contact, ObjectLink self, ref Transform transform, in Time time)" in code
    assert "contact.Other.Add<Burning>();" in code and "Debug.Log((contact.Other).ToString());" in code
    assert "public void Open(ObjectLink self, float value)" in code
    assert "{ var part = self.Get<Door3D>(); part.Angle = value; self.Set(part); }" in code
    assert "public GameEvent Opened;" in code and "Opened.Invoke();" in code
    assert "if (self.Has<Burning>())" in code and "Open(self, 90f);" in code and "self.Remove<Burning>();" in code
