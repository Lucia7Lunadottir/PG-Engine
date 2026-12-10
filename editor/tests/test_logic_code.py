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
    assert "transform.Position += new Vector3(0f, 1f, 0f) * time.Delta;" in code and 'Debug.Log("вниз");' in code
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
